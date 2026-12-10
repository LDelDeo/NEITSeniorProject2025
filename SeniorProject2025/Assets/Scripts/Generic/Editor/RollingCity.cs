using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>
/// Tools > Clocked In > Elevation > Make the City Roll
///
/// Turns the flat city into gently rolling ground: roads, parking lots, sidewalks and the ground
/// itself go up and down, and every building, prop, NPC, waypoint and spawn point moves with them.
///
/// How: one smooth height field (big slow swells plus smaller bumps) is added to everything.
///  - Each building gets a level pad (the ground under it is flattened to the height at its centre,
///    fading back to the hills over a few metres), so floors, doors and interiors stay level and
///    nothing floats or sinks.
///  - Flat slabs (roads, parking lots, road lines) are rebuilt as fine grids that bend with the
///    ground; their colliders become those bent meshes, so cars drive over the hills.
///  - Small flat pieces (sidewalk tiles, mud patches) tilt to the slope; everything else just moves up
///    or down by the ground height under it.
///  - The Terrain gets the same heights added; the low-poly background hills bend too.
///  - Sidewalks and fences are un-merged first and merged again after (MergeCityProps).
///
/// Run it once on the flat city (it refuses to run twice). To undo, revert MainScene.unity and
/// "New Terrain 1.asset" in git, and delete Assets/Generated/RollingCity.
/// </summary>
public static class RollingCity
{
    // ------------------------------------------------------------------ The shape (metres)
    private const float SwellHeight = 12f;       // the big slow hills (peak to trough about this much)
    private const float SwellSize = 280f;       // their width
    private const float BumpHeight = 4f;      // smaller bumps on top
    private const float BumpSize = 105f;
    private const float PadMargin = 1.5f;       // level ground kept around a building
    private const float PadFade = 12f;          // distance over which the pad blends back into the hills
    private const float GridStep = 2f;          // spacing of the bent road / parking grids
    private const float TerrainDrop = 15f;      // the terrain is lowered by this, so heights can go below the old floor

    private const string MeshAssetPath = "Assets/Generated/RollingCity/RollingCityMeshes.asset";
    private const string MarkerName = "RollingCity (applied)";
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

    public static void ApplyBatch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        if (Apply(false))
        {
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        }
    }

    [MenuItem("Tools/Clocked In/Elevation/Make the City Roll")]
    public static void ApplyMenu() => Apply(true);

    private static bool Apply(bool tell)
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (GameObject.Find(MarkerName) != null)
        {
            Say(tell, "The city already rolls. Revert MainScene in git first to run it again.");
            return false;
        }
        report.Clear();
        moved = tilted = draped = bent = meshCount = 0;
        pads.Clear();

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
        Debug.Log("[RollingCity]\n" + report);
        Say(tell, "The city rolls now. Bake the NavMesh next (select OldCity/Ground1 > Bake), then save the scene.\n\n" + report);
        return true;
    }

    // ------------------------------------------------------------------ Height field

    private static float Hills(float x, float z)
    {
        float swell = Mathf.PerlinNoise(311.7f + x / SwellSize, 127.3f + z / SwellSize) - 0.5f;
        float bump = Mathf.PerlinNoise(53.1f + x / BumpSize, 911.9f + z / BumpSize) - 0.5f;
        return swell * 2f * SwellHeight + bump * 2f * BumpHeight;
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
        Undo.RecordObject(t, "Rolling city");
        t.position += Vector3.up * dy;
        moved++;
    }

    private static void Tilt(Transform t, Vector3 centre)
    {
        Undo.RecordObject(t, "Rolling city");
        Vector3 n = Normal(centre.x, centre.z);
        Quaternion q = Quaternion.FromToRotation(Vector3.up, n);
        q.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 0.01f && axis.sqrMagnitude > 0.5f)
            t.RotateAround(centre, axis, angle);
        t.position += Vector3.up * Height(centre.x, centre.z);
        tilted++;
    }

    // ------------------------------------------------------------------ Bent meshes

    private static void PrepareMeshAsset()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Generated"))
            AssetDatabase.CreateFolder("Assets", "Generated");
        if (!AssetDatabase.IsValidFolder("Assets/Generated/RollingCity"))
            AssetDatabase.CreateFolder("Assets/Generated", "RollingCity");
        AssetDatabase.DeleteAsset(MeshAssetPath);
        meshContainer = new Mesh { name = "RollingCity" };
        AssetDatabase.CreateAsset(meshContainer, MeshAssetPath);
    }

    private static Mesh SaveMesh(Mesh m, string name)
    {
        m.name = name + " (rolling)";
        m.RecalculateBounds();
        AssetDatabase.AddObjectToAsset(m, meshContainer);
        meshCount++;
        return m;
    }

    private static Vector3 Displace(Matrix4x4 l2w, Matrix4x4 w2l, Vector3 local)
    {
        Vector3 w = l2w.MultiplyPoint3x4(local);
        w.y += Height(w.x, w.z);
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
            if (mc != null) { Undo.RecordObject(mc, "Rolling city"); mc.enabled = false; }
            return;
        }
        if (t.name == "Ground1" && t.parent != null && t.parent.name == "OldCity")
        {
            // renderer is off and the terrain lies on it: drop its collider instead of bending 900 m of plane
            if (mc != null) { Undo.RecordObject(mc, "Rolling city"); mc.enabled = false; }
            return;
        }
        if (t.name == "Ground1")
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
        if (mf != null) { Undo.RecordObject(mf, "Rolling city"); mf.sharedMesh = m; }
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
        if (mc != null) { Undo.RecordObject(mc, "Rolling city"); mc.sharedMesh = m; }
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
            Undo.RegisterCompleteObjectUndo(td, "Rolling city");
            Undo.RecordObject(terrain.transform, "Rolling city");
            int res = td.heightmapResolution;
            float[,] h = td.GetHeights(0, 0, res, res);
            Vector3 origin = terrain.transform.position, size = td.size;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float wx = origin.x + x * size.x / (res - 1), wz = origin.z + z * size.z / (res - 1);
                    h[z, x] = Mathf.Clamp01(h[z, x] + (TerrainDrop + Height(wx, wz)) / size.y);
                }
            td.SetHeights(0, 0, h);
            terrain.transform.position = origin + Vector3.down * TerrainDrop;
            EditorUtility.SetDirty(td);
            report.AppendLine($"Terrain {terrain.name}: lowered {TerrainDrop} m and raised by the city heights");
        }
    }

    private static void Say(bool tell, string message)
    {
        if (tell) EditorUtility.DisplayDialog("Rolling City", message, "OK");
        else Debug.Log("[RollingCity] " + message);
    }
}
