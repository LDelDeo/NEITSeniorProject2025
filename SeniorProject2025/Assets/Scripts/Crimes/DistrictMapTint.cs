using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shows each district on the map (big map and minimap only, on the MapMarker layer): greyed out
/// while it's not on your beat; once it is, a clean rounded outline in its Heat colour
/// (red/orange/green) over a very light wash, instead of a solid box. A district made of two boxes
/// (an L) is drawn as one shape.
/// </summary>
public class DistrictMapTint : MonoBehaviour
{
    private const float Height = 30f;      // under the crime icons
    private const float Inset = 5f;        // metres in from the district's edge, so neighbours don't touch
    private const float FillAlpha = 0.07f, EdgeAlpha = 0.85f;
    private const float LockedAlpha = 0.45f, LockedEdgeAlpha = 0.25f;

    private readonly SpriteRenderer[] fills = new SpriteRenderer[Districts.Count];
    private readonly SpriteRenderer[] edges = new SpriteRenderer[Districts.Count];
    private float timer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name == MultiplayerSession.GameScene && FindFirstObjectByType<DistrictMapTint>() == null)
            new GameObject("DistrictMapTint").AddComponent<DistrictMapTint>();
    }

    private void Start()
    {
        int layer = LayerMask.NameToLayer("MapMarker");
        for (int d = 0; d < Districts.Count; d++)
        {
            var parts = Districts.PartsOf(d);
            if (parts.Count == 0)
                continue;
            BuildShape(parts, out Sprite fill, out Sprite edge, out Vector3 centre);
            fills[d] = Make("Tint " + Districts.Names[d], fill, centre, layer, -51);
            edges[d] = Make("Edge " + Districts.Names[d], edge, centre, layer, -50);
        }
        Refresh();
    }

    private SpriteRenderer Make(string name, Sprite sprite, Vector3 centre, int layer, int order)
    {
        var go = new GameObject(name);
        if (layer >= 0) go.layer = layer;
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(centre.x, Height, centre.z);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = order;
        return sr;
    }

    private const float Cell = 1f;        // metres per texture pixel
    private const float Radius = 18f, Line = 6f;

    // The district's shape (its boxes together, pulled in from the edge) with rounded corners, drawn
    // into two textures: a solid wash and a soft-edged outline band. A district made of two boxes (an
    // L) gets one outline around the whole thing, not a line between the boxes.
    private static void BuildShape(System.Collections.Generic.IReadOnlyList<Bounds> parts, out Sprite fill, out Sprite edge, out Vector3 centre)
    {
        Bounds all = parts[0];
        foreach (Bounds b in parts) all.Encapsulate(b);
        float pad = 4f;
        float x0 = all.min.x - pad, z0 = all.min.z - pad;
        int w = Mathf.CeilToInt((all.size.x + 2f * pad) / Cell), h = Mathf.CeilToInt((all.size.z + 2f * pad) / Cell);
        centre = new Vector3(x0 + w * Cell * 0.5f, 0f, z0 + h * Cell * 0.5f);

        // inside the union of the boxes
        var inside = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x0 + (x + 0.5f) * Cell, pz = z0 + (y + 0.5f) * Cell;
                foreach (Bounds b in parts)
                    if (px >= b.min.x && px <= b.max.x && pz >= b.min.z && pz <= b.max.z) { inside[y * w + x] = true; break; }
            }
        // pull in from the outer edge (Inset), then round the corners: shrink by the radius and grow back
        float[] toOut = Distance(inside, w, h, true);
        var core = new bool[w * h];
        for (int i = 0; i < core.Length; i++) core[i] = inside[i] && toOut[i] * Cell > Inset + Radius;
        float[] toCore = Distance(core, w, h, false);

        var fillPx = new Color32[w * h];
        var edgePx = new Color32[w * h];
        for (int i = 0; i < fillPx.Length; i++)
        {
            // signed distance to the rounded shape's edge, in metres (negative inside)
            float sd = toCore[i] * Cell - Radius;
            float a = Mathf.Clamp01(0.5f - sd);
            float band = a * Mathf.Clamp01(Line + 0.5f + sd);
            fillPx[i] = new Color32(255, 255, 255, (byte)(a * 255f));
            edgePx[i] = new Color32(255, 255, 255, (byte)(band * 255f));
        }
        fill = MakeSprite(fillPx, w, h);
        edge = MakeSprite(edgePx, w, h);
    }

    private static Sprite MakeSprite(Color32[] px, int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 1f / Cell, 0, SpriteMeshType.FullRect);
    }

    // Distance (in pixels) from each pixel to the nearest pixel of the set (or, with toOutside, from
    // each pixel of the set to the nearest pixel outside it): two-pass 3-4 chamfer, close to Euclidean
    private static float[] Distance(bool[] set, int w, int h, bool toOutside)
    {
        const float Big = 1e6f, A = 1f, B = 1.41421f;
        var d = new float[w * h];
        for (int i = 0; i < d.Length; i++)
            d[i] = toOutside ? (set[i] ? Big : 0f) : (set[i] ? 0f : Big);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float v = d[i];
                if (x > 0) v = Mathf.Min(v, d[i - 1] + A);
                if (y > 0) v = Mathf.Min(v, d[i - w] + A);
                if (x > 0 && y > 0) v = Mathf.Min(v, d[i - w - 1] + B);
                if (x < w - 1 && y > 0) v = Mathf.Min(v, d[i - w + 1] + B);
                d[i] = v;
            }
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x;
                float v = d[i];
                if (x < w - 1) v = Mathf.Min(v, d[i + 1] + A);
                if (y < h - 1) v = Mathf.Min(v, d[i + w] + A);
                if (x < w - 1 && y < h - 1) v = Mathf.Min(v, d[i + w + 1] + B);
                if (x > 0 && y < h - 1) v = Mathf.Min(v, d[i + w - 1] + B);
                d[i] = v;
            }
        return d;
    }

    private void Update()
    {
        if ((timer -= Time.deltaTime) > 0f)
            return;
        timer = 1f;
        Refresh();
    }

    private void Refresh()
    {
        for (int d = 0; d < Districts.Count; d++)
        {
            if (fills[d] == null) continue;
            Color fill, edge;
            if (!Districts.IsUnlocked(d))
            {
                fill = new Color(0.08f, 0.08f, 0.1f, LockedAlpha);
                edge = new Color(0.6f, 0.62f, 0.68f, LockedEdgeAlpha);
            }
            else
            {
                Color heat = StationScreen.HeatColor(Districts.Heat(d));
                fill = new Color(heat.r, heat.g, heat.b, FillAlpha);
                edge = new Color(heat.r, heat.g, heat.b, EdgeAlpha);
            }
            fills[d].color = fill;
            edges[d].color = edge;
        }
    }
}
