using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shows a player as their race (elf, orc, goblin) instead of the officer. The officer stays
/// underneath, invisible, and keeps doing all the animating; every frame its pose is copied onto
/// the race model through Unity's humanoid retargeting, so the race model walks, runs, aims and
/// fights exactly like the officer. The race models are the enemies' own models: their rigs use the
/// same bone names as the officer, so a humanoid avatar is built for them when they're first used.
/// </summary>
[DefaultExecutionOrder(1000)] // after the Animator and NetworkPlayer's own late fixes
public class RaceBody : MonoBehaviour
{
    private static readonly Dictionary<GameObject, Avatar> avatars = new Dictionary<GameObject, Avatar>();

    private Races.Race race = Races.Race.Human;
    private Animator officer;
    private readonly List<Renderer> officerBody = new List<Renderer>();
    private Transform model;
    private Renderer[] modelRenderers = new Renderer[0];
    private readonly List<(Material mat, Color original)> skinSlots = new List<(Material, Color)>();
    private HumanPoseHandler from, to;
    private HumanPose pose;
    private float scaleRatio = 1f;
    private readonly List<Material> ownMaterials = new List<Material>();

    // Weapons sit in the officer's hands: move them to the race model's hands
    private Transform officerHand, raceHand;
    private readonly List<(Transform hold, Vector3 local)> holds = new List<(Transform, Vector3)>();

    /// <summary>Switch race and skin colour (default colour = the race's standard look).</summary>
    public void Set(Races.Race newRace, Color skin, bool skinIsStandard)
    {
        if (newRace != race)
        {
            Clear();
            race = newRace;
            if (race != Races.Race.Human && !Build())
            {
                Clear();
                race = Races.Race.Human;
            }
        }
        if (model == null)
            return;

        foreach (var slot in skinSlots)
        {
            Color c = skinIsStandard ? (race == Races.Race.Goblin ? Races.GoblinStandard : slot.original) : skin;
            if (slot.mat.HasProperty("_BaseColor")) slot.mat.SetColor("_BaseColor", c);
            if (slot.mat.HasProperty("_Color")) slot.mat.SetColor("_Color", c);
        }
    }

