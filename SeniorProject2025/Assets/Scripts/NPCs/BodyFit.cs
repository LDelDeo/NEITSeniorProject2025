using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fits a character's body capsule (its root CapsuleCollider: the hit box for shots, the baton and
/// the car while it's alive) to the model it's wearing, measured from the skeleton:
///   - bottom at the soles, top at the top of the head (the mesh's own height)
///   - as wide as the shoulders
///   - centred on the hips and head, not off to one side
/// The capsules were set up by hand and many were off: the melee elf and the melee orc shared one
/// 1.6 m wide capsule, and pedestrians' sat a quarter of a metre to the side of their bodies.
/// Runs on everything with an <see cref="NPCRagdoll"/> (pedestrians and crime enemies). The ragdoll's
/// own limb colliders only switch on when the character dies, and are left alone.
/// The first character of each kind writes what it changed to the Console.
/// </summary>
public class BodyFit : MonoBehaviour
{
    private static readonly HashSet<string> logged = new HashSet<string>();

    public static void Fit(GameObject character)
    {
        if (character != null && character.GetComponent<BodyFit>() == null && character.GetComponent<CapsuleCollider>() is CapsuleCollider c && !c.isTrigger)
            character.AddComponent<BodyFit>();
    }

    private IEnumerator Start()
    {
        yield return null; // posed by the animator first
        Measure();
    }

    private void Measure()
    {
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        Animator anim = GetComponentInChildren<Animator>();
        if (capsule == null || anim == null)
            return;

        Transform hips = Bone(anim, HumanBodyBones.Hips, "Hips");
        Transform head = Bone(anim, HumanBodyBones.Head, "Head");
        Transform neck = Bone(anim, HumanBodyBones.Neck, "Neck");
        Transform leftFoot = Bone(anim, HumanBodyBones.LeftFoot, "LeftFoot");
        Transform rightFoot = Bone(anim, HumanBodyBones.RightFoot, "RightFoot");
        Transform leftArm = Bone(anim, HumanBodyBones.LeftUpperArm, "LeftArm");
        Transform rightArm = Bone(anim, HumanBodyBones.RightUpperArm, "RightArm");
        if (hips == null || head == null)
            return;

        // Everything in the capsule's own space (the character's root)
        Vector3 hipP = transform.InverseTransformPoint(hips.position);
        Vector3 headP = transform.InverseTransformPoint(head.position);
        float footY = 0f;
        bool feet = false;
        foreach (Transform f in new[] { leftFoot, rightFoot })
            if (f != null)
            {
                float y = transform.InverseTransformPoint(f.position).y;
                footY = feet ? Mathf.Min(footY, y) : y;
                feet = true;
            }
        if (!feet)
            footY = Mathf.Min(0f, hipP.y - (headP.y - hipP.y) * 1.3f);
        float span = headP.y - footY;
        if (span <= 0.05f)
            return;

        // Soles a little under the ankle bones (never below the root, which stands on the ground)
        float bottom = Mathf.Max(Mathf.Min(0f, footY), footY - 0.06f * span);

        // Top of the head: the mesh's own top, kept to a sensible distance above the head bone
        float headLen = neck != null ? Mathf.Max(0.02f, headP.y - transform.InverseTransformPoint(neck.position).y) : 0.07f * span;
        float top = headP.y + 1.8f * headLen;
        bool meshTop = false;
        float highest = float.MinValue;
        foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!r.enabled || r.sharedMesh == null)
                continue;
            Bounds b = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                highest = Mathf.Max(highest, transform.InverseTransformPoint(corner).y);
            }
            meshTop = true;
        }
        if (meshTop)
            top = Mathf.Clamp(highest, headP.y + 0.6f * headLen, headP.y + 3f * headLen);

        float height = top - bottom;

        // As wide as the shoulders (the upper arm bones sit at the shoulder joints)
        float radius = 0.15f * height;
        if (leftArm != null && rightArm != null)
        {
            Vector3 a = transform.InverseTransformPoint(leftArm.position), b = transform.InverseTransformPoint(rightArm.position);
            a.y = b.y = 0f;
            radius = 0.5f * Vector3.Distance(a, b) * 1.1f;
        }
        radius = Mathf.Clamp(radius, 0.1f * height, 0.3f * height);
        radius = Mathf.Min(radius, height * 0.5f);

        // Centred under the body: between the hips and the head
        Vector3 centre = new Vector3((hipP.x + headP.x) * 0.5f, (top + bottom) * 0.5f, (hipP.z + headP.z) * 0.5f);

        string kind = name.Replace("(Clone)", "").Trim();
        if (logged.Add(kind))
            Debug.Log("BodyFit " + kind + ": hit capsule centre " + capsule.center.ToString("F2") + " -> " + centre.ToString("F2")
                      + ", height " + capsule.height.ToString("F2") + " -> " + height.ToString("F2")
                      + ", radius " + capsule.radius.ToString("F2") + " -> " + radius.ToString("F2"));

        capsule.direction = 1;
        capsule.center = centre;
        capsule.height = height;
        capsule.radius = radius;
    }

    // A bone from the humanoid avatar, or by name for rigs without one (the orcs)
    private static Transform Bone(Animator anim, HumanBodyBones humanBone, string boneName)
    {
        if (anim.isHuman)
        {
            Transform t = anim.GetBoneTransform(humanBone);
            if (t != null)
                return t;
        }
        foreach (Transform t in anim.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n == boneName || n.EndsWith("_" + boneName) || n.EndsWith(":" + boneName))
                return t;
        }
        return null;
    }
}
