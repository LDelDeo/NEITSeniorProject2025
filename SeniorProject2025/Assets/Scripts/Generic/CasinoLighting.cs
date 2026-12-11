using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The casino floor in the city was lit by three plain white bulbs, so it looked flat and grey.
/// When the city loads it gets a warmer casino look instead: the ceiling lights turn a soft
/// golden white, each game table and slot bank gets a warm pool of light over it, and a low
/// magenta and teal glow sits on the walls.
/// </summary>
public static class CasinoLighting
{
    private static readonly Color Ceiling = new Color(1f, 0.86f, 0.66f);
    private static readonly Color TableGlow = new Color(1f, 0.78f, 0.45f);
    private static readonly Color Magenta = new Color(0.95f, 0.25f, 0.75f);
    private static readonly Color Teal = new Color(0.2f, 0.85f, 0.9f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => Apply(scene);
        Apply(SceneManager.GetActiveScene());
    }

    public static void Apply(Scene scene)
    {
        if (scene.name != MultiplayerSession.GameScene)
            return;
        Transform casino = null;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == "NewCity")
                casino = root.transform.Find("Interactables/Casino");
        if (casino == null || casino.Find("CasinoMood") != null)
            return;

        // Ceiling bulbs: warm, a little softer and shorter reaching (they lit the street outside too)
        foreach (Light l in casino.GetComponentsInChildren<Light>(true))
        {
            l.color = Ceiling;
            l.intensity = 14f;
            l.range = 16f;
            l.shadows = LightShadows.None;
        }

        var mood = new GameObject("CasinoMood").transform;
        mood.SetParent(casino, false);

        // A warm pool over each table, and one over each bank of slot machines
        Bounds slots = default;
        bool anySlots = false;
        foreach (EnterCasinoGame g in casino.GetComponentsInChildren<EnterCasinoGame>(true))
        {
            if (g.name.StartsWith("SlotMachine"))
            {
                if (!anySlots) { slots = new Bounds(g.transform.position, Vector3.zero); anySlots = true; }
                else slots.Encapsulate(g.transform.position);
                continue;
            }
            Add(mood, "TableLight", g.transform.position + Vector3.up * 3.2f, TableGlow, 16f, 9f);
        }
        if (anySlots)
            Add(mood, "SlotsLight", slots.center + Vector3.up * 3.4f, TableGlow, 18f, Mathf.Max(10f, slots.extents.magnitude + 5f));

        // Low coloured glow on the walls at the two ends of the floor
        Bounds room = Bounds(casino);
        Vector3 floor = new Vector3(room.center.x, room.min.y + 1.2f, room.center.z);
        Add(mood, "GlowMagenta", floor + new Vector3(-room.extents.x * 0.6f, 0f, room.extents.z * 0.35f), Magenta, 10f, 12f);
        Add(mood, "GlowTeal", floor + new Vector3(room.extents.x * 0.35f, 0f, -room.extents.z * 0.6f), Teal, 8f, 12f);
    }

    private static void Add(Transform parent, string name, Vector3 at, Color color, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = at;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        l.renderMode = LightRenderMode.ForcePixel;
    }

    private static Bounds Bounds(Transform t)
    {
        Bounds b = new Bounds(t.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }
}
