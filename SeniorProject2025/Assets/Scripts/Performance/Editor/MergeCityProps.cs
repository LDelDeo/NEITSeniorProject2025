using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tools > Clocked In > Merge Sidewalks and Fences: the city has thousands of small identical pieces
/// (2,700+ sidewalk tiles, 300 fences). Each one costs the CPU a little every frame. This combines
/// their meshes into a few big meshes per 100 m area and material, and switches off the originals'
/// renderers. The originals stay (with their colliders), so walking on them works exactly as before.
///
/// Undo: Tools > Clocked In > Unmerge City Props (or Ctrl+Z right after). The merged meshes are
/// saved under Assets/Generated/MergedCityProps.
/// </summary>
public static class MergeCityProps
{
    // Prefabs whose instances get merged (matched by the prefab's file name)
    private static readonly string[] PrefabNames = { "Sidewalk", "PickettFence1" };
    private const float CellSize = 100f;
    private const string RootName = "Merged City Props";
    private const string MeshFolder = "Assets/Generated/MergedCityProps";

    [MenuItem("Tools/Clocked In/Merge Sidewalks and Fences")]
    public static void Merge() => Merge(true);

    public static void Merge(bool tell)
    {
        var scene = EditorSceneManager.GetActiveScene();
        Unmerge(false);

        // Group every renderer of those prefabs by area and material
        var groups = new Dictionary<(Vector2Int cell, Material mat, int layer), List<CombineInstance>>();
        var mergedRenderers = new List<MeshRenderer>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled || !IsTarget(r.gameObject))
                    continue;
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null)
                    continue;
                Mesh mesh = f.sharedMesh;
                Material[] mats = r.sharedMaterials;
                Vector3 c = r.bounds.center;
                var cell = new Vector2Int(Mathf.FloorToInt(c.x / CellSize), Mathf.FloorToInt(c.z / CellSize));
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    var key = (cell, mats[s], r.gameObject.layer);
                    if (!groups.TryGetValue(key, out var list))
                        groups[key] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = r.transform.localToWorldMatrix });
                }
                mergedRenderers.Add(r);
            }

        if (mergedRenderers.Count == 0)
        {
            if (tell) EditorUtility.DisplayDialog("Merge City Props", "Found nothing to merge in this scene.", "OK");
            return;
        }

        if (!AssetDatabase.IsValidFolder("Assets/Generated"))
            AssetDatabase.CreateFolder("Assets", "Generated");
        if (!AssetDatabase.IsValidFolder(MeshFolder))
            AssetDatabase.CreateFolder("Assets/Generated", "MergedCityProps");

        var parent = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(parent, "Merge city props");
        GameObjectUtility.SetStaticEditorFlags(parent, (StaticEditorFlags)~0);

        string sceneTag = scene.name;
        int index = 0;
        foreach (var kv in groups)
        {
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = sceneTag + "_merged_" + index };
            mesh.CombineMeshes(kv.Value.ToArray(), true, true);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            string path = MeshFolder + "/" + mesh.name + ".asset";
            AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject(kv.Key.mat != null ? kv.Key.mat.name + " " + kv.Key.cell : "Merged " + index);
            go.layer = kv.Key.layer;
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = kv.Key.mat;
            GameObjectUtility.SetStaticEditorFlags(go, (StaticEditorFlags)~0);
            index++;
        }

        foreach (MeshRenderer r in mergedRenderers)
        {
            Undo.RecordObject(r, "Merge city props");
            r.enabled = false;
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (tell) EditorUtility.DisplayDialog("Merge City Props",
            "Merged " + mergedRenderers.Count + " renderers into " + index + " meshes.\nSave the scene to keep it.", "OK");
    }

    [MenuItem("Tools/Clocked In/Unmerge City Props")]
    public static void UnmergeMenu() => Unmerge(true);

    public static void Unmerge(bool tell)
    {
        var scene = EditorSceneManager.GetActiveScene();
        int restored = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == RootName)
            {
                Undo.DestroyObjectImmediate(root);
                continue;
            }
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                if (!r.enabled && IsTarget(r.gameObject))
                {
                    Undo.RecordObject(r, "Unmerge city props");
                    r.enabled = true;
                    restored++;
                }
        }
        EditorSceneManager.MarkSceneDirty(scene);
        if (tell)
            EditorUtility.DisplayDialog("Merge City Props", "Turned " + restored + " renderers back on.\nSave the scene to keep it.", "OK");
    }

    private static bool IsTarget(GameObject go)
    {
        GameObject prefabRoot = PrefabUtility.GetNearestPrefabInstanceRoot(go);
        if (prefabRoot == null)
            return false;
        GameObject source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(prefabRoot);
        string path = source != null ? AssetDatabase.GetAssetPath(source) : null;
        if (string.IsNullOrEmpty(path))
            return false;
        string file = Path.GetFileNameWithoutExtension(path);
        foreach (string n in PrefabNames)
            if (file == n)
                return true;
        return false;
    }
}
