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
    public static void NpcInfoBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity");
        var sb = new System.Text.StringBuilder();
        foreach (EnterUpgradeScene e in Object.FindObjectsByType<EnterUpgradeScene>(FindObjectsSortMode.None))
        {
            sb.AppendLine($"NPC {Path(e.transform)} scene {e.gameScene} pos {e.transform.position} rot {e.transform.eulerAngles}");
            for (Transform p = e.transform; p != null; p = p.parent)
            {
                var col = p.GetComponents<Collider>();
                sb.AppendLine($"  {p.name} pos {p.position} rot {p.eulerAngles} colliders {col.Length} kids {p.childCount}");
            }
        }
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t.name.ToLowerInvariant().Contains("station") || t.name.ToLowerInvariant().Contains("precinct") || t.name.ToLowerInvariant().Contains("door"))
            {
                Bounds b = default; bool any = false;
                foreach (Renderer r in t.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                sb.AppendLine($"OBJ {Path(t)} pos {t.position} rot {t.eulerAngles} bounds {(any ? b.ToString() : "-")}");
            }
        System.IO.File.WriteAllText("Logs/NpcInfo.txt", sb.ToString());
    }

    // The precinct's upgrade NPC stood behind the front desk inside; she now waits just outside the
    // glass front, under the station's overhang, facing the street
    public static void MoveStationNpcBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity");
        Physics.SyncTransforms();
        var sb = new System.Text.StringBuilder();
        foreach (EnterUpgradeScene e in Object.FindObjectsByType<EnterUpgradeScene>(FindObjectsSortMode.None))
        {
            if (e.gameScene == null || !e.gameScene.Contains("Upgrade")) continue;
            Transform t = e.transform;
            Vector3 from = t.position + Vector3.up * 1.0f;
            float wall = float.NaN;
            foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.right, 30f, ~0, QueryTriggerInteraction.Ignore))
            {
                sb.AppendLine($"hit {h.distance:0.00} {Path(h.collider.transform)}");
                if (h.collider.transform.IsChildOf(t)) continue;
            }
            for (float sz = 12f; sz <= 48f; sz += 2f)
            {
                float best = float.NaN; string what = "";
                foreach (RaycastHit h in Physics.RaycastAll(new Vector3(-95f, 1.0f, sz), Vector3.left, 40f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.transform.IsChildOf(t.parent) && !h.collider.transform.IsChildOf(t) && (float.IsNaN(best) || h.point.x > best)) { best = h.point.x; what = h.collider.name; }
                sb.AppendLine($"front at z {sz}: x {best:0.00} {what}");
            }
            float overhang = float.NaN;
            foreach (RaycastHit h in Physics.RaycastAll(from + Vector3.right * 6f + Vector3.up * 20f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
                sb.AppendLine($"down at +6: {h.point.y:0.00} {Path(h.collider.transform)}");
            string spot = System.Environment.GetEnvironmentVariable("NPC_SPOT");
            if (!string.IsNullOrEmpty(spot))
            {
                string[] p = spot.Split(',');
                Transform stay = t.Find("Human_01");
                Vector3 stayAt = stay != null ? stay.position : default;
                Quaternion stayRot = stay != null ? stay.rotation : default;
                Undo.RecordObject(t, "Move NPC");
                t.position = new Vector3(float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), t.position.y, float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture));
                if (p.Length > 2) t.rotation = Quaternion.Euler(0f, float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture), 0f);
                // the visible officer (Human_01; the old Merchant model is switched off) comes out with her trigger
                if (stay != null) { Undo.RecordObject(stay, "Move NPC"); stay.localPosition = new Vector3(0.7f, -0.06f, 4.95f); } // her body shows 4.75 m back from this pivot
                // her name floats centred over her head (the label had lopsided margins that pushed the words aside)
                Transform label = t.Find("GameNameText");
                var tmp = label != null ? label.GetComponent<TMPro.TMP_Text>() : null;
                if (tmp != null)
                {
                    Undo.RecordObject(tmp, "Move NPC");
                    tmp.margin = Vector4.zero;
                    tmp.alignment = TMPro.TextAlignmentOptions.Center;
                    var so = new SerializedObject(label);
                    // over where her body actually shows (the model sits off its own pivot)
                    Vector3 head = t.position + Vector3.up * 2.4f;
                    if (stay != null)
                    {
                        Bounds body = default; bool anyBody = false;
                        foreach (Renderer r in stay.GetComponentsInChildren<Renderer>()) { if (!anyBody) { body = r.bounds; anyBody = true; } else body.Encapsulate(r.bounds); }
                        if (anyBody) head = new Vector3(body.center.x, body.max.y + 0.45f, body.center.z);
                        sb.AppendLine($"body {body}");
                    }
                    Vector3 lp = t.InverseTransformPoint(head);
                    so.FindProperty("m_AnchoredPosition").vector2Value = new Vector2(lp.x, lp.y);
                    so.FindProperty("m_LocalPosition").vector3Value = lp;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(tmp);
                }
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
                UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
                sb.AppendLine($"moved to {t.position} rot {t.eulerAngles}");
            }
            sb.AppendLine($"{wall} {overhang}");
            foreach (Transform c in t) sb.AppendLine($"child {c.name} local {c.localPosition} rot {c.localEulerAngles} active {c.gameObject.activeSelf} renderers {c.GetComponentsInChildren<Renderer>(true).Length} enabledR {System.Array.FindAll(c.GetComponentsInChildren<Renderer>(true), r => r.enabled && r.gameObject.activeInHierarchy).Length} col {(t.GetComponent<Collider>() ? t.GetComponent<Collider>().bounds.ToString() : "-")}");
        }
        System.IO.File.WriteAllText("Logs/NpcMove.txt", sb.ToString());
    }

    public static void ZoneBoxesBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity");
        var sb = new System.Text.StringBuilder();
        foreach (string tag in new[] { "suburbsTrigger", "hoodTrigger", "richTrigger", "industrialTrigger" })
            foreach (GameObject z in GameObject.FindGameObjectsWithTag(tag))
                foreach (Collider c in z.GetComponents<Collider>())
                    sb.AppendLine($"{tag} {Path(z.transform)} {c.GetType().Name} min {c.bounds.min} max {c.bounds.max}");
        foreach (Transform t in GameObject.Find("NewCity").transform)
        {
            Bounds b = default; bool any = false;
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>()) { if (r.bounds.size.x > 300f || r.bounds.size.z > 300f) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            sb.AppendLine($"group {t.name} min {b.min} max {b.max}");
        }
        foreach (string zn in new[] { "Zone3", "Zone4 Latest", "Zone2", "Zone1" })
        {
            Transform zt = GameObject.Find("NewCity").transform.Find(zn);
            if (zt == null) continue;
            foreach (Transform g in zt)
                foreach (Transform t in g)
                {
                    Renderer[] rs = t.GetComponentsInChildren<Renderer>();
                    if (rs.Length == 0) continue;
                    Bounds b = rs[0].bounds; foreach (Renderer r in rs) b.Encapsulate(r.bounds);
                    if (b.size.x > 300f || b.size.z > 300f) continue;
                    sb.AppendLine($"piece {zn}/{g.name}/{t.name} c {b.center.x:0},{b.center.z:0} min {b.min.x:0},{b.min.z:0} max {b.max.x:0},{b.max.z:0}");
                }
        }
        System.IO.File.WriteAllText("Logs/ZoneBoxes.txt", sb.ToString());
    }

    // DelDedria's zone box missed its top rows and the blocks to its left: the main box now reaches
    // up to Colezaria, and a second box takes in the left blocks (between Hannara and Morgatelis)
    public static void DelDedriaZoneBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity");
        GameObject zone = GameObject.Find("ZoneTriggers/DelDedria");
        BoxCollider[] boxes = zone.GetComponents<BoxCollider>();
        var sb = new System.Text.StringBuilder($"DelDedria {zone.transform.position} rot {zone.transform.eulerAngles} scale {zone.transform.lossyScale} boxes {boxes.Length}\n");
        void SetWorld(BoxCollider c, float xMin, float xMax, float zMin, float zMax)
        {
            Undo.RecordObject(c, "DelDedria zone");
            Bounds wb = c.bounds;
            Transform t = c.transform;
            Vector3 a = t.InverseTransformPoint(new Vector3(xMin, wb.min.y, zMin));
            Vector3 b = t.InverseTransformPoint(new Vector3(xMax, wb.max.y, zMax));
            c.center = (a + b) * 0.5f;
            c.size = new Vector3(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y), Mathf.Abs(b.z - a.z));
        }
        BoxCollider main = boxes[0];
        SetWorld(main, 128f, 323.2f, -277f, -55f);
        BoxCollider left = boxes.Length > 1 ? boxes[1] : Undo.AddComponent<BoxCollider>(zone);
        left.isTrigger = main.isTrigger;
        left.center = main.center; left.size = main.size;
        SetWorld(left, 30f, 128f, -226f, -92f);
        foreach (BoxCollider c in zone.GetComponents<BoxCollider>())
            sb.AppendLine($"box min {c.bounds.min} max {c.bounds.max} trigger {c.isTrigger}");
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(zone.scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        System.IO.File.WriteAllText("Logs/DelDedria.txt", sb.ToString());
    }

    public static void TintShapesBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity");
        var m = typeof(DistrictMapTint).GetMethod("BuildShape", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        for (int d = 0; d < Districts.Count; d++)
        {
            object[] args = { Districts.PartsOf(d), null, null, null };
            m.Invoke(null, args);
            Texture2D fill = ((Sprite)args[1]).texture, edge = ((Sprite)args[2]).texture;
            var px = edge.GetPixels32(); var fp = fill.GetPixels32();
            var outPx = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++) { byte e = px[i].a, f = fp[i].a; outPx[i] = new Color32((byte)Mathf.Max(e, f / 4), (byte)(f / 3), 40, 255); }
            var t = new Texture2D(edge.width, edge.height); t.SetPixels32(outPx); t.Apply();
            System.IO.File.WriteAllBytes($"Logs/Tint_{Districts.Names[d]}.png", t.EncodeToPNG());
        }
    }

    public static void StageInfoBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        var sb = new StringBuilder();
        var cs = Object.FindFirstObjectByType<CrimeSpawner>(FindObjectsInactive.Include);
        void Locs(string n, GameObject[] a) { sb.Append(n + ":"); if (a != null) foreach (var g in a) if (g) sb.Append($" ({g.transform.position.x:0},{g.transform.position.y:0.0},{g.transform.position.z:0})"); sb.AppendLine(); }
        Locs("drug", cs.drugDealLocations); Locs("fight", cs.streetFightLocations); Locs("vandal", cs.vandalismLocations);
        Locs("robbery", cs.armedRobberyLocations); Locs("bomb", cs.bombPlantLocations); Locs("park", cs.illegalParkedCarLocations);
        foreach (var e in Object.FindObjectsByType<EnterCarScript>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            sb.AppendLine($"car {Path(e.transform)} car={(e.car ? Path(e.car.transform) + " " + e.car.transform.position + " rot " + e.car.transform.eulerAngles : "-")} lights={(e.carLights ? Path(e.carLights.transform) : "-")}");
        var lm = Object.FindFirstObjectByType<LightingManager>(FindObjectsInactive.Include);
        sb.AppendLine("time " + (lm ? lm.TimeOfDay.ToString() : "-"));
        foreach (GameObject p in new[] { cs.armedRobberyPrefab, cs.streetFightPrefab, cs.drugDealPrefab, cs.bombPlantPrefab, cs.vandalismPrefab })
        {
            if (!p) continue;
            sb.AppendLine("PREFAB " + p.name);
            foreach (Transform t in p.GetComponentsInChildren<Transform>(true))
            {
                var an = t.GetComponent<Animator>();
                if (t.parent == p.transform || an)
                    sb.AppendLine($"  {Path(t)} local {t.localPosition} rot {t.localEulerAngles} active {t.gameObject.activeSelf} anim {(an && an.runtimeAnimatorController ? an.runtimeAnimatorController.name + " [" + string.Join(",", System.Array.ConvertAll(an.runtimeAnimatorController.animationClips, c => c.name)) + "]" : "-")}");
            }
        }
        var np = Resources.Load<GameObject>("Multiplayer/NetworkPlayer");
        var na = np.GetComponentInChildren<Animator>(true);
        sb.AppendLine("officer anim " + na.runtimeAnimatorController.name + " [" + string.Join(",", System.Array.ConvertAll(na.runtimeAnimatorController.animationClips, c => c.name)) + "] avatar " + na.avatar);
        System.IO.File.WriteAllText("Logs/StageInfo.txt", sb.ToString());
    }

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
