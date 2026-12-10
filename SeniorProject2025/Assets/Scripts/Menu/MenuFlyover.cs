using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Main menu backdrop: instead of a still shot from behind the police car, the camera slowly glides
/// in a big loop over the city, a little above the rooftops, looking ahead and down at the streets.
/// It starts from the old shot and eases into the loop. MenuFlyover.Enabled = false keeps the old
/// still shot.
/// </summary>
public class MenuFlyover : MonoBehaviour
{
    public static bool Enabled = true;

    private const float LapSeconds = 150f;     // one full loop
    private const float HeightAboveCity = 55f;
    private const float BlendSeconds = 5f;     // from the old still shot into the loop
    private const float LookAhead = 0.35f;     // radians along the loop to look towards

    private Camera cam;
    private Vector3 centre;
    private float radius, ground;
    private Vector3 startPos;
    private Quaternion startRot;
    private float age, angle0;
    private readonly System.Collections.Generic.List<Bounds> towers = new System.Collections.Generic.List<Bounds>();
    private float lift;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // (entering play mode in the editor reports its own load mode, so only additive loads are skipped)
        if (!Enabled || scene.name != MultiplayerSession.MenuScene || mode == LoadSceneMode.Additive)
            return;
        new GameObject("MenuFlyover").AddComponent<MenuFlyover>();
    }

    private void Start()
    {
        cam = Camera.main;
        if (cam == null)
            foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c.isActiveAndEnabled && c.targetTexture == null && (cam == null || c.depth > cam.depth))
                    cam = c;
        Debug.Log("[MenuFlyover] camera " + (cam != null ? cam.name : "none"));
        if (cam == null || !MeasureCity())
        {
            Debug.Log("[MenuFlyover] off: no camera or city");
            Destroy(gameObject);
            return;
        }
        cam.transform.SetParent(null, true);
        startPos = cam.transform.position;
        startRot = cam.transform.rotation;
        // Start the loop at the point nearest the old shot, so the move out is short
        Vector3 d = startPos - centre;
        angle0 = Mathf.Atan2(d.z, d.x);
        Debug.Log($"[MenuFlyover] loop around {centre}, radius {radius:0}");
        // The menu scene's occlusion data was baked for the old street-level shot: from up high it
        // hid most of the city
        cam.useOcclusionCulling = false;
        if (cam.farClipPlane < 1500f)
            cam.farClipPlane = 1500f;
    }

    // The middle and size of the city from its buildings and roads (skipping the terrain and the
    // giant background planes)
    private bool MeasureCity()
    {
        bool any = false;
        Bounds b = default;
        var heights = new System.Collections.Generic.List<float>();
        var all = new System.Collections.Generic.List<Bounds>();
        foreach (MeshRenderer r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || r.gameObject.scene != gameObject.scene) continue;
            Vector3 s = r.bounds.size;
            if (s.x > 150f || s.z > 150f || s.y > 120f) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            heights.Add(r.bounds.min.y);
            all.Add(r.bounds);
        }
        if (!any)
            return false;
        heights.Sort();
        ground = heights[heights.Count / 2];
        // Towers are stacks of small pieces, so go by how high a piece reaches, not how tall it is
        foreach (Bounds piece in all)
            if (piece.max.y > ground + HeightAboveCity - 22f)
                towers.Add(piece);
        Debug.Log("[MenuFlyover] " + towers.Count + " tall pieces to fly over");
        centre = new Vector3(b.center.x, ground, b.center.z);
        radius = Mathf.Clamp(0.35f * Mathf.Max(b.size.x, b.size.z), 60f, 400f);
        return true;
    }

    private Vector3 OnLoop(float a) =>
        centre + new Vector3(Mathf.Cos(a) * radius, HeightAboveCity + 6f * Mathf.Sin(a * 3f), Mathf.Sin(a) * radius);

    // How far to rise to clear the tall buildings near this point of the path (and a bit ahead of it)
    private float ClearanceAt(Vector3 ahead, Vector3 here)
    {
        float need = 0f;
        foreach (Bounds t in towers)
        {
            Vector3 c = t.ClosestPoint(new Vector3(here.x, t.center.y, here.z));
            Vector3 c2 = t.ClosestPoint(new Vector3(ahead.x, t.center.y, ahead.z));
            float dist = Mathf.Min(Vector2.Distance(new Vector2(c.x, c.z), new Vector2(here.x, here.z)),
                                   Vector2.Distance(new Vector2(c2.x, c2.z), new Vector2(ahead.x, ahead.z)));
            float near = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, 70f, dist));
            need = Mathf.Max(need, (t.max.y + 20f - here.y) * near);
        }
        return need;
    }

    private void LateUpdate()
    {
        if (cam == null)
            return;
        age += Time.unscaledDeltaTime;
        float a = angle0 + age / LapSeconds * Mathf.PI * 2f;
        Vector3 pos = OnLoop(a);
        // The loop ran straight into the tall Morgatelis towers and filled the screen with blue wall:
        // climb over anything tall near the path, easing up and down
        lift = Mathf.MoveTowards(lift, ClearanceAt(OnLoop(a + 0.08f), pos), Time.unscaledDeltaTime * 12f);
        pos.y += lift;
        // Look ahead along the loop, down towards the streets inside it
        Vector3 ahead = Vector3.Lerp(OnLoop(a + LookAhead), centre, 0.35f);
        ahead.y = ground + 4f;
        Quaternion rot = Quaternion.LookRotation(ahead - pos, Vector3.up);

        float k = Mathf.SmoothStep(0f, 1f, age / BlendSeconds);
        cam.transform.SetPositionAndRotation(Vector3.Lerp(startPos, pos, k), Quaternion.Slerp(startRot, rot, k));
    }
}
