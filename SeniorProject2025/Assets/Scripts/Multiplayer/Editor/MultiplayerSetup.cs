using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// One click to build everything online co-op needs that can't live in a script:
///   Clocked In > Multiplayer > Set Up Multiplayer
///
/// It is safe to run again; it rebuilds the generated assets each time. It never touches the
/// original PoliceOfficer.fbx or HumanAnim.fbx (NPCs use them as Generic rigs). It works on copies.
///
///   Assets/Multiplayer/OfficerBody.fbx            copy of PoliceOfficer.fbx, Humanoid rig
///   Assets/Multiplayer/OfficerAnimations.fbx      copy of HumanAnim.fbx, Humanoid, looping clips
///   Assets/Multiplayer/OfficerAnimator.controller Idle / Walk / Run blend on "Speed"
///   Assets/Multiplayer/MultiplayerPrefabs.asset   Netcode prefab list
///   Assets/Resources/Multiplayer/NetworkPlayer.prefab
///   Assets/Resources/Multiplayer/NetworkManager.prefab
/// </summary>
public static class MultiplayerSetup
{
    private const string SourceBody = "Assets/3D Models/Charecters/Humans/Humans/PoliceOfficer.fbx";
    private const string SourceAnims = "Assets/MocapAnimations/HumanAnim.fbx";

    private const string GeneratedFolder = "Assets/Multiplayer";
    private const string ResourcesFolder = "Assets/Resources/Multiplayer";

    private const string BodyPath = GeneratedFolder + "/OfficerBody.fbx";
    private const string AnimsPath = GeneratedFolder + "/OfficerAnimations.fbx";
    private const string ControllerPath = GeneratedFolder + "/OfficerAnimator.controller";
    private const string PrefabListPath = GeneratedFolder + "/MultiplayerPrefabs.asset";
    private const string PlayerPrefabPath = ResourcesFolder + "/NetworkPlayer.prefab";
    private const string ManagerPrefabPath = ResourcesFolder + "/NetworkManager.prefab";

    // Clip (take) names inside HumanAnim.fbx
    private const string IdleClip = "HumanIdle_FBX";
    private const string WalkClip = "HumanWalk_0_FBX";
    private const string RunClip = "HumanRun_FBX";
    private const string ShootClip = "HumanShooting1h_FBX";
    private const string SwingClip = "HumanPullingOut1h_002_FBX";
    private const string DeathClip = "HumanDeath_FBX";

    private const string MaskPath = GeneratedFolder + "/OfficerUpperBody.mask";
    private const string PistolPath = "Assets/3D Models/PlayerWeapons/Pistol.fbx";
    private const string BatonPath = "Assets/3D Models/PlayerWeapons/Baton.fbx";
    private const string GunHoldName = "WeaponHold_Gun";
    private const string BatonHoldName = "WeaponHold_Baton";
    private const float PistolLength = 0.22f;
    private const float BatonLength = 0.55f;

    // FPController: walk 5 m/s, sprint 10 m/s. Blend points a little under those.
    private const float WalkBlendSpeed = 4.5f;
    private const float RunBlendSpeed = 9f;

    private const float BodyHeight = 1.8f;

