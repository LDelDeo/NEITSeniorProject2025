using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shows each district on the map (big map and minimap only, on the MapMarker layer): greyed out
/// while it's not on your beat; once it is, a clean rounded outline in its Heat colour
/// (red/orange/green) over a very light wash, instead of a solid box.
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
        Sprite fill = RoundedSprite(false);
        Sprite edge = RoundedSprite(true);
        for (int d = 0; d < Districts.Count; d++)
        {
            Bounds b = Districts.BoundsOf(d);
            if (b.size == Vector3.zero)
                continue;
            Vector2 size = new Vector2(Mathf.Max(10f, b.size.x - Inset * 2f), Mathf.Max(10f, b.size.z - Inset * 2f));
            fills[d] = Make("Tint " + Districts.Names[d], fill, b, size, layer, -51);
            edges[d] = Make("Edge " + Districts.Names[d], edge, b, size, layer, -50);
        }
        Refresh();
    }

    private SpriteRenderer Make(string name, Sprite sprite, Bounds b, Vector2 size, int layer, int order)
    {
        var go = new GameObject(name);
        if (layer >= 0) go.layer = layer;
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(b.center.x, Height, b.center.z);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.drawMode = SpriteDrawMode.Sliced; // corners and line keep their size whatever the district's size
        sr.size = size;
        sr.sortingOrder = order;
        return sr;
    }

    // A 64px rounded square, 1 world unit per pixel when sliced: either solid, or just a soft-edged
    // 6 m outline (the middle is see-through)
    private static Sprite RoundedSprite(bool outline)
    {
        const int N = 64, Border = 24;
        const float Radius = 18f, Line = 6f;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                // Signed distance to the rounded square's edge (negative inside)
                float qx = Mathf.Abs(x + 0.5f - N / 2f) - (N / 2f - Radius);
                float qy = Mathf.Abs(y + 0.5f - N / 2f) - (N / 2f - Radius);
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - Radius;
                float a = Mathf.Clamp01(0.5f - outside);                       // anti-aliased outer edge
                if (outline) a *= Mathf.Clamp01(Line + 0.5f + outside);          // only the band along the edge
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect,
            new Vector4(Border, Border, Border, Border));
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
