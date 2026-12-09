using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Clocked In > Elevation > Raise Hills Around the City
///
/// Raises rolling hills on the MainScene terrain OUTSIDE the road network, so the flat horizon
/// becomes hills (the "frame the city" step of the Schedule I plan). Nothing inside the city moves:
///  - the city area is the box around every traffic waypoint, plus a margin, and stays flat;
///  - hills fade in over a wide ramp past that, so there is no cliff;
///  - any spot where something stands on the terrain (a building, fence, farm, prop with a
///    collider) is left at its height, with a soft border around it.
///
/// A copy of the terrain is saved first ("... (before hills).asset"), and
/// Tools > Clocked In > Elevation > Remove Hills puts the original heights back. Ctrl+Z also works
/// right after. After raising, select the NavMesh object and press Bake so pedestrians can walk
/// on the new ground (only matters where hills meet walkable areas).
/// </summary>
public static class EdgeHills
{
    // Metres. Tweak and run again (it always starts from the saved original heights).
    private const float CityMargin = 25f;      // flat border kept around the roads
    private const float RampWidth = 80f;       // distance over which the hills grow to full height
    private const float BaseRise = 6f;         // the ground rises at least this much past the ramp
    private const float HillHeight = 30f;      // extra height of the tallest hills
    private const float BigHillScale = 0.010f; // noise frequency of the big hills
    private const float SmallHillScale = 0.035f;
    private const float KeepClear = 6f;        // soft border around things standing on the terrain
    private const float KeepFade = 22f;

    private const string BackupSuffix = " (before hills)";