    [MenuItem("Clocked In/Multiplayer/Set Up Multiplayer")]
    public static void Run()
    {
        var report = new StringBuilder();
        var warnings = new List<string>();

        try
        {
            EditorUtility.DisplayProgressBar("Multiplayer setup", "Folders", 0.05f);
            EnsureFolder(GeneratedFolder);
            EnsureFolder("Assets/Resources");
            EnsureFolder(ResourcesFolder);

            EditorUtility.DisplayProgressBar("Multiplayer setup", "Skin colours on the human models", 0.1f);
            int reimported = ReimportHumanModels();
            report.AppendLine("Human models recoloured: " + reimported);

            EditorUtility.DisplayProgressBar("Multiplayer setup", "Humanoid officer body", 0.15f);
            Avatar bodyAvatar = MakeHumanoidCopy(SourceBody, BodyPath, false, warnings);
            report.AppendLine("Officer body: " + (bodyAvatar != null && bodyAvatar.isHuman ? "Humanoid OK" : "Humanoid FAILED"));

            EditorUtility.DisplayProgressBar("Multiplayer setup", "Humanoid animations", 0.35f);
            MakeHumanoidCopy(SourceAnims, AnimsPath, true, warnings);

            EditorUtility.DisplayProgressBar("Multiplayer setup", "Animator controller", 0.55f);
            AnimatorController controller = BuildAnimator(warnings);
            report.AppendLine("Animator: " + (controller != null ? "OK" : "FAILED"));

            EditorUtility.DisplayProgressBar("Multiplayer setup", "Network player prefab", 0.7f);
            GameObject playerPrefab = BuildPlayerPrefab(bodyAvatar, controller, warnings);
            report.AppendLine("NetworkPlayer prefab: " + (playerPrefab != null ? "OK" : "FAILED"));

            EditorUtility.DisplayProgressBar("Multiplayer setup", "Network manager prefab", 0.85f);
            bool managerOk = playerPrefab != null && BuildManagerPrefab(playerPrefab);
            report.AppendLine("NetworkManager prefab: " + (managerOk ? "OK" : "FAILED"));

            CheckBuildScenes(warnings);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        if (warnings.Count > 0)
        {
            report.AppendLine();
            report.AppendLine("Check these:");
            foreach (string w in warnings)
                report.AppendLine("- " + w);
        }

        report.AppendLine();
        report.AppendLine("Next: link the project to Unity Cloud (Edit > Project Settings > Services) so Relay and Lobby work.");

        Debug.Log("[Multiplayer setup]\n" + report);
        EditorUtility.DisplayDialog("Multiplayer setup", report.ToString(), "OK");
    }

    // ---------------------------------------------------------------- Humanoid copies

    private static Avatar MakeHumanoidCopy(string source, string destination, bool withClips, List<string> warnings)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(source) == null)
        {
            warnings.Add("Couldn't find " + source);
            return null;
        }

        if (AssetDatabase.LoadAssetAtPath<Object>(destination) != null)
            AssetDatabase.DeleteAsset(destination);
        if (!AssetDatabase.CopyAsset(source, destination))
        {
            warnings.Add("Couldn't copy " + source);
            return null;
        }

        var importer = (ModelImporter)AssetImporter.GetAtPath(destination);
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.importAnimation = withClips;
        importer.SaveAndReimport();

        if (withClips)
        {
            // The clips can only be configured after the Humanoid import has produced them
            importer = (ModelImporter)AssetImporter.GetAtPath(destination);
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                bool locomotion = clip.name.Contains("Idle") || clip.name.Contains("Walk") || clip.name.Contains("Run");
                clip.loopTime = locomotion;
                clip.loopPose = locomotion;

                // Stay in place: the network position moves the player, not the animation
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
                // Rotation "Based Upon: Body Orientation" and position "Based Upon: Center of Mass":
                // every clip faces forward and stays centred, so switching idle -> walk doesn't
                // jump or turn the body (the clips were recorded at different spots and headings)
                clip.keepOriginalOrientation = false;
                // Height "Based Upon: Feet": keeps the feet on the ground in every clip. The idle
                // clip's original root height is higher than walk/run, so it floated.
                clip.keepOriginalPositionY = false;
                clip.heightFromFeet = true;
                clip.keepOriginalPositionXZ = false;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(destination).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
            warnings.Add(Path.GetFileName(destination) + ": Unity couldn't map the skeleton to Humanoid automatically. " +
                         "Select it > Rig > Configure... and fix the red bones, then run setup again.");
        return avatar;
    }

    // ---------------------------------------------------------------- Animator

