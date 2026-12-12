using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>
/// Tools > Clocked In > Elevation > Raise Morgatelis
///
/// Lifts one whole district (Morgatelis, uptown) up onto a flat plateau above the rest of the
/// city. The roads leaving it become ramps down to the city, the ground around its edge becomes a
/// grassy bank, and everything else stays flat.
///
/// How: a height field that is the full lift inside the district and fades to nothing over a ramp
/// band around it is added to everything.
///  - Buildings on the bank get a level pad (the ground under them is flattened to the height at
///    their centre), so floors and doors stay level and nothing floats or sinks.
///  - Flat slabs (roads, parking lots, road lines) are rebuilt as fine grids that bend with the
///    ground; their colliders become those bent meshes, so cars drive up the ramps.
///  - Small flat pieces (sidewalk tiles, mud patches) tilt to the slope; everything else just moves up
///    by the ground height under it.
///  - The Terrain gets the same heights added; the low-poly background hills bend too.
///  - Sidewalks and fences are un-merged first and merged again after (MergeCityProps).
///
/// Run it once on the flat city (it refuses to run twice). To undo, revert MainScene.unity, the
/// NavMesh, MergedCityProps and "New Terrain 1.asset" in git, and delete Assets/Generated/RaisedDistrict.
/// </summary>
public static class RaisedDistrict
{
    // ------------------------------------------------------------------ The shape (metres)
    private const string DistrictTag = "richTrigger"; // Morgatelis (see Districts)
    private static float Lift = 7f;              // how high the district sits above the city
    private static float RampLength = 55f;       // the ramps / bank around it (steepest part about 11 degrees)
    private const float PadMargin = 1.5f;       // level ground kept around a building
    private const float PadFade = 8f;           // distance over which the pad blends back into the slope
    private static float GridStep = 2f;         // spacing of the bent road / parking grids
    private static float TerrainDrop = 15f;      // the terrain is lowered by this, so heights can go below the old floor
    private static Rect plateau;
    // A second, local raise (the lone house's hill): a fixed area instead of the district trigger, and
    // only what's near it changes (the city was already raised once, so nothing is rebuilt flat again)
    private static Rect? fixedPlateau;
    private static bool localOnly;

    private static string MeshAssetPath = "Assets/Generated/RaisedDistrict/RaisedDistrictMeshes.asset";
    private static string MarkerName = "RaisedDistrict (applied)";
    private const string MainScene = "Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity";

    // Roots that hold things standing on the ground (everything else, like the UI, cameras, map labels,
    // weather and the invisible edge walls, is left alone)
    private static readonly string[] GroundRoots =
    {
        "OldCity", "NewCity", "NPCS", "CrimeSpawnLocations", "CarWaypoints", "NPCWaypoints",
        "FirstPersonPlayer", "Test_PoliceCar", "ZoneTriggers", "PlayerSpawn", "CarSpawn",
    };

    private struct Pad { public Rect rect; public float height; }

    private static readonly List<Pad> pads = new List<Pad>();
    private static Dictionary<Vector2Int, List<int>> padCells;
    private const float PadCell = 50f;
    private static Mesh meshContainer;
    private static int meshCount, moved, tilted, draped, bent;
    private static readonly StringBuilder report = new StringBuilder();
    // Road / lot / sidewalk pieces on the slope: the terrain is pushed just under them afterwards
    private static readonly List<Transform> onSlope = new List<Transform>();

