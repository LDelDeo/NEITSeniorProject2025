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

        FindLimbs(anim, height);

        // What the capsule needs to follow the animation from now on
        fitted = capsule;
        fitHips = hips;
        fitHead = head;
        fitLeftFoot = leftFoot;
        fitRightFoot = rightFoot;
        topOffset = top - headP.y;
        bottomOffset = feet ? bottom - footY : 0f;
        fitRadius = radius;
        visibleCheck = anim.GetComponentsInChildren<Renderer>();

        capsule.direction = 1;
        capsule.center = centre;
        capsule.height = height;
        capsule.radius = radius;
    }

    // ---------------------------------------------------------------- Exact hits
    // The capsule is one rough shape for the whole body, so a shot past the shoulder or between the
    // legs still landed on it, and an arm swung out past it didn't count. Weapon hits on the capsule
    // are checked against the skeleton as it's posed right now: a fat line along each limb and the
    // spine, and a ball for the head.

    /// <summary>What a weapon ray does to this body.</summary>
    public enum Hit { Unknown, Miss, Body, Head }

    private struct Limb
    {
        public Transform a, b;
        public float radius; // as a share of the body's height
    }

    private Limb[] limbs;
    private Transform headBone, neckBone;
    private float bodyHeight;

    private static readonly (HumanBodyBones from, string fromName, HumanBodyBones to, string toName, float radius)[] LimbBones =
    {
        (HumanBodyBones.Hips, "Hips", HumanBodyBones.Spine, "Spine", 0.10f),
        (HumanBodyBones.Spine, "Spine", HumanBodyBones.Chest, "Spine1", 0.10f),
        (HumanBodyBones.Chest, "Spine1", HumanBodyBones.UpperChest, "Spine2", 0.10f),
        (HumanBodyBones.UpperChest, "Spine2", HumanBodyBones.Neck, "Neck", 0.10f),
        (HumanBodyBones.Chest, "Spine1", HumanBodyBones.Neck, "Neck", 0.10f), // rigs with no upper chest
        (HumanBodyBones.Neck, "Neck", HumanBodyBones.Head, "Head", 0.05f),
        (HumanBodyBones.LeftUpperArm, "LeftArm", HumanBodyBones.LeftLowerArm, "LeftForeArm", 0.045f),
        (HumanBodyBones.LeftLowerArm, "LeftForeArm", HumanBodyBones.LeftHand, "LeftHand", 0.04f),
        (HumanBodyBones.RightUpperArm, "RightArm", HumanBodyBones.RightLowerArm, "RightForeArm", 0.045f),
        (HumanBodyBones.RightLowerArm, "RightForeArm", HumanBodyBones.RightHand, "RightHand", 0.04f),
        (HumanBodyBones.LeftUpperLeg, "LeftUpLeg", HumanBodyBones.LeftLowerLeg, "LeftLeg", 0.06f),
        (HumanBodyBones.LeftLowerLeg, "LeftLeg", HumanBodyBones.LeftFoot, "LeftFoot", 0.045f),
        (HumanBodyBones.RightUpperLeg, "RightUpLeg", HumanBodyBones.RightLowerLeg, "RightLeg", 0.06f),
        (HumanBodyBones.RightLowerLeg, "RightLeg", HumanBodyBones.RightFoot, "RightFoot", 0.045f),
        // Shoulders across, and hips to the top of each leg, so the chest and pelvis are solid
        (HumanBodyBones.LeftUpperArm, "LeftArm", HumanBodyBones.RightUpperArm, "RightArm", 0.08f),
        (HumanBodyBones.LeftUpperLeg, "LeftUpLeg", HumanBodyBones.RightUpperLeg, "RightUpLeg", 0.08f),
    };

    private void FindLimbs(Animator anim, float height)
    {
        var found = new List<Limb>();
        foreach (var l in LimbBones)
        {
            Transform a = Bone(anim, l.from, l.fromName), b = Bone(anim, l.to, l.toName);
            if (a != null && b != null && a != b)
                found.Add(new Limb { a = a, b = b, radius = l.radius });
        }
        headBone = Bone(anim, HumanBodyBones.Head, "Head");
        neckBone = Bone(anim, HumanBodyBones.Neck, "Neck");
        // Too few bones to trust (an odd rig): leave hits to the capsule
        limbs = found.Count >= 6 && headBone != null ? found.ToArray() : null;
        bodyHeight = height;
    }

    /// <summary>
    /// Does this ray hit the body as it's posed now? <paramref name="slack"/> (metres) widens every
    /// part a little, for a forgiving baton. Unknown if the skeleton couldn't be measured.
    /// </summary>
    public Hit Test(Ray ray, float range, float slack)
    {
        if (limbs == null || bodyHeight <= 0f)
            return Hit.Unknown;
        float h = bodyHeight * Mathf.Abs(transform.lossyScale.y);
        Vector3 end = ray.origin + ray.direction * range;

        // Head: a ball a little above the head bone (the bone sits at the base of the skull)
        Vector3 up = neckBone != null ? (headBone.position - neckBone.position) : transform.up * 0.08f * h;
        float neckLen = up.magnitude;
        if (neckLen < 0.01f) { up = transform.up * 0.08f * h; neckLen = up.magnitude; }
        Vector3 headCentre = headBone.position + up / neckLen * Mathf.Clamp(neckLen * 0.8f, 0.04f * h, 0.07f * h);
        float headRadius = 0.075f * h + slack;

        // Whichever part the line reaches first (a shot from below can pass the chest, then the head)
        Hit result = Hit.Miss;
        float first = float.MaxValue;
        if (SegmentDistance(ray.origin, end, headCentre, headCentre, out float along) < headRadius)
        {
            result = Hit.Head;
            first = along;
        }
        foreach (Limb l in limbs)
            if (l.a != null && l.b != null && SegmentDistance(ray.origin, end, l.a.position, l.b.position, out along) < l.radius * h + slack
                && along < first)
            {
                result = Hit.Body;
                first = along;
            }
        return result;
    }

    /// <summary>The body behind a weapon hit's collider (null if it isn't a fitted body capsule).</summary>
    public static BodyFit Of(Collider c) =>
        c is CapsuleCollider && c.enabled ? c.GetComponent<BodyFit>() : null;

    // Closest distance between segments p1-q1 and p2-q2 (Real-Time Collision Detection, 5.1.9)
    // s: how far along the first segment (0..1) the closest point is
    private static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float t;
        s = 0f;
        if (a <= 1e-8f && e <= 1e-8f)
            return r.magnitude;
        if (a <= 1e-8f)
        {
            s = 0f;
            t = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-8f)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
                s = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                t = (b * s + f) / e;
                if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
            }
        }
        return ((p1 + d1 * s) - (p2 + d2 * t)).magnitude;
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
        // The skeleton the visible mesh is actually skinned to first. The elf, goblin and human
        // models also carry an unused control rig ("..._Ctrl_Hips", "Elf6_Ctrl:Head") that sits
        // elsewhere and never moves; matching those by name put the hit box nowhere near the body.
        foreach (SkinnedMeshRenderer r in anim.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!r.enabled || r.bones == null)
                continue;
            foreach (Transform t in r.bones)
                if (t != null && IsBone(t.name, boneName))
                    return t;
        }
        foreach (Transform t in anim.GetComponentsInChildren<Transform>(true))
            if (IsBone(t.name, boneName))
                return t;
        return null;
    }

    private static bool IsBone(string n, string boneName) =>
        (n == boneName || n.EndsWith("_" + boneName) || n.EndsWith(":" + boneName)) && !n.Contains("Ctrl");

    // ---------------------------------------------------------------- Following the animation
    // The capsule is moved onto the body a few times a second, so a lunge, a crouch or a knock-back
    // pose doesn't leave the hit box behind.

    private CapsuleCollider fitted;
    private Transform fitHips, fitHead, fitLeftFoot, fitRightFoot;
    private float topOffset, bottomOffset, fitRadius, nextRefit;
    private Renderer[] visibleCheck;

    private void LateUpdate()
    {
        if (fitted == null || fitHips == null || fitHead == null || !fitted.enabled || Time.time < nextRefit)
            return;
        nextRefit = Time.time + 0.15f;
        bool seen = false;
        foreach (Renderer r in visibleCheck)
            if (r != null && r.isVisible) { seen = true; break; }
        if (!seen)
            return; // nobody can aim at it; the bones aren't being posed off screen anyway

        Vector3 hipP = transform.InverseTransformPoint(fitHips.position);
        Vector3 headP = transform.InverseTransformPoint(fitHead.position);
        float footY = float.MaxValue;
        if (fitLeftFoot != null) footY = Mathf.Min(footY, transform.InverseTransformPoint(fitLeftFoot.position).y);
        if (fitRightFoot != null) footY = Mathf.Min(footY, transform.InverseTransformPoint(fitRightFoot.position).y);
        float top = headP.y + topOffset;
        float bottom = footY < float.MaxValue ? footY + bottomOffset : fitted.center.y - fitted.height * 0.5f;
        float height = Mathf.Max(top - bottom, fitRadius * 2f);
        fitted.center = new Vector3((hipP.x + headP.x) * 0.5f, bottom + height * 0.5f, (hipP.z + headP.z) * 0.5f);
        fitted.height = height;
    }
}