    [MenuItem("Tools/Clocked In/Elevation/Raise Hills Around the City")]
    public static void Raise()
    {
        Terrain terrain = FindTerrain();
        if (terrain == null) { Dialog("No terrain found in the open scene. Open MainScene first."); return; }
        TerrainData td = terrain.terrainData;

        if (!TryCityBounds(out Rect city))
        {
            Dialog("No traffic waypoints found, so I can't tell where the city is. Open MainScene first.");
            return;
        }

        TerrainData original = Backup(td);
        if (original == null) { Dialog("Couldn't save a backup copy of the terrain, nothing was changed."); return; }

        int res = td.heightmapResolution;
        float[,] heights = original.GetHeights(0, 0, res, res);
        Vector3 size = td.size;
        Vector3 origin = terrain.transform.position;
        float cell = size.x / (res - 1);

        Undo.RegisterCompleteObjectUndo(td, "Raise Hills Around the City");

        // 1) Where does something stand on the terrain? (those spots keep their height)
        bool[,] occupied = new bool[res, res];
        var hits = new RaycastHit[16];
        int outside = 0;
        try
        {
            for (int z = 0; z < res; z++)
            {
                if (z % 16 == 0 && EditorUtility.DisplayCancelableProgressBar("Raising hills", "Finding buildings and props...", (float)z / res))
                    return;
                for (int x = 0; x < res; x++)
                {
                    Vector3 world = origin + new Vector3(x * cell, 0f, z * (size.z / (res - 1)));
                    if (DistanceOutside(city, world.x, world.z) <= 0f)
                        continue;
                    outside++;
                    float ground = origin.y + heights[z, x] * size.y;
                    int n = Physics.RaycastNonAlloc(new Vector3(world.x, ground + 400f, world.z), Vector3.down, hits, 405f, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                        if (!(hits[i].collider is TerrainCollider) && !IsGroundPlane(hits[i].collider) && hits[i].point.y > ground - 1f)
                        {
                            occupied[z, x] = true;
                            break;
                        }
                }
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        if (outside == 0)
        {
            Dialog("The terrain doesn't reach past the city, so there's nowhere to put hills. Make the terrain bigger (Terrain > Settings > Mesh Resolution > Width/Length) and run this again.");
            return;
        }

        // 2) Distance (in metres) from each cell to the nearest occupied cell
        float[,] clear = DistanceField(occupied, res, cell);

        // 3) Hills: grow with distance past the city edge, fade out near anything standing there
        float seedX = Random.Range(0f, 1000f), seedZ = Random.Range(0f, 1000f);
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wx = origin.x + x * cell, wz = origin.z + z * (size.z / (res - 1));
                float d = DistanceOutside(city, wx, wz);
                if (d <= 0f) continue;

                float edge = Mathf.SmoothStep(0f, 1f, d / RampWidth);
                float keep = Mathf.SmoothStep(0f, 1f, (clear[z, x] - KeepClear) / KeepFade);
                float noise = 0.7f * Mathf.PerlinNoise(seedX + wx * BigHillScale, seedZ + wz * BigHillScale)
                            + 0.3f * Mathf.PerlinNoise(seedZ + wx * SmallHillScale, seedX + wz * SmallHillScale);
                float metres = (BaseRise + HillHeight * noise) * edge * keep;
                heights[z, x] = Mathf.Clamp01(heights[z, x] + metres / size.y);
            }

        td.SetHeights(0, 0, heights);
        SnapTrees(td);
        EditorUtility.SetDirty(td);
        EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
        AssetDatabase.SaveAssets();

        Dialog("Hills raised around the city. Play to look around; run it again for a different shape, or Remove Hills to undo.\n\nThen select the NavMesh object and press Bake.");
    }

    [MenuItem("Tools/Clocked In/Elevation/Remove Hills")]
    public static void Remove()
    {
        Terrain terrain = FindTerrain();
        if (terrain == null) { Dialog("No terrain found in the open scene."); return; }
        TerrainData td = terrain.terrainData;
        TerrainData original = AssetDatabase.LoadAssetAtPath<TerrainData>(BackupPath(td));
        if (original == null) { Dialog("There's no saved copy of the terrain, so hills were never raised (or the copy was deleted)."); return; }

        Undo.RegisterCompleteObjectUndo(td, "Remove Hills");
        int res = td.heightmapResolution;
        td.SetHeights(0, 0, original.GetHeights(0, 0, res, res));
        SnapTrees(td);
        EditorUtility.SetDirty(td);
        EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
        AssetDatabase.SaveAssets();
        Dialog("Original terrain heights are back.");
    }

    private static Terrain FindTerrain()
    {
        Terrain best = null;
        foreach (Terrain t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            if (t.terrainData != null && (best == null || t.terrainData.size.x * t.terrainData.size.z > best.terrainData.size.x * best.terrainData.size.z))
                best = t;
        return best;
    }

    // The box around all the roads (traffic waypoints), grown by the margin
    private static bool TryCityBounds(out Rect city)
    {
        city = default;
        WaypointNode[] nodes = Object.FindObjectsByType<WaypointNode>(FindObjectsSortMode.None);
        if (nodes.Length == 0)
            return false;
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (WaypointNode n in nodes)
        {
            Vector3 p = n.transform.position;
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
        }
        city = Rect.MinMaxRect(minX - CityMargin, minZ - CityMargin, maxX + CityMargin, maxZ + CityMargin);
        return true;
    }

    // A big flat ground slab isn't "something standing there" (hills may rise through it)
    private static bool IsGroundPlane(Collider c)
    {
        Bounds b = c.bounds;
        return b.size.x > 120f && b.size.z > 120f && b.size.y < 3f;
    }

    private static float DistanceOutside(Rect r, float x, float z)
    {
        float dx = Mathf.Max(r.xMin - x, 0f, x - r.xMax);
        float dz = Mathf.Max(r.yMin - z, 0f, z - r.yMax);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Two-pass chamfer distance transform (good enough for a soft border)
    private static float[,] DistanceField(bool[,] occupied, int res, float cell)
    {
        const float Big = 1e6f;
        float diag = cell * 1.41421356f;
        var d = new float[res, res];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                d[z, x] = occupied[z, x] ? 0f : Big;

        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float v = d[z, x];
                if (x > 0) v = Mathf.Min(v, d[z, x - 1] + cell);
                if (z > 0) v = Mathf.Min(v, d[z - 1, x] + cell);
                if (x > 0 && z > 0) v = Mathf.Min(v, d[z - 1, x - 1] + diag);
                if (x < res - 1 && z > 0) v = Mathf.Min(v, d[z - 1, x + 1] + diag);
                d[z, x] = v;
            }
        for (int z = res - 1; z >= 0; z--)
            for (int x = res - 1; x >= 0; x--)
            {
                float v = d[z, x];
                if (x < res - 1) v = Mathf.Min(v, d[z, x + 1] + cell);
                if (z < res - 1) v = Mathf.Min(v, d[z + 1, x] + cell);
                if (x < res - 1 && z < res - 1) v = Mathf.Min(v, d[z + 1, x + 1] + diag);
                if (x > 0 && z < res - 1) v = Mathf.Min(v, d[z + 1, x - 1] + diag);
                d[z, x] = v;
            }
        return d;
    }

    // Terrain trees store their height, so put them back on the ground
    private static void SnapTrees(TerrainData td)
    {
        TreeInstance[] trees = td.treeInstances;
        if (trees.Length == 0)
            return;
        for (int i = 0; i < trees.Length; i++)
        {
            Vector3 p = trees[i].position;
            p.y = td.GetInterpolatedHeight(p.x, p.z) / td.size.y;
            trees[i].position = p;
        }
        td.treeInstances = trees;
    }

    private static string BackupPath(TerrainData td)
    {
        string path = AssetDatabase.GetAssetPath(td);
        return path.Substring(0, path.Length - ".asset".Length) + BackupSuffix + ".asset";
    }

    // The first run saves the untouched terrain; later runs start from that copy
    private static TerrainData Backup(TerrainData td)
    {
        string path = BackupPath(td);
        TerrainData existing = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
        if (existing != null)
            return existing;
        if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(td), path))
            return null;
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<TerrainData>(path);
    }

    private static void Dialog(string message) => EditorUtility.DisplayDialog("Hills", message, "OK");
}
