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
    // The race model's own clothes, coloured with the shirt and pants picks
    private readonly List<(Material mat, Color original, bool top)> clothSlots = new List<(Material, Color, bool)>();
    private HumanPoseHandler from, to;
    private HumanPose pose;
    private float scaleRatio = 1f;
    private readonly List<Material> ownMaterials = new List<Material>();

    // Weapons sit in the officer's hands: move them to the race model's hands
    private Transform officerHand, raceHand;
    private readonly List<(Transform hold, Vector3 local)> holds = new List<(Transform, Vector3)>();

    /// <summary>Switch race and skin colour (default colour = the race's standard look).</summary>
    public void Set(Races.Race newRace, Color skin, bool skinIsStandard, int shirt = 0, int pants = 0)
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

        foreach (var slot in clothSlots)
        {
            int pick = slot.top ? shirt : pants;
            Color[] colours = slot.top ? OfficerLook.Shirts : OfficerLook.Pants;
            Color c = pick <= 0 || pick >= colours.Length ? slot.original : colours[pick];
            if (slot.mat.HasProperty("_BaseColor")) slot.mat.SetColor("_BaseColor", c);
            if (slot.mat.HasProperty("_Color")) slot.mat.SetColor("_Color", c);
        }
    }

    // Which of the model's materials are its top and its trousers, from where each part sits on the
    // body: upper body is the top, between the hips and the ankles is the trousers. The head (hair,
    // eyes) and the feet (boots) are left alone.
    private readonly System.Text.StringBuilder log = new System.Text.StringBuilder();

    // Height of the whole character along its up axis, from every part's mesh (eyes, hair and
    // clothes are often separate meshes, so each part is measured against the whole body)
    private float bodyMin, bodyHeight;

    private static IEnumerable<Vector3> Corners(Bounds b)
    {
        for (int i = 0; i < 8; i++)
            yield return new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
    }

    private void MeasureBody(Renderer[] renderers)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (Renderer r in renderers)
        {
            Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>() is MeshFilter mf ? mf.sharedMesh : null;
            if (mesh == null) continue;
            foreach (Vector3 c in Corners(mesh.bounds))
            {
                float h = Vector3.Dot(r.transform.TransformPoint(c) - model.position, model.up);
                lo = Mathf.Min(lo, h);
                hi = Mathf.Max(hi, h);
            }
        }
        bodyMin = lo;
        bodyHeight = Mathf.Max(0.001f, hi - lo);
    }

    private void FindClothes(Renderer r, Material[] mats)
    {
        Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>() is MeshFilter mf ? mf.sharedMesh : null;
        if (mesh == null)
            return;
        for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
        {
            Material m = mats[i];
            if (m == null || IsSkin(m))
                continue;
            // Where this part sits on the whole body, and how big it is
            float lo = float.MaxValue, hi = float.MinValue, wide = 0f;
            Bounds sb = mesh.GetSubMesh(i).bounds;
            Vector3 first = r.transform.TransformPoint(sb.min);
            foreach (Vector3 c in Corners(sb))
            {
                Vector3 w = r.transform.TransformPoint(c);
                float h = Vector3.Dot(w - model.position, model.up);
                lo = Mathf.Min(lo, h);
                hi = Mathf.Max(hi, h);
                wide = Mathf.Max(wide, (w - first).magnitude);
            }
            float t = ((lo + hi) * 0.5f - bodyMin) / bodyHeight;
            float size = Mathf.Max(hi - lo, wide * 0.7f) / bodyHeight;
            string kind = "left alone";
            if (size < 0.15f)
                kind = "left alone (small part: eyes, teeth, buttons)";
            else if (t >= 0.82f)
                kind = "left alone (head: hair, eyes, hat)";
            else if (t >= 0.5f)
            {
                clothSlots.Add((m, Colour(m), true));
                kind = "SHIRT";
            }
            else if (t >= 0.14f)
            {
                clothSlots.Add((m, Colour(m), false));
                kind = "PANTS";
            }
            else
                kind = "left alone (feet: shoes, boots)";
            log.Append("\n  ").Append(r.name).Append(" / ").Append(m.name).Append(" at ").Append(t.ToString("0.00"))
               .Append(" of height, size ").Append(size.ToString("0.00")).Append(": ").Append(kind);
        }
    }

    /// <summary>
    /// Clothes by triangle, when the mesh can be read: every clothing part's triangles are sorted by
    /// where they sit on the body (upper body = shirt, hips to ankles = pants, head and feet left
    /// alone) into their own new parts with their own material. The elf model's outfit is one
    /// material from shoulders to boots, so a whole-part guess could only colour all of it or none.
    /// </summary>
    private bool SplitClothes(Renderer r, Material[] mats)
    {
        SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
        MeshFilter mf = smr == null ? r.GetComponent<MeshFilter>() : null;
        Mesh mesh = smr != null ? smr.sharedMesh : mf != null ? mf.sharedMesh : null;
        if (mesh == null || !mesh.isReadable)
            return false;

        Vector3[] verts = mesh.vertices;
        var t = new float[verts.Length];
        for (int v = 0; v < verts.Length; v++)
            t[v] = (Vector3.Dot(r.transform.TransformPoint(verts[v]) - model.position, model.up) - bodyMin) / bodyHeight;

        Mesh copy = null;
        var materials = new List<Material>(mats);
        var tops = new List<int>();
        var bottoms = new List<int>();
        var rest = new List<int>();
        int parts = Mathf.Min(mats.Length, mesh.subMeshCount);
        for (int i = 0; i < parts; i++)
        {
            Material m = mats[i];
            if (m == null || IsSkin(m))
                continue;
            int[] tris = mesh.GetTriangles(i);
            if (tris.Length == 0)
                continue;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (int v in tris) { lo = Mathf.Min(lo, t[v]); hi = Mathf.Max(hi, t[v]); }
            if (hi - lo < 0.06f || lo >= 0.82f)
            {
                log.Append("\n  ").Append(r.name).Append(" / ").Append(m.name).Append(": left alone (small part or head)");
                continue;
            }

            tops.Clear(); bottoms.Clear(); rest.Clear();
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                float c = (t[tris[k]] + t[tris[k + 1]] + t[tris[k + 2]]) / 3f;
                List<int> into = c >= 0.82f ? rest : c >= 0.5f ? tops : c >= 0.14f ? bottoms : rest;
                into.Add(tris[k]); into.Add(tris[k + 1]); into.Add(tris[k + 2]);
            }
            if (tops.Count == 0 && bottoms.Count == 0)
                continue;
            if (copy == null)
            {
                copy = Instantiate(mesh);
                copy.name = mesh.name + " (clothes)";
            }

            // What stays (head, feet) keeps the part's own look; shirt and pants get their own copies
            copy.SetTriangles(rest, i);
            if (tops.Count > 0)
            {
                var top = new Material(m) { name = m.name + " (shirt)" };
                ownMaterials.Add(top);
                copy.subMeshCount++;
                copy.SetTriangles(tops, copy.subMeshCount - 1);
                materials.Add(top);
                clothSlots.Add((top, Colour(top), true));
            }
            if (bottoms.Count > 0)
            {
                var bottom = new Material(m) { name = m.name + " (pants)" };
                ownMaterials.Add(bottom);
                copy.subMeshCount++;
                copy.SetTriangles(bottoms, copy.subMeshCount - 1);
                materials.Add(bottom);
                clothSlots.Add((bottom, Colour(bottom), false));
            }
            log.Append("\n  ").Append(r.name).Append(" / ").Append(m.name).Append(": ")
               .Append(tops.Count / 3).Append(" shirt, ").Append(bottoms.Count / 3).Append(" pants, ").Append(rest.Count / 3).Append(" left alone (triangles)");
        }

        if (copy != null)
        {
            // Materials past the original parts (more materials than parts) would draw on top again
            while (materials.Count > copy.subMeshCount) materials.RemoveAt(parts);
            ownMeshes.Add(copy);
            if (smr != null) smr.sharedMesh = copy;
            else mf.sharedMesh = copy;
            r.sharedMaterials = materials.ToArray();
        }
        return true;
    }

    private readonly List<Mesh> ownMeshes = new List<Mesh>();

    private static Color Colour(Material m) =>
        m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white;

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
        MeasureBody(modelRenderers);
        foreach (Renderer r in modelRenderers)
        {
            Material[] mats = r.materials;
            ownMaterials.AddRange(mats);
            foreach (Material m in mats)
                if (m != null && IsSkin(m))
                    skinSlots.Add((m, Colour(m)));
            if (!SplitClothes(r, mats))
                FindClothes(r, mats); // mesh not readable: whole parts only
        }
        // So a wrong guess can be fixed: which part of the model got the shirt and pants colours
        Debug.Log("RaceBody " + race + " clothes:" + (log.Length > 0 ? log.ToString() : " none found") + "\n  skin: " + skinSlots.Count + " material(s)");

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

    // The T-pose of the melee orc (the one enemy model set up as a humanoid in the project), as
    // local bone rotations. The race models come from the same rig tool, so their bones are oriented
    // the same way: putting these rotations on them puts them in the same T-pose.
    private static readonly (string bone, Quaternion rot)[] ReferenceTPose =
    {
        ("Hips", new Quaternion(0.47779247f, -0.5212623f, -0.47779247f, 0.52126235f)),
        ("LeftUpLeg", new Quaternion(-0.038671583f, -0.0033682287f, 0.99035037f, 0.13303936f)),
        ("LeftLeg", new Quaternion(-0.0028802322f, 0.00013204901f, -0.04122218f, 0.9991459f)),
        ("LeftFoot", new Quaternion(0.019161087f, 0.02847268f, -0.61863023f, -0.7849324f)),
        ("LeftToeBase", Quaternion.identity),
        ("RightUpLeg", new Quaternion(-0.0033685714f, 0.038666964f, -0.13303527f, 0.9903511f)),
        ("RightLeg", new Quaternion(-0.0028610043f, 0.00013245642f, -0.041230008f, 0.9991456f)),
        ("RightFoot", new Quaternion(-0.019175978f, -0.028456496f, 0.6186331f, 0.7849304f)),
        ("RightToeBase", Quaternion.identity),
        ("Spine", new Quaternion(0f, 0f, 0.049321085f, 0.99878305f)),
        ("Spine1", Quaternion.identity),
        ("Spine2", new Quaternion(0f, 0f, -0.049954582f, 0.9987515f)),
        ("LeftShoulder", new Quaternion(-0.478123f, 0.5209591f, 0.47812304f, 0.52095914f)),
        ("LeftArm", new Quaternion(0.7466104f, 0.030112762f, 0.027854225f, 0.66399574f)),
        ("LeftForeArm", new Quaternion(-0.0014773005f, -0.020487342f, -0.030110708f, 0.99933547f)),
        ("LeftHand", Quaternion.identity),
        ("RightShoulder", new Quaternion(0.52095914f, 0.478123f, -0.5209591f, 0.478123f)),
        ("RightArm", new Quaternion(-0.7476957f, -0.029537741f, -0.028479986f, -0.6627727f)),
        ("RightForeArm", new Quaternion(-0.0017257327f, -0.02193274f, -0.03137674f, 0.9992655f)),
        ("RightHand", Quaternion.identity),
        ("Neck", new Quaternion(0f, 0f, -0.1703332f, 0.9853865f)),
        ("Head", new Quaternion(0f, 0f, 0f, -1f)),
    };

    // Humanoid retargeting expects the model's rest pose to be a T-pose. These models don't rest in
    // one, so every animation came out twisted on them, most visibly the idle. Put them in a T-pose
    // before the avatar is built: the melee orc's T-pose if it fits this rig (checked: upright
    // spine, level arms, straight legs), otherwise straighten the limbs by hand.
    private static void EnforceTPose(Transform root)
    {
        var saved = new List<(Transform t, Quaternion rot)>();
        foreach (var (bone, rot) in ReferenceTPose)
        {
            Transform t = FindBone(root, bone);
            if (t == null) continue;
            saved.Add((t, t.localRotation));
            t.localRotation = rot;
        }
        if (LooksLikeTPose(root))
        {
            Debug.Log("RaceBody: " + root.name + " set to the reference T-pose");
            return;
        }
        foreach (var (t, rot) in saved)
            t.localRotation = rot;
        StraightenLimbs(root);
        Debug.Log("RaceBody: " + root.name + " limbs straightened into a T-pose (reference pose didn't fit: "
                  + (LooksLikeTPose(root) ? "now ok" : "still off") + ")");
    }

    private static bool LooksLikeTPose(Transform root)
    {
        Vector3 up = root.up;
        bool Along(string a, string b, Vector3 dir, float min)
        {
            Transform x = FindBone(root, a), y = FindBone(root, b);
            if (x == null || y == null) return true;
            Vector3 d = y.position - x.position;
            return d.sqrMagnitude < 1e-8f || Vector3.Dot(d.normalized, dir) >= min;
        }
        bool Level(string a, string b)
        {
            Transform x = FindBone(root, a), y = FindBone(root, b);
            if (x == null || y == null) return true;
            Vector3 d = (y.position - x.position).normalized;
            return Mathf.Abs(Vector3.Dot(d, up)) < 0.25f;
        }
        return Along("Hips", "Head", up, 0.9f)
            && Level("LeftArm", "LeftHand") && Level("RightArm", "RightHand")
            && Along("LeftUpLeg", "LeftFoot", -up, 0.9f) && Along("RightUpLeg", "RightFoot", -up, 0.9f);
    }

    private static void StraightenLimbs(Transform root)
    {
        Transform hips = FindBone(root, "Hips");
        if (hips == null)
            return;
        Vector3 up = root.up, right = root.right;

        void Aim(string bone, string child, Vector3 dir)
        {
            Transform b = FindBone(root, bone), c = FindBone(root, child);
            if (b == null || c == null)
                return;
            Vector3 now = c.position - b.position;
            if (now.sqrMagnitude < 1e-8f)
                return;
            b.rotation = Quaternion.FromToRotation(now, dir) * b.rotation;
        }

        foreach (string side in new[] { "Left", "Right" })
        {
            // Which way this side's arm points out, worked out from the model itself
            Transform shoulder = FindBone(root, side + "Arm");
            if (shoulder == null)
                continue;
            float s = Mathf.Sign(Vector3.Dot(shoulder.position - hips.position, right));
            if (s == 0f) s = side == "Right" ? 1f : -1f;
            Vector3 outward = right * s;
            Aim(side + "Arm", side + "ForeArm", outward);
            Aim(side + "ForeArm", side + "Hand", outward);
            Aim(side + "UpLeg", side + "Leg", -up);
            Aim(side + "Leg", side + "Foot", -up);
        }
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

        EnforceTPose(copy.transform);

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
        foreach (Mesh m in ownMeshes)
            if (m != null)
                Destroy(m);
        ownMeshes.Clear();
        skinSlots.Clear();
        clothSlots.Clear();
        log.Clear();
        from?.Dispose();
        to?.Dispose();
        from = to = null;
        modelRenderers = new Renderer[0];
    }

    private void OnDestroy() => Clear();
}
