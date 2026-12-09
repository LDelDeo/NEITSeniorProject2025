using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tints each district on the map (big map and minimap only, on the MapMarker layer): greyed out
/// while it's not on your beat, red/orange/green by Heat once it is.
/// </summary>
public class DistrictMapTint : MonoBehaviour
{
    private const float Height = 30f;   // under the crime icons
    private const float OpenAlpha = 0.16f, LockedAlpha = 0.45f;

    private readonly SpriteRenderer[] tints = new SpriteRenderer[Districts.Count];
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
        Texture2D tex = Texture2D.whiteTexture;
        Sprite square = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
        for (int d = 0; d < Districts.Count; d++)
        {
            Bounds b = Districts.BoundsOf(d);
            if (b.size == Vector3.zero)
                continue;
            var go = new GameObject("Tint " + Districts.Names[d]);
            if (layer >= 0) go.layer = layer;
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(b.center.x, Height, b.center.z);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(b.size.x, b.size.z, 1f);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = square;
            sr.sortingOrder = -50;
            tints[d] = sr;
        }
        Refresh();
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
            if (tints[d] == null) continue;
            Color c;
            if (!Districts.IsUnlocked(d))
                c = new Color(0.08f, 0.08f, 0.1f, LockedAlpha);
            else
            {
                c = StationScreen.HeatColor(Districts.Heat(d));
                c.a = OpenAlpha;
            }
            tints[d].color = c;
        }
    }
}