    public static void ApplyBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        if (Apply(false))
        {
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        }
    }

    /// <summary>A smaller second raise on the already-raised city: lifts the area (x, z rect) by lift
    /// metres with ramps of rampLength around it. Only what's near it changes.</summary>
    public static bool ApplyLocal(Rect area, float lift, float rampLength, string name)
    {
        float oldLift = Lift, oldRamp = RampLength, oldDrop = TerrainDrop;
        string oldPath = MeshAssetPath, oldMarker = MarkerName;
        fixedPlateau = area;
        localOnly = true;
        Lift = lift;
        RampLength = rampLength;
        TerrainDrop = 0f; // the terrain was lowered on the first raise
        MeshAssetPath = "Assets/Generated/RaisedDistrict/" + name + "Meshes.asset";
        MarkerName = name + " (applied)";
        try
        {
            return Apply(false);
        }
        finally
        {
            fixedPlateau = null;
            localOnly = false;
            Lift = oldLift; RampLength = oldRamp; TerrainDrop = oldDrop;
            MeshAssetPath = oldPath; MarkerName = oldMarker;
            padCells = null;
        }
    }

    /// <summary>
    /// The sidewalk tiles on the Morgatelis ramps were each tilted as one flat piece, so neighbouring
    /// tiles met with little steps where the slope changes. Each tile keeps its tilt, but its slab and
    /// inner panel are rebuilt as fine grids nudged onto one smooth surface blended from all the tiles'
    /// own slopes, so neighbours meet flush and the panel keeps its 1 cm over the slab.
    /// </summary>
    public static void RebendSlopeTilesBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        report.Clear();
        meshCount = 0;
        MergeCityProps.Unmerge(false);
        Physics.SyncTransforms();

        // Every sidewalk tile: its slab ("Main") gives the tile's plane
        tilePlanes.Clear();
        var tiles = new List<Transform>();
        foreach (Transform root in Roots())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(false))
            {
                if (t.name != "Main" || t.parent == null || !UnderSidewalks(t)) continue;
                MeshFilter mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name.Contains("(raised)")) continue;
                tilePlanes.Add(new TilePlane { point = t.TransformPoint(mf.sharedMesh.bounds.center), normal = t.up });
                tiles.Add(t);
            }
        tileCells.Clear();
        for (int i = 0; i < tilePlanes.Count; i++)
        {
            var key = new Vector2Int(Mathf.FloorToInt(tilePlanes[i].point.x / TileCell), Mathf.FloorToInt(tilePlanes[i].point.z / TileCell));
            if (!tileCells.TryGetValue(key, out var list)) tileCells[key] = list = new List<int>();
            list.Add(i);
        }

        string oldPath = MeshAssetPath;
        MeshAssetPath = "Assets/Generated/RaisedDistrict/SlopeTilesMeshes.asset";
        PrepareMeshAsset();
        MeshAssetPath = oldPath;

        int fixedTiles = 0, pieces = 0;
        float oldStep = GridStep;
        GridStep = 0.3f;
        for (int i = 0; i < tiles.Count; i++)
        {
            Transform main = tiles[i];
            TilePlane own = tilePlanes[i];
            if (Vector3.Angle(own.normal, Vector3.up) > 20f) continue;
            // Only tiles the smooth surface actually moves (the ones on or next to a slope)
            Bounds lb = main.GetComponent<MeshFilter>().sharedMesh.bounds;
            float most = 0f;
            for (int k = 0; k < 9; k++)
            {
                Vector3 local = lb.center + Vector3.Scale(lb.extents, new Vector3(k % 3 - 1, 0f, k / 3 - 1));
                Vector3 w = main.TransformPoint(local);
                most = Mathf.Max(most, Mathf.Abs(Smooth(w.x, w.z, own.point.y) - PlaneY(own, w.x, w.z)));
            }
            if (most < 0.004f) continue;
            correctionPlane = own;
            foreach (MeshFilter mf in main.parent.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf.sharedMesh == null || mf.sharedMesh.name.Contains("(raised)")) continue;
                if (IsSimple(mf.sharedMesh) && mf.sharedMesh.vertexCount <= 24) Slab(mf.transform);
                else BendMesh(mf.transform);
                pieces++;
            }
            correctionPlane = null;
            fixedTiles++;
        }
        GridStep = oldStep;

        AssetDatabase.SaveAssets();
        MergeCityProps.Merge(false);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log($"[RaisedDistrict] Slope tiles: {fixedTiles} of {tiles.Count} tiles smoothed, {pieces} pieces, {meshCount} meshes\n" + report);
    }

    // What each piece was in the flat city (a tilted tile no longer looks flat, a bent road no longer thin)
    private static readonly Dictionary<string, Kind> oldKinds = new Dictionary<string, Kind>();

    private static string KeyOf(Transform t)
    {
        var sb = new StringBuilder();
        for (Transform p = t; p != null; p = p.parent)
            sb.Insert(0, "/" + p.name + "#" + p.GetSiblingIndex());
        return sb.ToString();
    }

    private static void RecordKinds(Transform t)
    {
        if (!t.gameObject.activeInHierarchy) return;
        Kind kind = Classify(t, out _);
        oldKinds[KeyOf(t)] = kind;
        if (kind == Kind.Container)
            foreach (Transform c in t) RecordKinds(c);
    }

    private const string OldSceneTemp = "Assets/Scenes/_RaiseSourceTemp.unity";

    // The scene as it was just before the first raise: its buildings give the exact level pads that
    // the raise used, so the ground shape of that raise can be worked out again
    private static bool LoadOriginalPads(string oldScenePath)
    {
        System.IO.File.Copy(oldScenePath, OldSceneTemp, true);
        AssetDatabase.ImportAsset(OldSceneTemp);
        try
        {
            EditorSceneManager.OpenScene(OldSceneTemp, OpenSceneMode.Single);
            MergeCityProps.Unmerge(false);
            Physics.SyncTransforms();
            pads.Clear();
            padCells = null;
            if (!FindPlateau()) return false;
            oldKinds.Clear();
            foreach (Transform root in Roots())
                RecordKinds(root);
            foreach (Transform root in Roots())
                Walk(root, collectOnly: true);
            return true;
        }
        finally
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(OldSceneTemp);
        }
    }

    public static void DiagBatch()
    {
        string old = System.Environment.GetEnvironmentVariable("RAISE_OLD_SCENE");
        if (!LoadOriginalPads(old)) { Debug.LogError("no plateau in old scene"); return; }
        var sb = new StringBuilder($"plateau {plateau}, {pads.Count} pads\n");
        foreach (Pad p in pads)
            if (DistanceOutside(plateau, p.rect.center.x, p.rect.center.y) > 0f && DistanceOutside(plateau, p.rect.center.x, p.rect.center.y) < RampLength + 10f)
                sb.AppendLine($"bank pad {p.rect} h {p.height:0.00}");
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        BuildPadIndex();
        foreach (Transform root in Roots())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(false))
            {
                if (t.name != "Main" || !UnderSidewalks(t)) continue;
                Vector3 p = t.position;
                float a = Vector3.Angle(t.up, Vector3.up);
                if (a < 0.3f) continue;
                Vector3 n = Normal(p.x, p.z);
                sb.AppendLine($"{t.parent.name} at ({p.x:0.0},{p.y:0.00},{p.z:0.0}) tilt {a:0.0} up {t.up.x:0.000},{t.up.z:0.000} hills {n.x:0.000},{n.z:0.000} H {Height(p.x, p.z):0.00} diff {Vector3.Angle(t.up, n):0.0}");
            }
        System.IO.File.WriteAllText("Logs/Diag.txt", sb.ToString());
    }

    // ------------------------------------------------------------------ Clean banks

    // The first raise levelled the ground around every building on the bank (and the Welcome sign),
    // and that levelling reached over the roads next to them: the road and sidewalks got a bump. This
    // puts the roads, sidewalks and the ground beside them back on the plain slope (like the house
    // hill), fading back to the levelled ground over a few metres so buildings stay level.
    private const float CleanCell = 0.5f, CleanFade = 6f;
    private static float[,] cleanD;
    private static Vector2 cleanOrigin;
    private static int cleanW, cleanH;
    private static int cleanMoved, cleanTilted, cleanMeshes, missingKinds;

    public static void CleanBanksBatch()
    {
        string old = System.Environment.GetEnvironmentVariable("RAISE_OLD_SCENE");
        if (!LoadOriginalPads(old)) { Debug.LogError("[RaisedDistrict] No plateau in the original scene."); return; }
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        BuildPadIndex();
        report.Clear();
        meshCount = 0; cleanMoved = cleanTilted = cleanMeshes = missingKinds = 0;
        onSlope.Clear();
        MergeCityProps.Unmerge(false);
        Physics.SyncTransforms();

        // The grid of corrections around the bank
        float reach = RampLength + PadMargin + PadFade + 5f;
        cleanOrigin = new Vector2(plateau.xMin - reach, plateau.yMin - reach);
        cleanW = Mathf.CeilToInt((plateau.width + 2f * reach) / CleanCell) + 1;
        cleanH = Mathf.CeilToInt((plateau.height + 2f * reach) / CleanCell) + 1;
        float[,] dist = PavedDistance(out bool[,] paved, out int pavedCells);
        cleanD = new float[cleanW, cleanH];
        float most = 0f;
        for (int x = 0; x < cleanW; x++)
            for (int z = 0; z < cleanH; z++)
            {
                float wx = cleanOrigin.x + x * CleanCell, wz = cleanOrigin.y + z * CleanCell;
                float diff = Hills(wx, wz) - Height(wx, wz);
                if (Mathf.Abs(diff) < 1e-4f) continue;
                float wgt = 1f - Mathf.SmoothStep(0f, 1f, dist[x, z] * CleanCell / CleanFade);
                // a building's own footprint stays level
                if (InsidePad(wx, wz, 0.5f)) wgt = paved[x, z] ? wgt : 0f;
                cleanD[x, z] = diff * wgt;
                most = Mathf.Max(most, Mathf.Abs(cleanD[x, z]));
            }
        report.AppendLine($"{pavedCells} paved cells, largest correction {most:0.00} m");

        string oldPath = MeshAssetPath;
        MeshAssetPath = "Assets/Generated/RaisedDistrict/CleanBanksMeshes.asset";
        PrepareMeshAsset();
        MeshAssetPath = oldPath;

        foreach (Transform root in Roots())
            CleanWalk(root);

        foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            TerrainData td = terrain.terrainData;
            int res = td.heightmapResolution;
            float[,] h = td.GetHeights(0, 0, res, res);
            Vector3 o = terrain.transform.position, size = td.size;
            int changed = 0;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float d = D(o.x + x * size.x / (res - 1), o.z + z * size.z / (res - 1));
                    if (d == 0f) continue;
                    h[z, x] = Mathf.Clamp01(h[z, x] + d / size.y);
                    changed++;
                }
            KeepUnder(h, res, o, size);
            td.SetHeights(0, 0, h);
            EditorUtility.SetDirty(td);
            report.AppendLine($"Terrain {terrain.name}: {changed} points reshaped");
        }

        AssetDatabase.SaveAssets();
        MergeCityProps.Merge(false);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        padCells = null;
        Debug.Log($"[RaisedDistrict] Clean banks: {cleanMoved} moved, {cleanTilted} re-tilted, {cleanMeshes} meshes reshaped, {missingKinds} not in the old scene\n" + report);
    }

    // DelDedria (see the DelDedria zone boxes): its buildings on the bank up to Morgatelis tilt with the hill
    private static readonly Rect[] TiltAreas =
    {
        Rect.MinMaxRect(128f, -277f, 323f, -55f),
        Rect.MinMaxRect(30f, -226f, 128f, -92f),
    };

    /// <summary>
    /// The DelDedria buildings on the bank up to Morgatelis stood level on flat pads cut into the hill.
    /// This takes their pads away (the ground under and around them goes back to the plain slope, the
    /// same way CleanBanks did for the roads) and tilts each building with the hill, its middle staying
    /// where it was. Needs RAISE_OLD_SCENE (the flat city's MainScene) like CleanBanks.
    /// Undo: revert MainScene, MainMenu, the NavMesh, MergedCityProps and the terrain in git, and delete
    /// Assets/Generated/RaisedDistrict/BankHousesMeshes.asset.
    /// </summary>
    public static void TiltBankHousesBatch()
    {
        string old = System.Environment.GetEnvironmentVariable("RAISE_OLD_SCENE");
        if (!LoadOriginalPads(old)) { Debug.LogError("[RaisedDistrict] No plateau in the original scene."); return; }
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        report.Clear();
        meshCount = 0; cleanMoved = cleanTilted = cleanMeshes = missingKinds = 0;
        onSlope.Clear();
        MergeCityProps.Unmerge(false);
        Physics.SyncTransforms();

        // The pads to take away: DelDedria buildings on the bank (not on the flat or up on the plateau)
        var targets = new List<Pad>();
        var keep = new List<Pad>();
        foreach (Pad p in pads)
        {
            Vector2 c = p.rect.center;
            float h = Hills(c.x, c.y);
            bool inArea = false;
            foreach (Rect a in TiltAreas) inArea |= a.Contains(c);
            if (inArea && h > 0.05f && h < Lift - 0.05f) targets.Add(p);
            else keep.Add(p);
        }
        report.AppendLine($"{targets.Count} bank pads in DelDedria");
        if (targets.Count == 0) { Debug.LogError("[RaisedDistrict] No DelDedria bank pads found."); return; }

        float reach = RampLength + PadMargin + PadFade + 5f;
        cleanOrigin = new Vector2(plateau.xMin - reach, plateau.yMin - reach);
        cleanW = Mathf.CeilToInt((plateau.width + 2f * reach) / CleanCell) + 1;
        cleanH = Mathf.CeilToInt((plateau.height + 2f * reach) / CleanCell) + 1;
        float[,] dist = PavedDistance(out bool[,] paved, out _);

        // The ground now (the raise with every pad, then CleanBanks' fade onto the slope near paving)
        BuildPadIndex();
        var now = new float[cleanW, cleanH];
        for (int x = 0; x < cleanW; x++)
            for (int z = 0; z < cleanH; z++)
            {
                float wx = cleanOrigin.x + x * CleanCell, wz = cleanOrigin.y + z * CleanCell;
                float h = Height(wx, wz), hills = Hills(wx, wz);
                float w = 1f - Mathf.SmoothStep(0f, 1f, dist[x, z] * CleanCell / CleanFade);
                if (InsidePad(wx, wz, 0.5f) && !paved[x, z]) w = 0f;
                now[x, z] = h + w * (hills - h);
            }
        // ... and the same without the DelDedria bank pads
        pads.Clear();
        pads.AddRange(keep);
        BuildPadIndex();
        cleanD = new float[cleanW, cleanH];
        float most = 0f;
        for (int x = 0; x < cleanW; x++)
            for (int z = 0; z < cleanH; z++)
            {
                float wx = cleanOrigin.x + x * CleanCell, wz = cleanOrigin.y + z * CleanCell;
                float h = Height(wx, wz), hills = Hills(wx, wz);
                float w = 1f - Mathf.SmoothStep(0f, 1f, dist[x, z] * CleanCell / CleanFade);
                if (InsidePad(wx, wz, 0.5f) && !paved[x, z]) w = 0f;
                float d = h + w * (hills - h) - now[x, z];
                if (Mathf.Abs(d) < 1e-4f) continue;
                cleanD[x, z] = d;
                most = Mathf.Max(most, Mathf.Abs(d));
            }
        report.AppendLine($"largest ground change {most:0.00} m");

        // The buildings standing on those pads (found before anything moves)
        var tilt = new List<Transform>();
        foreach (Transform root in Roots())
            FindBuildingsOn(root, targets, tilt);

        string oldPath = MeshAssetPath;
        MeshAssetPath = "Assets/Generated/RaisedDistrict/BankHousesMeshes.asset";
        PrepareMeshAsset();
        MeshAssetPath = oldPath;

        // Ground pieces, props and the terrain follow the ground change
        foreach (Transform root in Roots())
            CleanWalk(root);
        foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            TerrainData td = terrain.terrainData;
            int res = td.heightmapResolution;
            float[,] hm = td.GetHeights(0, 0, res, res);
            Vector3 o = terrain.transform.position, size = td.size;
            int changed = 0;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float d = D(o.x + x * size.x / (res - 1), o.z + z * size.z / (res - 1));
                    if (d == 0f) continue;
                    hm[z, x] = Mathf.Clamp01(hm[z, x] + d / size.y);
                    changed++;
                }
            KeepUnder(hm, res, o, size);
            td.SetHeights(0, 0, hm);
            EditorUtility.SetDirty(td);
            report.AppendLine($"Terrain {terrain.name}: {changed} points reshaped");
        }

        // Each building tilts with the hill about the middle of its base (which is already at the
        // slope's height there), settled a little into the ground so no edge floats
        foreach (Transform t in tilt)
        {
            if (!TryBounds(t, out Bounds b)) continue;
            Vector3 pivot = new Vector3(b.center.x, b.min.y, b.center.z);
            Vector3 n = HillsNormal(b.center.x, b.center.z);
            Quaternion q = Quaternion.FromToRotation(Vector3.up, n);
            q.ToAngleAxis(out float ang, out Vector3 axis);
            Undo.RecordObject(t, "Tilt bank houses");
            if (ang > 0.05f && axis.sqrMagnitude > 0.5f) t.RotateAround(pivot, axis, ang);
            t.position += Vector3.down * 0.12f;
            report.AppendLine($"tilted {t.name} at ({b.center.x:0.0}, {b.center.z:0.0}) by {ang:0.0} deg");
        }

        AssetDatabase.SaveAssets();
        MergeCityProps.Merge(false);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        padCells = null;
        cleanD = null;
        Debug.Log($"[RaisedDistrict] Bank houses: {tilt.Count} buildings tilted, {cleanMoved} moved, {cleanMeshes} meshes reshaped\n" + report);
    }

    private static void FindBuildingsOn(Transform t, List<Pad> targets, List<Transform> found)
    {
        if (!t.gameObject.activeInHierarchy) return;
        Kind kind = Classify(t, out Bounds b);
        if (kind == Kind.Container)
        {
            foreach (Transform c in t) FindBuildingsOn(c, targets, found);
            return;
        }
        if (kind != Kind.Building) return;
        foreach (Pad p in targets)
            if (DistanceOutside(p.rect, b.center.x, b.center.z) < 1f) { found.Add(t); return; }
    }

    // The plain slope's up direction (no pads)
    private static Vector3 HillsNormal(float x, float z)
    {
        const float e = 1.5f;
        float dx = Hills(x + e, z) - Hills(x - e, z);
        float dz = Hills(x, z + e) - Hills(x, z - e);
        return new Vector3(-dx, 2f * e, -dz).normalized;
    }

    // Which cells of the correction grid are paved (roads, sidewalks, lots), and each cell's distance
    // in cells to the nearest paved one
    private static float[,] PavedDistance(out bool[,] paved, out int pavedCells)
    {
        paved = new bool[cleanW, cleanH];
        pavedCells = 0;
        foreach (Transform root in Roots())
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf.sharedMesh == null || !UnderPaving(mf.transform)) continue;
                Mesh m = mf.sharedMesh;
                if (!m.isReadable) continue;
                Vector3[] v = m.vertices;
                int[] tri = m.triangles;
                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                var w = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) w[i] = l2w.MultiplyPoint3x4(v[i]);
                for (int k = 0; k + 2 < tri.Length; k += 3)
                    pavedCells += Rasterize(paved, w[tri[k]], w[tri[k + 1]], w[tri[k + 2]]);
            }
        
        // distance (in cells) to the nearest paved cell, two-pass chamfer
        var dist = new float[cleanW, cleanH];
        const float Big = 1e6f, Diag = 1.4142f;
        for (int x = 0; x < cleanW; x++) for (int z = 0; z < cleanH; z++) dist[x, z] = paved[x, z] ? 0f : Big;
        for (int z = 0; z < cleanH; z++)
            for (int x = 0; x < cleanW; x++)
            {
                float d = dist[x, z];
                if (x > 0) d = Mathf.Min(d, dist[x - 1, z] + 1f);
                if (z > 0) d = Mathf.Min(d, dist[x, z - 1] + 1f);
                if (x > 0 && z > 0) d = Mathf.Min(d, dist[x - 1, z - 1] + Diag);
                if (x < cleanW - 1 && z > 0) d = Mathf.Min(d, dist[x + 1, z - 1] + Diag);
                dist[x, z] = d;
            }
        for (int z = cleanH - 1; z >= 0; z--)
            for (int x = cleanW - 1; x >= 0; x--)
            {
                float d = dist[x, z];
                if (x < cleanW - 1) d = Mathf.Min(d, dist[x + 1, z] + 1f);
                if (z < cleanH - 1) d = Mathf.Min(d, dist[x, z + 1] + 1f);
                if (x < cleanW - 1 && z < cleanH - 1) d = Mathf.Min(d, dist[x + 1, z + 1] + Diag);
                if (x > 0 && z < cleanH - 1) d = Mathf.Min(d, dist[x - 1, z + 1] + Diag);
                dist[x, z] = d;
            }
        return dist;
    }

    private static bool UnderPaving(Transform t)
    {
        for (Transform p = t; p != null; p = p.parent)
        {
            string n = p.name.ToLowerInvariant();
            if (n == "sidewalks" || n.StartsWith("roads") || n.StartsWith("parking")) return true;
        }
        return false;
    }

    private static bool InsidePad(float x, float z, float margin)
    {
        if (padCells == null) return false;
        var key = new Vector2Int(Mathf.FloorToInt(x / PadCell), Mathf.FloorToInt(z / PadCell));
        if (!padCells.TryGetValue(key, out List<int> list)) return false;
        foreach (int i in list)
            if (DistanceOutside(pads[i].rect, x, z) <= margin) return true;
        return false;
    }

    private static int Rasterize(bool[,] grid, Vector3 a, Vector3 b, Vector3 c)
    {
        float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
        float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
        int x0 = Mathf.Max(0, Mathf.FloorToInt((minX - cleanOrigin.x) / CleanCell)), x1 = Mathf.Min(cleanW - 1, Mathf.CeilToInt((maxX - cleanOrigin.x) / CleanCell));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((minZ - cleanOrigin.y) / CleanCell)), z1 = Mathf.Min(cleanH - 1, Mathf.CeilToInt((maxZ - cleanOrigin.y) / CleanCell));
        if (x0 > x1 || z0 > z1) return 0;
        float det = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
        int count = 0;
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                if (grid[x, z]) continue;
                float px = cleanOrigin.x + x * CleanCell, pz = cleanOrigin.y + z * CleanCell;
                bool inside;
                if (Mathf.Abs(det) < 1e-6f) inside = false;
                else
                {
                    float u = ((px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z)) / det;
                    float v = ((b.x - a.x) * (pz - a.z) - (px - a.x) * (b.z - a.z)) / det;
                    inside = u >= -0.05f && v >= -0.05f && u + v <= 1.05f;
                }
                if (inside) { grid[x, z] = true; count++; }
            }
        return count;
    }

    // The correction at (x, z), read from the grid
    private static float D(float x, float z)
    {
        if (cleanD == null) return 0f;
        float fx = (x - cleanOrigin.x) / CleanCell, fz = (z - cleanOrigin.y) / CleanCell;
        int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
        if (ix < 0 || iz < 0 || ix >= cleanW - 1 || iz >= cleanH - 1) return 0f;
        float tx = fx - ix, tz = fz - iz;
        float a = Mathf.Lerp(cleanD[ix, iz], cleanD[ix + 1, iz], tx), b = Mathf.Lerp(cleanD[ix, iz + 1], cleanD[ix + 1, iz + 1], tx);
        return Mathf.Lerp(a, b, tz);
    }

    private static Vector3 NewNormal(float x, float z)
    {
        const float e = 1.5f;
        float dx = Height(x + e, z) + D(x + e, z) - Height(x - e, z) - D(x - e, z);
        float dz = Height(x, z + e) + D(x, z + e) - Height(x, z - e) - D(x, z - e);
        return new Vector3(-dx, 2f * e, -dz).normalized;
    }

    private static float MostD(Bounds b)
    {
        float m = 0f;
        for (int i = 0; i < 9; i++)
        {
            float x = Mathf.Lerp(b.min.x, b.max.x, (i % 3) * 0.5f), z = Mathf.Lerp(b.min.z, b.max.z, (i / 3) * 0.5f);
            m = Mathf.Max(m, Mathf.Abs(D(x, z)));
        }
        return m;
    }

    // Was this piece tilted to the slope by the first raise? (its up matches that slope's normal)
    private static bool RaiseTilted(Transform t, out Bounds b)
    {
        b = default;
        if (Vector3.Angle(t.up, Vector3.up) < 0.3f || !TryBounds(t, out b)) return false;
        return Vector3.Angle(t.up, Normal(b.center.x, b.center.z)) < 1f;
    }

    private static bool HasRaisedInside(Transform t)
    {
        foreach (Transform c in t.GetComponentsInChildren<Transform>(false))
        {
            if (c == t) continue;
            MeshFilter mf = c.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name.Contains("(raised)")) return true;
            if (RaiseTilted(c, out _)) return true;
        }
        return false;
    }

    private static void CleanWalk(Transform t)
    {
        if (!t.gameObject.activeInHierarchy) return;
        if (t.GetComponent<Terrain>() != null || t.name == "Island" || t.GetComponent<Canvas>() != null) return;
        if (t.name == "Ground1" || (t.parent != null && t.parent.name == "BGTerrain")) return;

        // a mesh the raise bent: bend it on by the correction
        MeshFilter own = t.GetComponent<MeshFilter>();
        if (own != null && own.sharedMesh != null && own.sharedMesh.name.Contains("(raised)"))
        {
            if (own.sharedMesh.isReadable && MostD(t.GetComponent<Renderer>() != null ? t.GetComponent<Renderer>().bounds : new Bounds(t.position, Vector3.one)) >= 0.002f)
            {
                Mesh m = Object.Instantiate(own.sharedMesh);
                string baseName = own.sharedMesh.name.Replace(" (raised)", "");
                Matrix4x4 l2w = t.localToWorldMatrix, w2l = t.worldToLocalMatrix;
                Vector3[] v = m.vertices;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 w = l2w.MultiplyPoint3x4(v[i]);
                    w.y += D(w.x, w.z);
                    v[i] = w2l.MultiplyPoint3x4(w);
                }
                m.vertices = v;
                m.RecalculateNormals();
                Assign(t, SaveMesh(m, baseName));
                cleanMeshes++;
                onSlope.Add(t);
            }
            var kids0 = new List<Transform>();
            foreach (Transform c in t) kids0.Add(c);
            foreach (Transform c in kids0) CleanWalk(c);
            return;
        }

        // a piece the raise tilted: untilt it and tilt it to the clean slope
        if (RaiseTilted(t, out Bounds tb))
        {
            if (MostD(tb) < 0.002f) return;
            Vector3 c = tb.center;
            float hOld = Height(c.x, c.z);
            Undo.RecordObject(t, "Clean banks");
            Quaternion qOld = Quaternion.FromToRotation(Vector3.up, Normal(c.x, c.z));
            Quaternion qNew = Quaternion.FromToRotation(Vector3.up, NewNormal(c.x, c.z));
            Vector3 flat = c - Vector3.up * hOld;
            t.position -= Vector3.up * hOld;
            Quaternion turn = qNew * Quaternion.Inverse(qOld);
            turn.ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 0.001f && axis.sqrMagnitude > 0.5f) t.RotateAround(flat, axis, ang);
            t.position += Vector3.up * (hOld + D(c.x, c.z));
            cleanTilted++;
            foreach (MeshFilter pf in t.GetComponentsInChildren<MeshFilter>(false)) onSlope.Add(pf.transform);
            return;
        }

        Kind kind = Classify(t, out Bounds b);
        if (kind == Kind.Skip) return;
        if (kind == Kind.Container || (t.childCount > 0 && HasRaisedInside(t)))
        {
            var kids = new List<Transform>();
            foreach (Transform c in t) kids.Add(c);
            foreach (Transform c in kids) CleanWalk(c);
            return;
        }
        Vector3 at = kind == Kind.Marker || b.size == Vector3.zero ? t.position : b.center;
        float d = D(at.x, at.z);
        if (Mathf.Abs(d) < 0.002f) return;
        Undo.RecordObject(t, "Clean banks");
        t.position += Vector3.up * d;
        cleanMoved++;
    }

    private struct TilePlane { public Vector3 point, normal; }
    private const float TileCell = 4f, TileReach = 4.5f;
    private static readonly List<TilePlane> tilePlanes = new List<TilePlane>();
    private static readonly Dictionary<Vector2Int, List<int>> tileCells = new Dictionary<Vector2Int, List<int>>();
    private static TilePlane? correctionPlane;

    private static float PlaneY(TilePlane p, float x, float z) =>
        p.point.y - (p.normal.x * (x - p.point.x) + p.normal.z * (z - p.point.z)) / p.normal.y;

    // The tiles' planes near (x, z), blended by distance: one smooth surface through all of them.
    // Only tiles at about the same height count (so a sidewalk never pulls toward one on another level)
    private static float Smooth(float x, float z, float nearY)
    {
        int cx = Mathf.FloorToInt(x / TileCell), cz = Mathf.FloorToInt(z / TileCell);
        float sumW = 0f, sum = 0f;
        for (int dx = -2; dx <= 2; dx++)
            for (int dz = -2; dz <= 2; dz++)
            {
                if (!tileCells.TryGetValue(new Vector2Int(cx + dx, cz + dz), out var list)) continue;
                foreach (int i in list)
                {
                    TilePlane p = tilePlanes[i];
                    if (Vector3.Angle(p.normal, Vector3.up) > 20f) continue;
                    float d = Mathf.Sqrt((p.point.x - x) * (p.point.x - x) + (p.point.z - z) * (p.point.z - z));
                    if (d >= TileReach) continue;
                    float y = PlaneY(p, x, z);
                    if (Mathf.Abs(y - nearY) > 1.5f) continue;
                    float w = 1f - d / TileReach;
                    w *= w;
                    sumW += w;
                    sum += w * y;
                }
            }
        return sumW > 0f ? sum / sumW : nearY;
    }

    private static bool UnderSidewalks(Transform t)
    {
        for (Transform p = t.parent; p != null; p = p.parent)
            if (p.name == "Sidewalks") return true;
        return false;
    }

    [MenuItem("Tools/Clocked In/Elevation/Raise Morgatelis")]
    public static void ApplyMenu() => Apply(true);

    private static bool Apply(bool tell)
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (GameObject.Find(MarkerName) != null)
        {
            Say(tell, "Morgatelis is already raised. Revert MainScene in git first to run it again.");
            return false;
        }
        report.Clear();
        moved = tilted = draped = bent = meshCount = 0;
        pads.Clear();
        onSlope.Clear();

        if (fixedPlateau.HasValue)
            plateau = fixedPlateau.Value;
        else if (!FindPlateau())
        {
            Say(tell, "Couldn't find the district's trigger (tag " + DistrictTag + ").");
            return false;
        }
        report.AppendLine($"Plateau: x {plateau.xMin:0}..{plateau.xMax:0}, z {plateau.yMin:0}..{plateau.yMax:0}");

        MergeCityProps.Unmerge(false);
        // The new-game spots (WorldSpawns) as scene objects, so they move with the ground
        if (GameObject.Find("PlayerSpawn") == null)
            new GameObject("PlayerSpawn").transform.position = WorldSpawns.FlatPlayer;
        if (GameObject.Find("CarSpawn") == null)
            new GameObject("CarSpawn").transform.position = WorldSpawns.FlatCar;
        Physics.SyncTransforms();

        // 1) Find the buildings (for their level pads). Nothing moves yet.
        foreach (Transform root in Roots())
            Walk(root, collectOnly: true);
        BuildPadIndex();
        report.AppendLine($"Pads: {pads.Count}");

        // 2) Move, tilt and bend everything
        PrepareMeshAsset();
        foreach (Transform root in Roots())
            Walk(root, collectOnly: false);
        RaiseTerrain();

        AssetDatabase.SaveAssets();
        MergeCityProps.Merge(false);

        var marker = new GameObject(MarkerName);
        marker.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);

        report.AppendLine($"Moved {moved}, tilted {tilted}, bent {draped} slabs, bent {bent} meshes, {meshCount} new meshes");
        Debug.Log("[RaisedDistrict]\n" + report);
        Say(tell, "Morgatelis is raised. Bake the NavMesh next (select OldCity/Ground1 > Bake), then save the scene.\n\n" + report);
        return true;
    }

    // ------------------------------------------------------------------ Height field

    // The district's area on the ground, from its trigger boxes (before anything moves)
    private static bool FindPlateau()
    {
        bool any = false;
        Bounds all = default;
        foreach (GameObject go in GameObject.FindGameObjectsWithTag(DistrictTag))
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                if (!any) { all = c.bounds; any = true; }
                else all.Encapsulate(c.bounds);
            }
        plateau = any ? Rect.MinMaxRect(all.min.x, all.min.z, all.max.x, all.max.z) : default;
        return any;
    }

    // The same height everywhere under these bounds?
    private static bool Level(Bounds b, out float level)
    {
        level = Height(b.center.x, b.center.z);
        int nx = Mathf.Clamp(Mathf.CeilToInt(b.size.x / 3f), 1, 200), nz = Mathf.Clamp(Mathf.CeilToInt(b.size.z / 3f), 1, 200);
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                float h = Height(Mathf.Lerp(b.min.x, b.max.x, i / (float)nx), Mathf.Lerp(b.min.z, b.max.z, j / (float)nz));
                if (Mathf.Abs(h - level) > 0.01f) return false;
            }
        return true;
    }

    // Full lift on the district, fading to nothing over the ramp band around it
    private static float Hills(float x, float z)
    {
        float d = DistanceOutside(plateau, x, z);
        return Lift * (1f - Mathf.SmoothStep(0f, 1f, d / RampLength));
    }

    /// <summary>How much the ground at (x, z) goes up (or down) from the old flat city.</summary>
    public static float Height(float x, float z)
    {
        float hills = Hills(x, z);
        if (padCells == null)
            return hills;
        var key = new Vector2Int(Mathf.FloorToInt(x / PadCell), Mathf.FloorToInt(z / PadCell));
        if (!padCells.TryGetValue(key, out List<int> list))
            return hills;
        float maxW = 0f, sumW = 0f, sum = 0f;
        foreach (int i in list)
        {
            Pad p = pads[i];
            float d = DistanceOutside(p.rect, x, z);
            if (d >= PadMargin + PadFade) continue;
            float w = 1f - Mathf.SmoothStep(0f, 1f, (d - PadMargin) / PadFade);
            if (w <= 0f) continue;
            maxW = Mathf.Max(maxW, w);
            sumW += w;
            sum += w * p.height;
        }
        return sumW > 0f ? Mathf.Lerp(hills, sum / sumW, maxW) : hills;
    }

    private static Vector3 Normal(float x, float z)
    {
        const float e = 1.5f;
        float dx = Height(x + e, z) - Height(x - e, z);
        float dz = Height(x, z + e) - Height(x, z - e);
        return new Vector3(-dx, 2f * e, -dz).normalized;
    }

    private static float DistanceOutside(Rect r, float x, float z)
    {
        float dx = Mathf.Max(r.xMin - x, 0f, x - r.xMax);
        float dz = Mathf.Max(r.yMin - z, 0f, z - r.yMax);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private static void BuildPadIndex()
    {
        padCells = new Dictionary<Vector2Int, List<int>>();
        float reach = PadMargin + PadFade;
        for (int i = 0; i < pads.Count; i++)
        {
            Rect r = pads[i].rect;
            int x0 = Mathf.FloorToInt((r.xMin - reach) / PadCell), x1 = Mathf.FloorToInt((r.xMax + reach) / PadCell);
            int z0 = Mathf.FloorToInt((r.yMin - reach) / PadCell), z1 = Mathf.FloorToInt((r.yMax + reach) / PadCell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    var key = new Vector2Int(cx, cz);
                    if (!padCells.TryGetValue(key, out var list)) padCells[key] = list = new List<int>();
                    list.Add(i);
                }
        }
    }

    // ------------------------------------------------------------------ Walking the scene

    private static IEnumerable<Transform> Roots()
    {
        foreach (GameObject go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (System.Array.IndexOf(GroundRoots, go.name) >= 0 && go.activeInHierarchy)
                yield return go.transform;
    }

    private enum Kind { Skip, Container, Marker, Slab, BendMesh, Tilt, Building, Thing }

    private static void Walk(Transform t, bool collectOnly)
    {
        if (!t.gameObject.activeInHierarchy)
            return;
        Kind kind = Classify(t, out Bounds b);
        switch (kind)
        {
            case Kind.Skip:
                return;
            case Kind.Container:
                // Copy the list first: nothing is re-parented, but be safe
                var kids = new List<Transform>();
                foreach (Transform c in t) kids.Add(c);
                foreach (Transform c in kids) Walk(c, collectOnly);
                return;
            case Kind.Building:
                if (collectOnly)
                {
                    pads.Add(new Pad
                    {
                        rect = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z),
                        height = Hills(b.center.x, b.center.z),
                    });
                    return;
                }
                Move(t, Height(b.center.x, b.center.z));
                return;
        }
        if (collectOnly)
            return;
        // Most of the city is all on the flat or all on top of the plateau: those pieces only move
        // (or stay put) instead of being rebuilt as bent grids
        if ((kind == Kind.Slab || kind == Kind.Tilt || (kind == Kind.BendMesh && localOnly) || (kind == Kind.BendMesh && t.name != "Ground1" && (t.parent == null || t.parent.name != "BGTerrain")))
            && Level(b, out float level))
        {
            if (level > 0.001f) Move(t, level);
            return;
        }
        switch (kind)
        {
            case Kind.Marker: Move(t, Height(t.position.x, t.position.z)); break;
            case Kind.Thing: Move(t, Height(b.center.x, b.center.z)); break;
            case Kind.Tilt: Tilt(t, b.center); break;
            case Kind.Slab: Slab(t); break;
            case Kind.BendMesh: BendMesh(t); break;
        }
    }

    private static Kind Classify(Transform t, out Bounds b)
    {
        b = default;
        string name = t.name;
        if (t.GetComponent<Terrain>() != null || name == "Island" || t.GetComponent<Canvas>() != null)
            return Kind.Skip;

        // The two big ground planes: the terrain covers the city, so the old collider-only plane goes,
        // and the visible one under the outskirts bends
        if (name == "Ground1")
            return Kind.BendMesh;
        if (t.parent != null && t.parent.name == "BGTerrain")
            return Kind.BendMesh;

        // Things that move by themselves or only mark a spot
        if (t.GetComponent<NavMeshAgent>() != null || t.GetComponent<WaypointNode>() != null ||
            t.GetComponent<Rigidbody>() != null || t.GetComponent<Animator>() != null)
            return Kind.Marker;

        bool hasBounds = TryBounds(t, out b);
        if (!hasBounds)
            return t.childCount > 0 && !HasOwnShape(t) ? Kind.Container : Kind.Marker;

        float extent = Mathf.Max(b.size.x, b.size.z);
        bool flat = b.size.y < 0.7f;
        MeshFilter mf = t.GetComponent<MeshFilter>();

        if (t.childCount > 0 && !HasOwnShape(t) && (extent > 90f || t.parent == null || IsZoneGroup(t)))
            return Kind.Container;

        if (flat)
        {
            if (extent <= 6f) return Kind.Tilt;
            if (mf != null && mf.sharedMesh != null && t.childCount == 0)
                return IsSimple(mf.sharedMesh) ? Kind.Slab : Kind.BendMesh;
            if (t.childCount > 0) return Kind.Container; // a group of flat pieces
            return Kind.Tilt;
        }

        // A loose group of separate things (a row of trees): each one sits on its own spot
        string lower = name.ToLowerInvariant();
        bool plant = lower.Contains("tree") || lower.Contains("bush") || lower.Contains("light") || lower.Contains("pole") || lower.Contains("fence");
        if (plant && t.childCount > 1 && !HasOwnShape(t) && extent > 8f)
            return Kind.Container;

        // A building: big enough footprint to need level ground under it
        if (!plant && extent >= 7f && Mathf.Min(b.size.x, b.size.z) >= 4f && b.size.y > 2f)
            return Kind.Building;
        return Kind.Thing;
    }

    // Zone folders sometimes have a pivot far away, so their bounds alone don't say "folder"
    private static bool IsZoneGroup(Transform t)
    {
        string n = t.name.ToLowerInvariant();
        return n.StartsWith("zone") || n.Contains("buildings") || n.StartsWith("roads") || n.StartsWith("parking") ||
               n.StartsWith("streetlights") || n.StartsWith("props") || n.StartsWith("fenc") || n.StartsWith("farms") ||
               n == "sidewalks" || n == "interactables" || n.StartsWith("aesthetics") || n.EndsWith("locos") ||
               n == "bgterrain" || n.StartsWith("smoke for");
    }

    private static bool HasOwnShape(Transform t) => t.GetComponent<Renderer>() != null || t.GetComponent<Collider>() != null;

    private static bool IsSimple(Mesh m) => m.vertexCount <= 130 && m.subMeshCount == 1;

    // World bounds of the solid parts (mesh renderers and colliders; particles and UI don't count)
    private static bool TryBounds(Transform t, out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>(false))
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || r.bounds.size == Vector3.zero) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        foreach (Collider c in t.GetComponentsInChildren<Collider>(false))
        {
            if (c.isTrigger || c.bounds.size == Vector3.zero) continue;
            if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
        }
        return any;
    }

    // ------------------------------------------------------------------ Moves

    private static void Move(Transform t, float dy)
    {
        Undo.RecordObject(t, "Raised district");
        t.position += Vector3.up * dy;
        moved++;
    }

    private static void Tilt(Transform t, Vector3 centre)
    {
        Undo.RecordObject(t, "Raised district");
        Vector3 n = Normal(centre.x, centre.z);
        Quaternion q = Quaternion.FromToRotation(Vector3.up, n);
        q.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 0.01f && axis.sqrMagnitude > 0.5f)
            t.RotateAround(centre, axis, angle);
        t.position += Vector3.up * Height(centre.x, centre.z);
        tilted++;
        onSlope.Add(t);
    }

    // ------------------------------------------------------------------ Bent meshes

    private static void PrepareMeshAsset()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Generated"))
            AssetDatabase.CreateFolder("Assets", "Generated");
        if (!AssetDatabase.IsValidFolder("Assets/Generated/RaisedDistrict"))
            AssetDatabase.CreateFolder("Assets/Generated", "RaisedDistrict");
        AssetDatabase.DeleteAsset(MeshAssetPath);
        meshContainer = new Mesh { name = "RaisedDistrict" };
        AssetDatabase.CreateAsset(meshContainer, MeshAssetPath);
    }

    private static Mesh SaveMesh(Mesh m, string name)
    {
        m.name = name + " (raised)";
        m.RecalculateBounds();
        AssetDatabase.AddObjectToAsset(m, meshContainer);
        meshCount++;
        return m;
    }

    private static Vector3 Displace(Matrix4x4 l2w, Matrix4x4 w2l, Vector3 local)
    {
        Vector3 w = l2w.MultiplyPoint3x4(local);
        if (correctionPlane.HasValue)
        {
            // the piece keeps its tilt and only moves onto the smooth tile surface
            TilePlane p = correctionPlane.Value;
            float py = PlaneY(p, w.x, w.z);
            w.y += Smooth(w.x, w.z, py) - py;
        }
        else w.y += Height(w.x, w.z);
        return w2l.MultiplyPoint3x4(w);
    }

    // Any mesh: push each vertex up by the ground height under it
    private static void BendMesh(Transform t)
    {
        MeshFilter mf = t.GetComponent<MeshFilter>();
        Mesh src = mf != null ? mf.sharedMesh : null;
        MeshCollider mc = t.GetComponent<MeshCollider>();
        if (src == null)
        {
            // collider-only ground: the terrain covers it now
            if (mc != null) { Undo.RecordObject(mc, "Raised district"); mc.enabled = false; }
            return;
        }
        if (t.name == "Ground1" && t.parent != null && t.parent.name == "OldCity")
        {
            // renderer is off and the terrain lies on it: drop its collider instead of bending 900 m of plane
            if (mc != null) { Undo.RecordObject(mc, "Raised district"); mc.enabled = false; }
            return;
        }
        if (t.name == "Ground1" && !localOnly)
        {
            GroundStrip(t, src);
            return;
        }
        Mesh m = Object.Instantiate(src);
        Matrix4x4 l2w = t.localToWorldMatrix, w2l = t.worldToLocalMatrix;
        Vector3[] v = m.vertices;
        for (int i = 0; i < v.Length; i++) v[i] = Displace(l2w, w2l, v[i]);
        m.vertices = v;
        m.RecalculateNormals();
        Assign(t, SaveMesh(m, src.name));
        bent++;
    }

    private static void Assign(Transform t, Mesh m)
    {
        MeshFilter mf = t.GetComponent<MeshFilter>();
        if (mf != null) { Undo.RecordObject(mf, "Raised district"); mf.sharedMesh = m; }
        BoxCollider box = t.GetComponent<BoxCollider>();
        MeshCollider mc = t.GetComponent<MeshCollider>();
        if (box != null)
        {
            bool enabled = box.enabled;
            PhysicsMaterial mat = box.sharedMaterial;
            Undo.DestroyObjectImmediate(box);
            mc = Undo.AddComponent<MeshCollider>(t.gameObject);
            mc.sharedMaterial = mat;
            mc.enabled = enabled;
        }
        if (mc != null) { Undo.RecordObject(mc, "Raised district"); mc.sharedMesh = m; }
    }

    // A cube or plane slab: rebuild it as a fine grid (top, plus sides when it has thickness) that bends
    private static void Slab(Transform t)
    {
        MeshFilter mf = t.GetComponent<MeshFilter>();
        Mesh src = mf.sharedMesh;
        Bounds lb = src.bounds;
        Vector3 s = t.lossyScale;
        float worldX = Mathf.Abs(lb.size.x * s.x), worldZ = Mathf.Abs(lb.size.z * s.z), worldY = Mathf.Abs(lb.size.y * s.y);
        int nx = Mathf.Max(1, Mathf.CeilToInt(worldX / GridStep)), nz = Mathf.Max(1, Mathf.CeilToInt(worldZ / GridStep));
        bool sides = worldY > 0.02f;
        float top = lb.max.y, bottom = lb.min.y;

        // Top face texture mapping (x, z) -> uv, taken from one upward triangle of the original
        if (!TopUvMap(src, out Vector2 uv0, out Vector2 uvX, out Vector2 uvZ))
        {
            uv0 = Vector2.zero; uvX = new Vector2(1f / Mathf.Max(lb.size.x, 1e-4f), 0f); uvZ = new Vector2(0f, 1f / Mathf.Max(lb.size.z, 1e-4f));
            uv0 = -uvX * lb.min.x - uvZ * lb.min.z;
        }

        Matrix4x4 l2w = t.localToWorldMatrix, w2l = t.worldToLocalMatrix;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        int Vertex(float x, float y, float z)
        {
            verts.Add(Displace(l2w, w2l, new Vector3(x, y, z)));
            uvs.Add(uv0 + uvX * x + uvZ * z);
            return verts.Count - 1;
        }
        void Tri(int a, int b2, int c, Vector3 want)
        {
            Vector3 n = Vector3.Cross(verts[b2] - verts[a], verts[c] - verts[a]);
            if (Vector3.Dot(n, want) >= 0f) { tris.Add(a); tris.Add(b2); tris.Add(c); }
            else { tris.Add(a); tris.Add(c); tris.Add(b2); }
        }

        float X(int i) => Mathf.Lerp(lb.min.x, lb.max.x, (float)i / nx);
        float Z(int j) => Mathf.Lerp(lb.min.z, lb.max.z, (float)j / nz);

        // top
        int start = verts.Count;
        for (int j = 0; j <= nz; j++)
            for (int i = 0; i <= nx; i++)
                Vertex(X(i), top, Z(j));
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                int a = start + j * (nx + 1) + i, b2 = a + 1, c = a + nx + 1, d = c + 1;
                Tri(a, c, b2, Vector3.up);
                Tri(b2, c, d, Vector3.up);
            }

        if (sides)
        {
            // four skirts from the top edge down to the bottom
            void Skirt(int count, System.Func<int, Vector2> at, Vector3 outward)
            {
                int s0 = verts.Count;
                for (int k = 0; k <= count; k++)
                {
                    Vector2 p = at(k);
                    Vertex(p.x, top, p.y);
                    Vertex(p.x, bottom, p.y);
                }
                for (int k = 0; k < count; k++)
                {
                    int a = s0 + k * 2, b2 = a + 1, c = a + 2, d = a + 3;
                    Tri(a, b2, c, outward);
                    Tri(c, b2, d, outward);
                }
            }
            Skirt(nx, i => new Vector2(X(i), lb.min.z), Vector3.back);
            Skirt(nx, i => new Vector2(X(i), lb.max.z), Vector3.forward);
            Skirt(nz, j => new Vector2(lb.min.x, Z(j)), Vector3.left);
            Skirt(nz, j => new Vector2(lb.max.x, Z(j)), Vector3.right);
        }

        var m = new Mesh();
        if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        Assign(t, SaveMesh(m, t.name));
        draped++;
        onSlope.Add(t);
    }

    private static bool TopUvMap(Mesh m, out Vector2 uv0, out Vector2 uvX, out Vector2 uvZ)
    {
        uv0 = uvX = uvZ = Vector2.zero;
        Vector3[] v = m.vertices;
        Vector2[] uv = m.uv;
        int[] tri = m.triangles;
        if (uv == null || uv.Length != v.Length) return false;
        float topY = m.bounds.max.y;
        for (int k = 0; k + 2 < tri.Length; k += 3)
        {
            Vector3 a = v[tri[k]], b = v[tri[k + 1]], c = v[tri[k + 2]];
            if (Mathf.Abs(a.y - topY) > 1e-4f || Mathf.Abs(b.y - topY) > 1e-4f || Mathf.Abs(c.y - topY) > 1e-4f) continue;
            // Solve uv = uv0 + uvX * x + uvZ * z from the three corners
            float det = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(det) < 1e-8f) continue;
            Vector2 du1 = uv[tri[k + 1]] - uv[tri[k]], du2 = uv[tri[k + 2]] - uv[tri[k]];
            uvX = (du1 * (c.z - a.z) - du2 * (b.z - a.z)) / det;
            uvZ = (du2 * (b.x - a.x) - du1 * (c.x - a.x)) / det;
            uv0 = uv[tri[k]] - uvX * a.x - uvZ * a.z;
            return true;
        }
        return false;
    }

    // The visible ground plane: the terrain now covers the city, so only the part past the terrain's
    // edge is rebuilt (as a bending grid); the rest of the plane would just sit under the terrain
    private static void GroundStrip(Transform t, Mesh src)
    {
        Terrain terrain = Object.FindFirstObjectByType<Terrain>();
        Rect covered = Rect.zero;
        if (terrain != null)
        {
            Vector3 p = terrain.transform.position, s = terrain.terrainData.size;
            covered = Rect.MinMaxRect(p.x + 3f, p.z + 3f, p.x + s.x - 3f, p.z + s.z - 3f);
        }
        Bounds lb = src.bounds;
        Matrix4x4 l2w = t.localToWorldMatrix, w2l = t.worldToLocalMatrix;
        Vector3 s3 = t.lossyScale;
        const float step = 2.5f;
        int nx = Mathf.CeilToInt(Mathf.Abs(lb.size.x * s3.x) / step), nz = Mathf.CeilToInt(Mathf.Abs(lb.size.z * s3.z) / step);
        TopUvMap(src, out Vector2 uv0, out Vector2 uvX, out Vector2 uvZ);

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        var index = new Dictionary<int, int>();
        int V(int i, int j)
        {
            int key = j * (nx + 1) + i;
            if (index.TryGetValue(key, out int at)) return at;
            float x = Mathf.Lerp(lb.min.x, lb.max.x, (float)i / nx), z = Mathf.Lerp(lb.min.z, lb.max.z, (float)j / nz);
            verts.Add(Displace(l2w, w2l, new Vector3(x, lb.max.y, z)));
            uvs.Add(uv0 + uvX * x + uvZ * z);
            index[key] = verts.Count - 1;
            return verts.Count - 1;
        }
        bool Inside(int i, int j)
        {
            Vector3 w = l2w.MultiplyPoint3x4(new Vector3(Mathf.Lerp(lb.min.x, lb.max.x, (float)i / nx), 0f, Mathf.Lerp(lb.min.z, lb.max.z, (float)j / nz)));
            return covered.Contains(new Vector2(w.x, w.z));
        }
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                if (Inside(i, j) && Inside(i + 1, j) && Inside(i, j + 1) && Inside(i + 1, j + 1)) continue;
                int a = V(i, j), b = V(i + 1, j), c = V(i, j + 1), d = V(i + 1, j + 1);
                foreach (var tri3 in new[] { (a, c, b), (b, c, d) })
                {
                    Vector3 n = Vector3.Cross(verts[tri3.Item2] - verts[tri3.Item1], verts[tri3.Item3] - verts[tri3.Item1]);
                    if (n.y >= 0f) { tris.Add(tri3.Item1); tris.Add(tri3.Item2); tris.Add(tri3.Item3); }
                    else { tris.Add(tri3.Item1); tris.Add(tri3.Item3); tris.Add(tri3.Item2); }
                }
            }
        var m = new Mesh();
        if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        Assign(t, SaveMesh(m, "Ground strip"));
        report.AppendLine($"Ground strip: {verts.Count} vertices");
        draped++;
    }

    // ------------------------------------------------------------------ Terrain

    private static void RaiseTerrain()
    {
        foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            TerrainData td = terrain.terrainData;
            Undo.RegisterCompleteObjectUndo(td, "Raised district");
            Undo.RecordObject(terrain.transform, "Raised district");
            int res = td.heightmapResolution;
            float[,] h = td.GetHeights(0, 0, res, res);
            Vector3 origin = terrain.transform.position, size = td.size;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float wx = origin.x + x * size.x / (res - 1), wz = origin.z + z * size.z / (res - 1);
                    h[z, x] = Mathf.Clamp01(h[z, x] + (TerrainDrop + Height(wx, wz)) / size.y);
                }
            KeepUnder(h, res, origin + Vector3.down * TerrainDrop, size);
            td.SetHeights(0, 0, h);
            terrain.transform.position = origin + Vector3.down * TerrainDrop;
            EditorUtility.SetDirty(td);
            report.AppendLine($"Terrain {terrain.name}: lowered {TerrainDrop} m and raised by the city heights");
        }
    }

    // The terrain's grid follows the slope a little differently from the finer road grids, so on the
    // ramps grass poked up through the roads. Push the terrain just under every piece on the slope.
    private const float Clearance = 0.12f;

    private static void KeepUnder(float[,] h, int res, Vector3 origin, Vector3 size)
    {
        int lowered = 0;
        foreach (Transform t in onSlope)
        {
            MeshFilter mf = t != null ? t.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) continue;
            var probe = new GameObject("KeepUnderProbe");
            probe.transform.SetPositionAndRotation(t.position, t.rotation);
            probe.transform.localScale = t.lossyScale;
            MeshCollider mc = probe.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            Physics.SyncTransforms();
            Bounds b = mc.bounds;
            // one terrain cell either side too, so the terrain triangles along a road edge stay under it
            float cellX = size.x / (res - 1), cellZ = size.z / (res - 1);
            b.Expand(new Vector3(cellX * 2f, 0f, cellZ * 2f));
            int x0 = Mathf.Clamp(Mathf.FloorToInt((b.min.x - origin.x) / size.x * (res - 1)), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((b.max.x - origin.x) / size.x * (res - 1)), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((b.min.z - origin.z) / size.z * (res - 1)), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((b.max.z - origin.z) / size.z * (res - 1)), 0, res - 1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float wx = origin.x + x * size.x / (res - 1), wz = origin.z + z * size.z / (res - 1);
                    float lowest = float.MaxValue;
                    for (int k = 0; k < 5; k++)
                    {
                        float ox = k == 1 ? cellX : k == 2 ? -cellX : 0f, oz = k == 3 ? cellZ : k == 4 ? -cellZ : 0f;
                        if (mc.Raycast(new Ray(new Vector3(wx + ox, b.max.y + 5f, wz + oz), Vector3.down), out RaycastHit hit, b.size.y + 10f))
                            lowest = Mathf.Min(lowest, hit.point.y);
                    }
                    if (lowest == float.MaxValue)
                        continue;
                    float cap = (lowest - Clearance - origin.y) / size.y;
                    if (h[z, x] > cap) { h[z, x] = Mathf.Max(0f, cap); lowered++; }
                }
            Object.DestroyImmediate(probe);
        }
        report.AppendLine($"Terrain lowered under slope pieces at {lowered} points");
    }

    private static void Say(bool tell, string message)
    {
        if (tell) EditorUtility.DisplayDialog("Raised District", message, "OK");
        else Debug.Log("[RaisedDistrict] " + message);
    }
}