    private static AnimatorController BuildAnimator(List<string> warnings)
    {
        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(AnimsPath)
            .OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__"))
            .ToArray();

        AnimationClip idle = FindClip(clips, IdleClip, warnings);
        AnimationClip walk = FindClip(clips, WalkClip, warnings);
        AnimationClip run = FindClip(clips, RunClip, warnings);

        if (AssetDatabase.LoadAssetAtPath<Object>(ControllerPath) != null)
            AssetDatabase.DeleteAsset(ControllerPath);

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

        AnimatorState locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        if (idle != null) tree.AddChild(idle, 0f);
        if (walk != null) tree.AddChild(walk, WalkBlendSpeed);
        if (run != null) tree.AddChild(run, RunBlendSpeed);

        AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
        baseSm.defaultState = locomotion;

        // Phase 2 parameters (set by NetworkPlayerCombat)
        controller.AddParameter("Weapon", AnimatorControllerParameterType.Int); // 0 gun, 1 baton, 2 none
        controller.AddParameter("Shoot", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Melee", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);
        controller.AddParameter("AimHold", AnimatorControllerParameterType.Float); // always 0: freezes the aim pose

        AnimationClip shoot = FindClip(clips, ShootClip, warnings);
        AnimationClip swing = FindClip(clips, SwingClip, warnings);
        AnimationClip death = FindClip(clips, DeathClip, warnings);

        // Death on the whole body
        if (death != null)
        {
            AnimatorState dead = baseSm.AddState("Death");
            dead.motion = death;
            AnimatorStateTransition toDead = baseSm.AddAnyStateTransition(dead);
            toDead.AddCondition(AnimatorConditionMode.If, 0, "Dead");
            toDead.canTransitionToSelf = false;
            toDead.duration = 0.1f;
            AnimatorStateTransition revive = dead.AddTransition(locomotion);
            revive.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            revive.duration = 0.1f;
        }

        // Upper body: aim the pistol, shoot, swing the baton. Legs keep walking underneath.
        controller.AddLayer("UpperBody");
        AnimatorControllerLayer[] layers = controller.layers;
        layers[1].defaultWeight = 1f;
        layers[1].avatarMask = BuildUpperBodyMask();
        controller.layers = layers;
        AnimatorStateMachine upper = controller.layers[1].stateMachine;

        AnimatorState empty = upper.AddState("Empty");
        empty.writeDefaultValues = false; // no motion: let the walking arms show through
        upper.defaultState = empty;

        if (shoot != null)
        {
            // Holding the gun: the first frame of the shooting clip, frozen
            AnimatorState aim = upper.AddState("GunAim");
            aim.motion = shoot;
            aim.timeParameterActive = true;
            aim.timeParameter = "AimHold";

            AnimatorState fire = upper.AddState("GunShoot");
            fire.motion = shoot;

            AnimatorStateTransition draw = empty.AddTransition(aim);
            draw.AddCondition(AnimatorConditionMode.Equals, 0, "Weapon");
            draw.duration = 0.15f;
            AnimatorStateTransition holster = aim.AddTransition(empty);
            holster.AddCondition(AnimatorConditionMode.NotEqual, 0, "Weapon");
            holster.duration = 0.15f;
            AnimatorStateTransition pull = aim.AddTransition(fire);
            pull.AddCondition(AnimatorConditionMode.If, 0, "Shoot");
            pull.duration = 0.05f;
            AnimatorStateTransition refire = fire.AddTransition(fire);
            refire.AddCondition(AnimatorConditionMode.If, 0, "Shoot");
            refire.duration = 0.05f;
            AnimatorStateTransition back = fire.AddTransition(aim);
            back.hasExitTime = true;
            back.exitTime = 0.9f;
            back.duration = 0.1f;
        }

        if (swing != null)
        {
            AnimatorState melee = upper.AddState("BatonSwing");
            melee.motion = swing;
            melee.speed = 1.5f;
            AnimatorStateTransition start = empty.AddTransition(melee);
            start.AddCondition(AnimatorConditionMode.If, 0, "Melee");
            start.duration = 0.05f;
            AnimatorStateTransition done = melee.AddTransition(empty);
            done.hasExitTime = true;
            done.exitTime = 0.9f;
            done.duration = 0.1f;
        }

        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static AvatarMask BuildUpperBodyMask()
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(MaskPath) != null)
            AssetDatabase.DeleteAsset(MaskPath);

        var mask = new AvatarMask();
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true); // spine, so the torso turns with the arms
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
        AssetDatabase.CreateAsset(mask, MaskPath);
        return mask;
    }

    private static AnimationClip FindClip(AnimationClip[] clips, string name, List<string> warnings)
    {
        AnimationClip clip = clips.FirstOrDefault(c => c.name == name)
                             ?? clips.FirstOrDefault(c => c.name.Contains(name));
        if (clip == null)
            warnings.Add("Animation clip '" + name + "' not found in " + AnimsPath);
        return clip;
    }

    // ---------------------------------------------------------------- Prefabs

    private static GameObject BuildPlayerPrefab(Avatar avatar, AnimatorController controller, List<string> warnings)
    {
        GameObject bodyModel = AssetDatabase.LoadAssetAtPath<GameObject>(BodyPath);
        if (bodyModel == null)
        {
            warnings.Add("No officer body model, so the player prefab wasn't built.");
            return null;
        }

        // Keep any hand-tuned weapon grip from the previous prefab
        HoldPose gunPose = ReadHoldPose(GunHoldName);
        HoldPose batonPose = ReadHoldPose(BatonHoldName);

        var root = new GameObject("NetworkPlayer");
        try
        {
            root.AddComponent<NetworkObject>();

            NetworkTransform nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner; // each player moves their own body
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleZ = false;
            nt.SyncScaleX = false;
            nt.SyncScaleY = false;
            nt.SyncScaleZ = false;
            nt.Interpolate = true;
            // Smoother, more responsive than the default "legacy" lerp for walking characters
            nt.PositionInterpolationType = NetworkTransform.InterpolationTypes.SmoothDampening;
            nt.RotationInterpolationType = NetworkTransform.InterpolationTypes.Lerp;
            nt.PositionMaxInterpolationTime = 0.1f;
            nt.RotationMaxInterpolationTime = 0.1f;
            // Don't send tiny changes (a still player's physics wobble)
            nt.PositionThreshold = 0.01f;
            nt.RotAngleThreshold = 0.5f;

            // Body collider, so teammates are solid (and shootable in Phase 2)
            CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();
            capsule.height = BodyHeight;
            capsule.radius = 0.35f;
            capsule.center = new Vector3(0f, BodyHeight * 0.5f, 0f);

            // Visual body
            var body = (GameObject)PrefabUtility.InstantiatePrefab(bodyModel);
            PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            // Size and position are worked out from the skeleton at runtime (NetworkPlayer.ApplySize)
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one;

            Animator animator = body.GetComponent<Animator>();
            if (animator == null)
                animator = body.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            foreach (Collider c in body.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);

            NetworkPlayer player = root.AddComponent<NetworkPlayer>();
            var so = new SerializedObject(player);
            so.FindProperty("body").objectReferenceValue = body.transform;
            so.FindProperty("bodyAnimator").objectReferenceValue = animator;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Weapons in the right hand (Phase 2)
            Transform hand = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            GameObject gunHold = null, batonHold = null;
            if (hand == null)
            {
                warnings.Add("No right hand bone found, so teammates won't show a weapon in hand.");
            }
            else
            {
                gunHold = BuildHold(hand, GunHoldName, PistolPath, PistolLength, gunPose, warnings);
                batonHold = BuildHold(hand, BatonHoldName, BatonPath, BatonLength, batonPose, warnings);
            }

            NetworkPlayerCombat combat = root.AddComponent<NetworkPlayerCombat>();
            var combatSo = new SerializedObject(combat);
            combatSo.FindProperty("gunInHand").objectReferenceValue = gunHold;
            combatSo.FindProperty("batonInHand").objectReferenceValue = batonHold;
            combatSo.ApplyModifiedPropertiesWithoutUndo();

            return PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ---------------------------------------------------------------- Weapons in hand

    private struct HoldPose
    {
        public bool Found;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    private static HoldPose ReadHoldPose(string holdName)
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (existing == null)
            return default;
        Transform t = existing.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == holdName);
        if (t == null)
            return default;
        return new HoldPose { Found = true, Position = t.localPosition, Rotation = t.localRotation };
    }

    /// <summary>
    /// An empty "hold" object on the hand with the weapon model inside, scaled to a real-world size.
    /// Adjust the hold's position/rotation in the prefab to fix the grip; setup keeps your changes.
    /// </summary>
    private static GameObject BuildHold(Transform hand, string holdName, string modelPath, float length, HoldPose pose, List<string> warnings)
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (model == null)
        {
            warnings.Add("Couldn't find " + modelPath);
            return null;
        }

        var hold = new GameObject(holdName);
        hold.transform.SetParent(hand, false);
        hold.transform.localPosition = pose.Found ? pose.Position : Vector3.zero;
        hold.transform.localRotation = pose.Found ? pose.Rotation : Quaternion.identity;

        var weapon = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(weapon, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        weapon.name = "Model";
        foreach (Collider c in weapon.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(c);

        // Measure at world scale 1, then scale the longest side to the wanted length
        weapon.transform.position = Vector3.zero;
        weapon.transform.rotation = Quaternion.identity;
        weapon.transform.localScale = Vector3.one;
        Renderer[] renderers = weapon.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers)
                b.Encapsulate(r.bounds);
            float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (longest > 0.0001f)
                weapon.transform.localScale = Vector3.one * (length / longest);
        }

        // Into the hold, keeping its world size (the hand bone has its own scale)
        weapon.transform.SetParent(hold.transform, true);
        weapon.transform.localPosition = Vector3.zero;
        weapon.transform.localRotation = Quaternion.identity;

        foreach (Renderer r in weapon.GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        hold.SetActive(false);
        return hold;
    }

    private static bool BuildManagerPrefab(GameObject playerPrefab)
    {
        // Netcode prefab list (Netcode needs every networked prefab registered)
        NetworkPrefabsList list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabListPath);
        if (list == null)
        {
            list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            AssetDatabase.CreateAsset(list, PrefabListPath);
        }
        if (!list.PrefabList.Any(p => p.Prefab == playerPrefab))
            list.Add(new NetworkPrefab { Prefab = playerPrefab });
        EditorUtility.SetDirty(list);

        var go = new GameObject("NetworkManager");
        try
        {
            NetworkManager nm = go.AddComponent<NetworkManager>();
            UnityTransport transport = go.AddComponent<UnityTransport>();

            if (nm.NetworkConfig == null)
                nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = transport;
            nm.NetworkConfig.PlayerPrefab = playerPrefab;
            nm.NetworkConfig.EnableSceneManagement = true;
            // 60 position updates a second instead of 30: smoother teammates, still tiny for 4 players
            nm.NetworkConfig.TickRate = 60;
            nm.NetworkConfig.ConnectionApproval = false;
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(list);

            PrefabUtility.SaveAsPrefabAsset(go, ManagerPrefabPath);
            return true;
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    // ---------------------------------------------------------------- Misc

    // HumanMaterialColorFix only runs on import, so reimport the human models once to apply it
    private static int ReimportHumanModels()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/3D Models/Charecters/Humans" });
        foreach (string guid in guids)
            AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
        return guids.Length;
    }

    private static void CheckBuildScenes(List<string> warnings)
    {
        string[] needed = { MultiplayerSession.MenuScene, MultiplayerSession.GameScene };
        foreach (string scene in needed)
        {
            bool found = EditorBuildSettings.scenes.Any(s => s.enabled && Path.GetFileNameWithoutExtension(s.path) == scene);
            if (!found)
                warnings.Add("Add the " + scene + " scene to File > Build Profiles (scene list).");
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
