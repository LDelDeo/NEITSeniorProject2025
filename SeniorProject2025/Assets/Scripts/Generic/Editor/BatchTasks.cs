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

    public static void BakeNavMesh()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        BakeAllSurfaces();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
    }

    private static void BakeAllSurfaces()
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
