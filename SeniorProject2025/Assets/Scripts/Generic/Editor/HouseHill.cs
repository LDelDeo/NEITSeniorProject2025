using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// The lone house in the top-left corner of the map, raised onto its own hill.
/// Survey (batch): logs what's in that corner so the house can be picked out.
/// </summary>
public static class HouseHill
{
    private const string MainScene = "Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity";

    // The house's paved lot sits around here (x, z); its driveway runs south to Hannara
    private static readonly Vector2 LotPoint = new Vector2(-170f, 245f);
    private const float Lift = 6f;
    private const float RampLength = 40f;

    /// <summary>Raises the lone house (top-left corner of the map) and its lot onto a hill, re-bakes the
    /// NavMesh and copies the city into the main menu again. Undo: revert MainScene, MainMenu, the
    /// NavMesh, MergedCityProps and the terrain in git, and delete Assets/Generated/RaisedDistrict/HouseHillMeshes.asset.</summary>
    public static void ApplyBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        Physics.SyncTransforms();
        if (!FindLot(out Rect lot))
        {
            Debug.LogError("[HouseHill] Couldn't find the house's lot.");
            return;
        }
        Rect area = Rect.MinMaxRect(lot.xMin - 2f, lot.yMin - 2f, lot.xMax + 2f, lot.yMax + 2f);
        Debug.Log($"[HouseHill] Lot x {lot.xMin:0.0}..{lot.xMax:0.0}, z {lot.yMin:0.0}..{lot.yMax:0.0}");
        if (!RaisedDistrict.ApplyLocal(area, Lift, RampLength, "HouseHill"))
            return;
        Physics.SyncTransforms();
        BatchTasks.BakeAllSurfaces();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        MenuCityCopy.Batch();
        Debug.Log("[HouseHill] Done.");
    }

    // The biggest flat slab under LotPoint (the paved lot)
    private static bool FindLot(out Rect lot)
    {
        lot = default;
        float best = 0f;
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                Bounds b = r.bounds;
                float extent = Mathf.Max(b.size.x, b.size.z);
                if (b.size.y > 0.7f || extent < 25f || extent > 90f) continue;
                if (LotPoint.x < b.min.x || LotPoint.x > b.max.x || LotPoint.y < b.min.z || LotPoint.y > b.max.z) continue;
                float area = b.size.x * b.size.z;
                if (area <= best) continue;
                best = area;
                lot = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
                Debug.Log($"[HouseHill] Lot candidate {Path(r.transform)} {b}");
            }
        return best > 0f;
    }

    public static void SurveyBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        var sb = new StringBuilder();
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            sb.AppendLine($"Camera {Path(c.transform)} pos {c.transform.position} rot {c.transform.eulerAngles} ortho {c.orthographic} size {c.orthographicSize}");
        foreach (Terrain t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            sb.AppendLine($"Terrain {t.name} pos {t.transform.position} size {t.terrainData.size} res {t.terrainData.heightmapResolution}");

        // All renderers: overall extent
        Bounds all = default; bool any = false;
        var list = new List<Renderer>();
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!(r is MeshRenderer)) continue;
                list.Add(r);
                if (r.GetComponentInParent<Canvas>() != null) continue;
                if (!any) { all = r.bounds; any = true; } else all.Encapsulate(r.bounds);
            }
        sb.AppendLine($"Extent {all.min} .. {all.max}");

        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string n = go.name.ToLowerInvariant();
            if (n.StartsWith("gatefence") || n.Contains("house") || n.Contains("gate"))
                sb.AppendLine($"Named {Path(go.transform)} pos {go.transform.position} active {go.activeInHierarchy}");
        }

        // Tall things (buildings): their position, to spot the lone one
        foreach (Renderer r in list)
        {
            Bounds b = r.bounds;
            if (b.size.y < 3f || Mathf.Max(b.size.x, b.size.z) < 6f || Mathf.Max(b.size.x, b.size.z) > 150f) continue;
            sb.AppendLine($"Tall {Path(r.transform)} centre {b.center} size {b.size}");
        }
        Debug.Log("[HouseHill survey]\n" + sb);
        System.IO.File.WriteAllText("Logs/HouseHillSurvey.txt", sb.ToString());
    }

    /// <summary>Top-down pictures: the whole city, and the top-left corner.</summary>
    public static void PicturesBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            c.enabled = false;
        if (System.Environment.GetEnvironmentVariable("HOUSEHILL_CASINO") == "1")
            CasinoLighting.Apply(EditorSceneManager.GetActiveScene());
        Shot("Logs/HouseHill_city.png", new Vector3(150f, 0f, -170f), 520f, 1600);
        Shot("Logs/HouseHill_mapcam.png", Vector3.zero, 0f, 1200, Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        string corner = System.Environment.GetEnvironmentVariable("HOUSEHILL_CORNER");
        if (!string.IsNullOrEmpty(corner))
        {
            string[] p = corner.Split(',');
            Shot("Logs/HouseHill_corner.png", new Vector3(float.Parse(p[0]), 0f, float.Parse(p[1])), float.Parse(p[2]), 1400);
        }
        // Side views: "x,y,z>x,y,z;..." (from > to)
        string views = System.Environment.GetEnvironmentVariable("HOUSEHILL_VIEWS");
        if (!string.IsNullOrEmpty(views))
        {
            int i = 0;
            foreach (string v in views.Split(';'))
            {
                string[] ft = v.Split('>');
                Vector3 from = V3(ft[0]), to = V3(ft[1]);
                var go = new GameObject("ViewCam");
                Camera cam = go.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                cam.useOcclusionCulling = false;
                go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
                var rt = new RenderTexture(1600, 900, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                System.IO.File.WriteAllBytes($"Logs/HouseHill_view{i++}.png", tex.EncodeToPNG());
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(go);
            }
        }
    }

    private static void Shot(string file, Vector3 centre, float half, int px, Camera[] mapCam = null)
    {
        var go = new GameObject("ShotCam");
        Camera cam = go.AddComponent<Camera>();
        if (mapCam != null)
        {
            Camera src = System.Array.Find(mapCam, c => c.name == "MapCamera");
            if (src == null) { Object.DestroyImmediate(go); return; }
            cam.CopyFrom(src);
            cam.enabled = false;
        }
        else
        {
            cam.orthographic = true;
            cam.orthographicSize = half;
            go.transform.SetPositionAndRotation(centre + Vector3.up * 600f, Quaternion.Euler(90f, 0f, 0f));
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 2000f;
        }
        cam.useOcclusionCulling = false;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        var rt = new RenderTexture(px, px, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(px, px, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, px, px), 0, 0);
        tex.Apply();
        System.IO.File.WriteAllBytes(file, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
        Debug.Log("[HouseHill] wrote " + file);
    }

    /// <summary>Ground heights along a line (HOUSEHILL_PROBE "x0,z0,x1,z1,steps"): Logs/Probe.txt</summary>
    public static void ProbeBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        Physics.SyncTransforms();
        string[] p = System.Environment.GetEnvironmentVariable("HOUSEHILL_PROBE").Split(',');
        Vector2 a = new Vector2(float.Parse(p[0]), float.Parse(p[1])), b = new Vector2(float.Parse(p[2]), float.Parse(p[3]));
        int steps = int.Parse(p[4]);
        var sb = new StringBuilder();
        for (int i = 0; i <= steps; i++)
        {
            Vector2 q = Vector2.Lerp(a, b, i / (float)steps);
            sb.Append($"({q.x:0.0},{q.y:0.0}):");
            foreach (RaycastHit h in Physics.RaycastAll(new Vector3(q.x, 200f, q.y), Vector3.down, 400f))
                sb.Append($" {h.point.y:0.00}={Path(h.collider.transform)} rot{h.collider.transform.eulerAngles} scale{h.collider.transform.lossyScale} mesh {(h.collider.GetComponent<MeshFilter>() ? h.collider.GetComponent<MeshFilter>().sharedMesh.name + ' ' + h.collider.GetComponent<MeshFilter>().sharedMesh.vertexCount : "-")} ;");
            sb.AppendLine();
        }
        System.IO.File.WriteAllText("Logs/Probe.txt", sb.ToString());
    }

    /// <summary>The city's casino building: bounds, lights and game tables: Logs/CasinoCity.txt</summary>
    public static void CasinoCityBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        var sb = new StringBuilder();
        GameObject casino = GameObject.Find("NewCity/Interactables/Casino");
        if (casino != null)
        {
            Bounds all = default; bool any = false;
            foreach (Renderer r in casino.GetComponentsInChildren<Renderer>())
            { if (!any) { all = r.bounds; any = true; } else all.Encapsulate(r.bounds); }
            sb.AppendLine("Casino bounds " + all);
            foreach (Transform t in casino.transform)
                sb.AppendLine("child " + t.name + " " + t.position);
        }
        foreach (EnterCasinoGame g in Object.FindObjectsByType<EnterCasinoGame>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            sb.AppendLine("game " + Path(g.transform) + " " + g.transform.position);
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (Vector3.Distance(l.transform.position, new Vector3(-171f, 0f, -383f)) < 120f || l.type == LightType.Directional)
                sb.AppendLine($"light {Path(l.transform)} {l.type} {l.color} int {l.intensity} range {l.range} mode {l.lightmapBakeType} pos {l.transform.position} active {l.isActiveAndEnabled}");
        sb.AppendLine($"ambient {RenderSettings.ambientMode} {RenderSettings.ambientLight} int {RenderSettings.ambientIntensity}");
        System.IO.File.WriteAllText("Logs/CasinoCity.txt", sb.ToString());
    }

    /// <summary>Each casino game scene through its own camera: Logs/Casino_*.png</summary>
    public static void CasinoShotsBatch()
    {
        foreach (string path in new[] { "BlackJackScene", "RideTheBusScene", "RouletteScene", "SlotMachineScene" })
        {
            EditorSceneManager.OpenScene("Assets/Scenes/CasinoGamesScene/" + path + ".unity", OpenSceneMode.Single);
            Camera cam = Camera.main;
            if (cam == null) cam = Object.FindFirstObjectByType<Camera>();
            if (cam == null) continue;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            System.IO.File.WriteAllBytes("Logs/Casino_" + path + ".png", tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            var sb = new StringBuilder();
            sb.AppendLine($"ambient {RenderSettings.ambientMode} {RenderSettings.ambientLight} sky {RenderSettings.ambientSkyColor} int {RenderSettings.ambientIntensity} skybox {(RenderSettings.skybox ? RenderSettings.skybox.name : "-")} fog {RenderSettings.fog}");
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                sb.AppendLine($"light {Path(l.transform)} {l.type} {l.color} int {l.intensity} range {l.range} shadows {l.shadows} mode {l.lightmapBakeType} pos {l.transform.position} rot {l.transform.eulerAngles}");
            sb.AppendLine($"camera {cam.transform.position} {cam.transform.eulerAngles} clear {cam.clearFlags} bg {cam.backgroundColor}");
            System.IO.File.WriteAllText("Logs/Casino_" + path + ".txt", sb.ToString());
        }
    }

    private static Vector3 V3(string s)
    {
        string[] p = s.Split(',');
        return new Vector3(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2]));
    }

    private static string Path(Transform t)
    {
        string p = t.name;
        while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }
}
