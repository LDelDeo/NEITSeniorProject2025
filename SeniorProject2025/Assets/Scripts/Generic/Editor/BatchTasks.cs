using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Entry points for running editor tools from the command line (Unity -batchmode -executeMethod).
/// Example:
///   Unity.exe -batchmode -quit -projectPath . -executeMethod BatchTasks.RaiseHillsAndBake -logFile hills.log
/// </summary>
public static class BatchTasks
{
    private const string MainScene = "Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity";

    public static void RaiseHillsAndBake()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        Physics.SyncTransforms();
        EdgeHills.Raise();
        BakeAllSurfaces();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log("[BatchTasks] Hills raised and NavMesh re-baked.");
    }

    public static void RollCityAndBake()
    {
        RaisedDistrict.ApplyBatch();
        Physics.SyncTransforms();
        BakeAllSurfaces();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log("[BatchTasks] City rolled and NavMesh re-baked.");
    }

    /// <summary>Box colliders on plain cubes with a negative scale (mirrored) warned on every load;
    /// a cube looks the same either way round, so make the scale positive.</summary>
    public static void FixMirroredCubes()
    {
        var scene = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        int fixedCount = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (BoxCollider box in root.GetComponentsInChildren<BoxCollider>(true))
            {
                Vector3 s = box.transform.localScale;
                Vector3 world = box.transform.lossyScale;
                if (world.x >= 0f && world.y >= 0f && world.z >= 0f)
                    continue;
                MeshFilter mf = box.GetComponent<MeshFilter>();
                bool ownMirror = s.x < 0f || s.y < 0f || s.z < 0f; // (not one from a parent)
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name != "Cube" || !ownMirror)
                {
                    Debug.Log($"[BatchTasks] Left mirrored collider alone: {box.name} (mesh {(mf && mf.sharedMesh ? mf.sharedMesh.name : "-")}, scale {s}, world {world})");
                    continue;
                }
                box.transform.localScale = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                fixedCount++;
                Debug.Log($"[BatchTasks] Un-mirrored cube {box.name} ({s} -> {box.transform.localScale})");
            }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[BatchTasks] Fixed {fixedCount} mirrored cubes");
    }

    /// <summary>Re-bakes the city's occlusion culling (the old bake was from before the city changed,
    /// so buildings that had moved or been added vanished when seen from some spots).</summary>
    public static void BakeOcclusion()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        double start = EditorApplication.timeSinceStartup;
        bool ok = StaticOcclusionCulling.Compute();
        Debug.Log($"[BatchTasks] occlusion bake: {ok} in {EditorApplication.timeSinceStartup - start:0} s");
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
    }

    public static void BakeNavMesh()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        BakeAllSurfaces();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
    }

    /// <summary>Saves each shop / casino scene's own sky and ambient light into it (OverlaySceneLook),
    /// so it still looks right when it opens on top of the city.</summary>
    [MenuItem("Tools/Clocked In/Save Overlay Scene Looks")]
    public static void SaveOverlayLooks()
    {
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(s.path);
            if (!s.enabled || name == "MainScene" || name == "MainMenu")
                continue;
            var scene = EditorSceneManager.OpenScene(s.path, OpenSceneMode.Single);
            OverlaySceneLook look = Object.FindFirstObjectByType<OverlaySceneLook>(FindObjectsInactive.Include);
            if (look == null)
                look = new GameObject("OverlaySceneLook").AddComponent<OverlaySceneLook>();
            look.Capture();
            EditorUtility.SetDirty(look);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[BatchTasks] Saved look of {name}: skybox={(look.skybox ? look.skybox.name : "none")} ambient={look.ambientMode} fog={look.fog}");
        }
    }

    /// <summary>Plays the game by itself from the menu and saves screenshots and an error log to
    /// Logs/AutoTest (see AutoTest). From the command line (no -batchmode, it needs a Game view):
    ///   Unity.exe -projectPath . -executeMethod BatchTasks.AutoTestAndQuit</summary>
    [MenuItem("Tools/Clocked In/Auto Test (screenshots + error log)")]
    public static void AutoTestInEditor() => StartAutoTest(false);

    public static void AutoTestAndQuit() => StartAutoTest(true);

    /// <summary>The same, on a brand-new career (wipes the save: back up PlayerPrefs first).</summary>
    public static void AutoTestFreshAndQuit() => StartAutoTest(true, fresh: true);

    /// <summary>Captures the ten loading screen backgrounds into Assets/Resources/LoadingScreens.</summary>
    public static void LoadingShotsAndQuit() => StartAutoTest(true, extra: " loadshots");

    /// <summary>Pictures of the crosshair in each state (pistol, fired, reload, baton, on target).</summary>
    public static void CrosshairShotsAndQuit() => StartAutoTest(true, extra: " xhair");

    /// <summary>The main menu officer card and customiser, then the crosshair/gun shots.</summary>
    public static void MenuShotsAndQuit() => StartAutoTest(true, extra: " menushots");

    /// <summary>Plays each sound effect on the menu and logs how loud the output gets (Logs/AutoTest/log.txt).</summary>
    public static void SfxTestAndQuit() => StartAutoTest(true, extra: " sfxtest");

    /// <summary>Photographs each enemy and NPC model in the city (AutoTest "looktest").</summary>
    public static void LookTestAndQuit() => StartAutoTest(true, extra: " looktest");

    /// <summary>The minimap and big map with two officers on duty (AutoTest "maptest").</summary>
    public static void MapTestAndQuit() => StartAutoTest(true, extra: " maptest");
    public static void PerfTestAndQuit() => StartAutoTest(true, extra: " perftest");

    /// <summary>A Windows build to play, in Builds/ClockedIn (zip that folder to share it).</summary>
    public static void BuildRelease() => BuildTo("Builds/ClockedIn/cLocked In.exe");

    /// <summary>Builds a Windows player to Builds/CoopTest for the two-player test (see CoopAutoTest).</summary>
    public static void BuildCoopTest() => BuildTo("Builds/CoopTest/ClockedIn.exe");

    private static void BuildTo(string exe)
    {
        var scenes = new System.Collections.Generic.List<string>();
        foreach (var s in EditorBuildSettings.scenes) if (s.enabled) scenes.Add(s.path);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = exe,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        Debug.Log("[BatchTasks] build: " + report.summary.result + ", " + report.summary.totalErrors + " errors");
        EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }

    private static void StartAutoTest(bool quit, bool fresh = false, string extra = "")
    {
        System.IO.File.WriteAllText(AutoTest.FlagFile, (quit ? "quit" : "stay") + (fresh ? " fresh" : "") + extra);
        EditorSceneManager.OpenScene("Assets/Scenes/Menus/MainMenu.unity", OpenSceneMode.Single);
        Debug.Log("[BatchTasks] auto-test: entering play mode");
        // A delayCall alone sometimes never ran when the editor window wasn't in front: keep asking
        // from the update loop until play mode starts
        double since = EditorApplication.timeSinceStartup;
        EditorApplication.CallbackFunction tick = null;
        tick = () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.update -= tick;
                return;
            }
            if (EditorApplication.timeSinceStartup - since > 1.0)
            {
                since = EditorApplication.timeSinceStartup;
                EditorApplication.isPlaying = true;
            }
        };
        EditorApplication.update += tick;
        EditorApplication.QueuePlayerLoopUpdate();
    }

    internal static void BakeAllSurfaces()
    {
        foreach (NavMeshSurface s in Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!s.isActiveAndEnabled)
            {
                Debug.Log($"[BatchTasks] Skipping disabled NavMeshSurface on {s.name}");
                continue;
            }
            Debug.Log($"[BatchTasks] Baking NavMeshSurface on {s.name} (agent {s.agentTypeID}, collect {s.collectObjects})");
            string oldPath = s.navMeshData != null ? AssetDatabase.GetAssetPath(s.navMeshData) : "";
            s.BuildNavMesh();
            // Save the baked data as an asset (replacing the old bake), like the inspector's Bake button
            NavMeshData data = s.navMeshData;
            if (data != null && !AssetDatabase.Contains(data))
            {
                string path = oldPath;
                if (string.IsNullOrEmpty(path))
                    path = AssetDatabase.GenerateUniqueAssetPath($"Assets/Scenes/OpenWorldScene/MainScene/NavMesh/NavMesh-{s.name}.asset");
                else
                    AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(data, path);
                Debug.Log($"[BatchTasks]   saved {path}");
            }
            EditorUtility.SetDirty(s);
        }
    }
}
