using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Clocked In > Copy City Into Main Menu
///
/// The main menu's backdrop was an old, mostly switched-off copy of the city, so the menu's fly-over
/// (MenuFlyover) passed over empty grass. This replaces it with a look-only copy of the current
/// city from MainScene (buildings, roads, sidewalks, terrain, props, street lights): no scripts,
/// colliders, sounds or anything else that would run, just what you see.
///
/// Run it again whenever the city changes. Undo: revert MainMenu.unity in git.
/// </summary>
public static class MenuCityCopy
{
    private const string MenuScenePath = "Assets/Scenes/Menus/MainMenu.unity";
    private const string CityScenePath = "Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity";
    private static readonly string[] CityRoots = { "OldCity", "NewCity", "Merged City Props" };
    private static readonly string[] OldMenuRoots = { "NewCity", "Merged City Props" };
    private const string CopyRootName = "City Backdrop (copy of MainScene)";
    private const int MapMarkerLayer = 10;

    [MenuItem("Tools/Clocked In/Copy City Into Main Menu")]
    public static void Menu() => Run(true);

    public static void Batch() => Run(false);

    private static void Run(bool tell)
    {
        if (tell && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        var menu = EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);
        var city = EditorSceneManager.OpenScene(CityScenePath, OpenSceneMode.Additive);
        EditorSceneManager.SetActiveScene(menu);

        // Out with the old backdrop
        foreach (GameObject g in menu.GetRootGameObjects())
            if (System.Array.IndexOf(OldMenuRoots, g.name) >= 0 || g.name == CopyRootName)
                Object.DestroyImmediate(g);

        var root = new GameObject(CopyRootName);
        SceneManager_Move(root, menu);
        int kept = 0, dropped = 0;
        foreach (GameObject g in city.GetRootGameObjects())
        {
            if (System.Array.IndexOf(CityRoots, g.name) < 0 || !g.activeSelf)
                continue;
            GameObject copy = Object.Instantiate(g, root.transform);
            copy.name = g.name;
            Strip(copy.transform, ref kept, ref dropped);
        }

        EditorSceneManager.CloseScene(city, true);
        EditorSceneManager.MarkSceneDirty(menu);
        EditorSceneManager.SaveScene(menu);
        string msg = $"Copied the city into the main menu: {kept} pieces kept, {dropped} left out.";
        Debug.Log("[MenuCityCopy] " + msg);
        if (tell) EditorUtility.DisplayDialog("Copy City Into Main Menu", msg, "OK");
    }

    private static void SceneManager_Move(GameObject g, UnityEngine.SceneManagement.Scene s) =>
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, s);

    // Keep only what draws; returns false when nothing is left in this branch (it was deleted)
    private static bool Strip(Transform t, ref int kept, ref int dropped)
    {
        GameObject go = t.gameObject;
        if (!go.activeSelf || go.layer == MapMarkerLayer)
        {
            dropped++;
            Object.DestroyImmediate(go);
            return false;
        }
        var kids = new List<Transform>();
        foreach (Transform c in t) kids.Add(c);
        bool anyChild = false;
        foreach (Transform c in kids)
            anyChild |= Strip(c, ref kept, ref dropped);

        // Components: drop everything that isn't drawing (scripts first, they can require others)
        foreach (MonoBehaviour m in go.GetComponents<MonoBehaviour>()) Object.DestroyImmediate(m);
        // A few passes: something can't go while another component still needs it (wheel colliders
        // need their rigidbody), so those go on a later pass
        for (int pass = 0; pass < 3; pass++)
            foreach (Component c in go.GetComponents<Component>())
            {
                if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is Terrain ||
                    c is Light || c is LODGroup || c is ParticleSystem || c is ParticleSystemRenderer)
                    continue;
                if (pass < 2 && (c is Rigidbody || c is AudioSource))
                    continue;
                Object.DestroyImmediate(c);
            }
        MeshRenderer r = go.GetComponent<MeshRenderer>();
        if (r != null && !r.enabled) { Object.DestroyImmediate(r); MeshFilter f = go.GetComponent<MeshFilter>(); if (f != null) Object.DestroyImmediate(f); }

        bool draws = go.GetComponent<MeshRenderer>() != null || go.GetComponent<Terrain>() != null ||
                     go.GetComponent<Light>() != null || go.GetComponent<ParticleSystem>() != null;
        if (!draws && !anyChild)
        {
            dropped++;
            Object.DestroyImmediate(go);
            return false;
        }
        if (draws) kept++;
        return true;
    }
}