    private bool Build()
    {
        officer = GetComponentInChildren<Animator>(true);
        MultiplayerUIStyle style = MultiplayerUIStyle.Current;
        GameObject source = race == Races.Race.Orc ? style.raceOrcModel : style.raceElfModel; // goblins: the elf, painted green
        if (officer == null || !officer.isHuman || source == null)
            return false;

        GameObject copy = Instantiate(source, officer.transform.parent, false);
        copy.name = "Race_" + race;
        model = copy.transform;
        model.localPosition = officer.transform.localPosition;
        model.localRotation = officer.transform.localRotation;
        model.localScale = officer.transform.localScale;
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = officer.gameObject.layer;
        foreach (Animator a in copy.GetComponentsInChildren<Animator>(true))
            DestroyImmediate(a); // the pose comes from the officer
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true))
            Destroy(c);
        foreach (Behaviour b in copy.GetComponentsInChildren<Behaviour>(true))
            if (b is Camera || b is Light || b is AudioListener)
                Destroy(b);

        Avatar avatar = AvatarFor(source, copy);
        if (avatar == null)
        {
            Debug.LogWarning("Race " + race + ": couldn't map the model's bones to a humanoid.");
            return false;
        }
        from = new HumanPoseHandler(officer.avatar, officer.transform);
        to = new HumanPoseHandler(avatar, model);

        // Same height as the officer (the models come in different sizes), then the race's own build
        float officerHeight = Height(officer.GetComponentsInChildren<SkinnedMeshRenderer>(true));
        float raceHeight = Height(copy.GetComponentsInChildren<SkinnedMeshRenderer>(true));
        float build = race == Races.Race.Orc ? 1.08f : race == Races.Race.Goblin ? 0.85f : 1f;
        scaleRatio = officerHeight > 0.1f && raceHeight > 0.1f ? officerHeight / raceHeight * build : build;
        model.localScale = officer.transform.localScale * scaleRatio;

        // Skin: the materials that are the model's skin, each player's own copy
        modelRenderers = copy.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in modelRenderers)
        {
            Material[] mats = r.materials;
            ownMaterials.AddRange(mats);
            foreach (Material m in mats)
                if (m != null && IsSkin(m))
                    skinSlots.Add((m, m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white));
        }

        // Hide the officer's body (not the gun, baton or shield) but keep it animating
        foreach (SkinnedMeshRenderer r in officer.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (!UnderWeapon(r.transform))
            {
                officerBody.Add(r);
                r.forceRenderingOff = true;
            }

        officerHand = officer.GetBoneTransform(HumanBodyBones.RightHand);
        raceHand = FindBone(model, "RightHand");
        foreach (Transform t in officer.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("WeaponHold"))
                holds.Add((t, t.localPosition));
        return true;
    }

    private static bool UnderWeapon(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name.StartsWith("WeaponHold") || t.name.Contains("Shield"))
                return true;
        return false;
    }

    // Orc skin is the green "lambert5" material; elf and goblin skin is the body material
    private bool IsSkin(Material m)
    {
        string n = m.name;
        if (race == Races.Race.Orc)
            return n.Contains("MorganOrcs") && n.Contains("lambert5");
        return n.Contains("HumanBody") || n.Contains("SexyBoot_standardSurface");
    }

    private static float Height(SkinnedMeshRenderer[] renderers)
    {
        bool any = false;
        Bounds b = default;
        foreach (SkinnedMeshRenderer r in renderers)
        {
            if (r.sharedMesh == null || UnderWeapon(r.transform))
                continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any ? b.size.y : 0f;
    }

    // ---------------------------------------------------------------- Avatar

    private static readonly (HumanBodyBones bone, string name)[] BoneNames =
    {
        (HumanBodyBones.Hips, "Hips"), (HumanBodyBones.Spine, "Spine"), (HumanBodyBones.Chest, "Spine1"),
        (HumanBodyBones.UpperChest, "Spine2"), (HumanBodyBones.Neck, "Neck"), (HumanBodyBones.Head, "Head"),
        (HumanBodyBones.LeftShoulder, "LeftShoulder"), (HumanBodyBones.LeftUpperArm, "LeftArm"),
        (HumanBodyBones.LeftLowerArm, "LeftForeArm"), (HumanBodyBones.LeftHand, "LeftHand"),
        (HumanBodyBones.RightShoulder, "RightShoulder"), (HumanBodyBones.RightUpperArm, "RightArm"),
        (HumanBodyBones.RightLowerArm, "RightForeArm"), (HumanBodyBones.RightHand, "RightHand"),
        (HumanBodyBones.LeftUpperLeg, "LeftUpLeg"), (HumanBodyBones.LeftLowerLeg, "LeftLeg"),
        (HumanBodyBones.LeftFoot, "LeftFoot"), (HumanBodyBones.LeftToes, "LeftToeBase"),
        (HumanBodyBones.RightUpperLeg, "RightUpLeg"), (HumanBodyBones.RightLowerLeg, "RightLeg"),
        (HumanBodyBones.RightFoot, "RightFoot"), (HumanBodyBones.RightToes, "RightToeBase"),
    };

    // The skinned bones are named like "QuickRigCharacter8_LeftArm" (not the "_Ctrl_" control rig)
    private static Transform FindBone(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.EndsWith("_" + name) && !t.name.Contains("_Ctrl_"))
                return t;
        return null;
    }

    private static Avatar AvatarFor(GameObject source, GameObject copy)
    {
        if (avatars.TryGetValue(source, out Avatar cached))
            return cached;
        avatars[source] = null;

        var human = new List<HumanBone>();
        foreach (var (bone, name) in BoneNames)
        {
            Transform t = FindBone(copy.transform, name);
            if (t == null)
                continue;
            var hb = new HumanBone { humanName = HumanTrait.BoneName[(int)bone], boneName = t.name };
            hb.limit.useDefaultValues = true;
            human.Add(hb);
        }

        var skeleton = new List<SkeletonBone>();
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            skeleton.Add(new SkeletonBone
            {
                name = t.name,
                position = t.localPosition,
                rotation = t.localRotation,
                scale = t.localScale,
            });

        var description = new HumanDescription
        {
            human = human.ToArray(),
            skeleton = skeleton.ToArray(),
            upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
            armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f,
            hasTranslationDoF = false,
        };
        Avatar avatar = AvatarBuilder.BuildHumanAvatar(copy, description);
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
            return null;
        avatar.name = source.name + " (race)";
        avatars[source] = avatar;
        return avatar;
    }

    // ---------------------------------------------------------------- Every frame

    private void LateUpdate()
    {
        if (model == null || officer == null || from == null)
            return;

        from.GetHumanPose(ref pose);
        to.SetHumanPose(ref pose);
        model.localPosition = officer.transform.localPosition;
        model.localRotation = officer.transform.localRotation;
        model.localScale = officer.transform.localScale * scaleRatio; // the officer gets sized to its player later

        // Shown, hidden and shadow-only exactly like the officer would be
        Renderer lead = officerBody.Count > 0 ? officerBody[0] : null;
        if (lead != null)
        {
            bool on = lead.enabled && lead.gameObject.activeInHierarchy;
            ShadowCastingMode shadows = lead.shadowCastingMode;
            foreach (Renderer r in modelRenderers)
            {
                if (r == null) continue;
                if (r.enabled != on) r.enabled = on;
                if (r.shadowCastingMode != shadows) r.shadowCastingMode = shadows;
            }
        }

        // Gun and baton follow the race model's hand
        if (officerHand != null && raceHand != null)
        {
            Vector3 shift = raceHand.position - officerHand.position;
            foreach (var (hold, local) in holds)
            {
                if (hold == null) continue;
                hold.localPosition = local;
                hold.position += shift;
            }
        }
    }

    private void Clear()
    {
        if (model != null)
            Destroy(model.gameObject);
        model = null;
        foreach (Renderer r in officerBody)
            if (r != null)
                r.forceRenderingOff = false;
        officerBody.Clear();
        foreach (var (hold, local) in holds)
            if (hold != null)
                hold.localPosition = local;
        holds.Clear();
        foreach (Material m in ownMaterials)
            if (m != null)
                Destroy(m);
        ownMaterials.Clear();
        skinSlots.Clear();
        from?.Dispose();
        to?.Dispose();
        from = to = null;
        modelRenderers = new Renderer[0];
    }

    private void OnDestroy() => Clear();
}
