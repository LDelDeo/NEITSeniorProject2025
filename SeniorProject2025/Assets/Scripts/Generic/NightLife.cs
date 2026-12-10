using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes the city come alive after dark, with no scene or model edits. Made in code when MainScene loads.
///   - The towers' glass lights up at night: most warm, some cool office white, some left dark
///   - Lamp and sign materials glow harder at night so they catch the bloom, and dim by day
///   - The player's car gets two headlights at night (shadowless spot lights, so they're cheap)
///   - Traffic gets small glowing head and tail lights at night (no real lights, just bright blobs)
///   - The police light bar throws red and blue onto the walls around it while it's on
/// Night comes from <see cref="LightingManager.NightAmount"/>. Everything updates a few times a second,
/// not every frame. Materials are swapped for runtime copies, so the project's assets never change.
/// The houses' windows are painted into a shared texture atlas, so they can't light up one by one.
/// </summary>
public class NightLife : MonoBehaviour
{
    public static bool Enabled = true;

    private static readonly Color GlassGlow = new Color(1f, 0.82f, 0.52f);
    private static readonly Color HeadGlow = new Color(3.2f, 3.0f, 2.4f);
    private static readonly Color TailGlow = new Color(3.5f, 0.15f, 0.1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!Enabled || mode == LoadSceneMode.Additive || scene.name != CityPerformance.CityScene)
            return;
        new GameObject("Night Life").AddComponent<NightLife>(); // lives in the city scene, goes with it
    }

    // ---------------------------------------------------------------- Materials

    private Material glass;                                            // one shared glowing copy
    private Material windowSource;                                     // opaque Lit with emission, base for tower glass
    private readonly List<(Material copy, Color glow)> windows = new List<(Material, Color)>();
    private readonly List<(Material copy, Color baseGlow)> lamps = new List<(Material, Color)>();
    private Material headMat, tailMat;

    private float nextTick;
    private float lastNight = -1f;

    private void Start()
    {
        Material glassSource = Resources.Load<Material>("NightFX/NightGlass");
        Material glowSource = Resources.Load<Material>("NightFX/CarGlow");
        if (glassSource != null)
            glass = new Material(glassSource);
        windowSource = Resources.Load<Material>("NightFX/NightWindow");
        if (glowSource != null)
        {
            headMat = new Material(glowSource) { name = "NightHeadlight" };
            headMat.SetColor("_EmissionColor", HeadGlow);
            headMat.SetColor("_BaseColor", new Color(1f, 0.97f, 0.85f));
            tailMat = new Material(glowSource) { name = "NightTaillight" };
            tailMat.SetColor("_EmissionColor", TailGlow);
            tailMat.SetColor("_BaseColor", new Color(0.6f, 0.05f, 0.05f));
        }
        SwapMaterials();
    }

    private int glassCount, towerCount;

    /// <summary>What the auto-test notes: how much got swapped and how dark it is.</summary>
    public static string Summary =>
        current == null ? "night life off" :
        $"night {LightingManager.NightAmount:0.00}, glass {current.glassCount}, tower glass parts {current.towerCount}, window looks {current.windows.Count}, lamp mats {current.lamps.Count}, headlights {current.headlights.Count}, traffic glow {current.trafficGlow.Count}, siren glows {current.sirens.Count}";

    private static NightLife current;
    private void Awake() => current = this;

    private void SwapMaterials()
    {
        var lampCopies = new Dictionary<Material, Material>();
        var windowCopies = new Dictionary<(Material, int), Material>();
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))
                continue;
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null)
                    continue;
                if (glass != null && m.name.StartsWith("LowPolyMegapolis_Glass"))
                {
                    mats[i] = glass;
                    changed = true;
                    glassCount++;
                }
                else if (windowSource != null && IsTowerGlass(m, r))
                {
                    mats[i] = WindowCopy(m, r, windowCopies);
                    changed = true;
                    towerCount++;
                }
                else if (m.name == "LowPolyMegapolis_Light" || m.name == "LowPolyCity_Light")
                {
                    if (!lampCopies.TryGetValue(m, out Material copy))
                    {
                        copy = new Material(m);
                        lampCopies[m] = copy;
                        lamps.Add((copy, m.GetColor("_EmissionColor")));
                    }
                    mats[i] = copy;
                    changed = true;
                }
            }
            if (changed)
                r.sharedMaterials = mats;
        }
    }

    // The towers' glass is a plain light-blue colour with no texture (the BetaBuildings models)
    private static bool IsTowerGlass(Material m, Renderer r)
    {
        if (m.shader == null || m.shader.name != "Universal Render Pipeline/Lit" || m.GetTexture("_BaseMap") != null || r.bounds.size.y < 6f)
            return false;
        Color c = m.GetColor("_BaseColor");
        return c.a > 0.99f && c.b > 0.8f && c.g > 0.65f && c.r < 0.55f; // the towers' sky-blue glass, not blue-painted houses
    }

    // Three looks per glass colour, picked by where the building part stands: warm lights on,
    // cool office lights, or dark (off). So a skyline isn't one flat sheet of light.
    private static readonly Color[] WindowGlow = { new Color(1f, 0.78f, 0.45f) * 0.7f, new Color(0.75f, 0.85f, 1f) * 0.6f, new Color(0.05f, 0.06f, 0.08f) };

    private Material WindowCopy(Material src, Renderer r, Dictionary<(Material, int), Material> copies)
    {
        Vector3 p = r.bounds.center;
        int hash = (Mathf.RoundToInt(p.x * 0.37f) * 73856093 ^ Mathf.RoundToInt(p.y * 0.5f) * 19349663 ^ Mathf.RoundToInt(p.z * 0.37f) * 83492791) & 0x7fffffff;
        int look = hash % 10 < 5 ? 0 : hash % 10 < 8 ? 1 : 2;
        if (copies.TryGetValue((src, look), out Material copy))
            return copy;
        copy = new Material(windowSource) { name = src.name + " (night " + look + ")" };
        copy.SetColor("_BaseColor", src.GetColor("_BaseColor"));
        if (src.HasProperty("_Smoothness"))
            copy.SetFloat("_Smoothness", src.GetFloat("_Smoothness"));
        if (src.HasProperty("_Metallic"))
            copy.SetFloat("_Metallic", src.GetFloat("_Metallic"));
        copy.SetColor("_EmissionColor", Color.black);
        copies[(src, look)] = copy;
        windows.Add((copy, WindowGlow[look]));
        return copy;
    }

    // ---------------------------------------------------------------- Each tick

    private void Update()
    {
        if (Time.unscaledTime < nextTick)
            return;
        nextTick = Time.unscaledTime + 0.25f;

        float night = Mathf.Clamp01(LightingManager.NightAmount);
        if (Mathf.Abs(night - lastNight) > 0.01f)
        {
            lastNight = night;
            if (glass != null)
                glass.SetColor("_EmissionColor", GlassGlow * (night * 0.9f));
            foreach (var (copy, glow) in windows)
                copy.SetColor("_EmissionColor", glow * night);
            float lampScale = Mathf.Lerp(0.35f, 1.6f, night);
            foreach (var (copy, baseGlow) in lamps)
                copy.SetColor("_EmissionColor", baseGlow * lampScale);
        }

        bool dark = night > 0.45f;
        UpdatePlayerCars(dark);
        UpdateTraffic(dark);
        UpdateSirens();
    }

    // ---------------------------------------------------------------- Player car headlights

    private readonly Dictionary<EnterCarScript, GameObject> headlights = new Dictionary<EnterCarScript, GameObject>();
    private EnterCarScript[] carScripts;
    private float nextCarScan;

    private void UpdatePlayerCars(bool dark)
    {
        if (carScripts == null || Time.unscaledTime > nextCarScan)
        {
            carScripts = FindObjectsByType<EnterCarScript>(FindObjectsSortMode.None);
            nextCarScan = Time.unscaledTime + 5f;
        }
        foreach (EnterCarScript enter in carScripts)
        {
            if (enter == null || enter.car == null)
                continue;
            bool want = dark && enter.car.activeInHierarchy;
            if (!headlights.TryGetValue(enter, out GameObject rig) || rig == null)
            {
                if (!want)
                    continue;
                rig = BuildHeadlights(enter.car);
                headlights[enter] = rig;
            }
            if (rig.activeSelf != want)
                rig.SetActive(want);
        }
    }

    private static GameObject BuildHeadlights(GameObject car)
    {
        // The player car models face backwards (see CarController): their front is -forward
        Transform root = car.GetComponentInChildren<CarController>(true) is CarController cc ? cc.transform : car.transform;
        bool backwards = root.GetComponent<CarController>() != null;
        Bounds b = LocalBounds(root);
        float front = backwards ? b.min.z : b.max.z;
        float dir = backwards ? -1f : 1f;

        var rig = new GameObject("Night Headlights");
        rig.transform.SetParent(root, false);
        for (int side = -1; side <= 1; side += 2)
        {
            var go = new GameObject(side < 0 ? "Left" : "Right");
            go.transform.SetParent(rig.transform, false);
            go.transform.localPosition = new Vector3(b.center.x + side * b.extents.x * 0.6f, b.min.y + b.size.y * 0.4f, front);
            go.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, -0.12f, dir));
            Light l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = new Color(1f, 0.94f, 0.82f);
            l.intensity = 18f;
            l.range = 32f;
            l.spotAngle = 62f;
            l.innerSpotAngle = 30f;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
        }
        return rig;
    }

    // ---------------------------------------------------------------- Traffic glow

    private readonly Dictionary<NPCCarRoute, GameObject> trafficGlow = new Dictionary<NPCCarRoute, GameObject>();
    private bool trafficLit;

    private void UpdateTraffic(bool dark)
    {
        if (headMat == null)
            return;
        if (!dark && !trafficLit)
            return; // daytime: nothing to do
        trafficLit = dark;
        foreach (NPCCarRoute car in NPCCarRoute.All)
        {
            if (car == null)
                continue;
            if (!trafficGlow.TryGetValue(car, out GameObject glow) || glow == null)
            {
                if (!dark)
                    continue;
                glow = BuildTrafficGlow(car.transform);
                trafficGlow[car] = glow;
            }
            if (glow.activeSelf != dark)
                glow.SetActive(dark);
        }
    }

    private GameObject BuildTrafficGlow(Transform car)
    {
        Bounds b = LocalBounds(car);
        var rig = new GameObject("Night Glow");
        rig.transform.SetParent(car, false);
        float y = b.min.y + b.size.y * 0.38f;
        Vector3 size = new Vector3(Mathf.Max(0.12f, b.size.x * 0.16f), Mathf.Max(0.07f, b.size.y * 0.08f), 0.06f);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = b.center.x + side * b.extents.x * 0.68f;
            Blob(rig.transform, headMat, new Vector3(x, y, b.max.z + 0.01f), size);
            Blob(rig.transform, tailMat, new Vector3(x, y, b.min.z - 0.01f), size);
        }
        return rig;
    }

    private static void Blob(Transform parent, Material mat, Vector3 pos, Vector3 size)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        // undo the car's own scale so the blob keeps its size
        Vector3 s = parent.lossyScale;
        go.transform.localScale = new Vector3(size.x / Mathf.Max(0.001f, s.x), size.y / Mathf.Max(0.001f, s.y), size.z / Mathf.Max(0.001f, s.z));
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // ---------------------------------------------------------------- Siren glow

    private readonly Dictionary<GameObject, Light> sirens = new Dictionary<GameObject, Light>();

    private void UpdateSirens()
    {
        if (carScripts == null)
            return;
        foreach (EnterCarScript enter in carScripts)
        {
            if (enter == null || enter.carLights == null)
                continue;
            GameObject bar = enter.carLights;
            if (!sirens.TryGetValue(bar, out Light light))
            {
                light = null;
                if (bar.GetComponentInChildren<Light>(true) == null) // the bar has no real light of its own
                {
                    var go = new GameObject("Siren Glow");
                    go.transform.SetParent(bar.transform, false);
                    go.transform.localPosition = Vector3.up * 0.3f;
                    light = go.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.range = 12f;
                    light.shadows = LightShadows.None;
                    go.AddComponent<SirenFlash>();
                }
                sirens[bar] = light;
            }
        }
    }

    /// <summary>Alternates red and blue, brighter at night.</summary>
    private class SirenFlash : MonoBehaviour
    {
        private Light l;
        private void Awake() => l = GetComponent<Light>();
        private void Update()
        {
            bool red = Mathf.Repeat(Time.time * 2.6f, 1f) < 0.5f;
            l.color = red ? new Color(1f, 0.12f, 0.1f) : new Color(0.15f, 0.35f, 1f);
            l.intensity = Mathf.Lerp(1.5f, 5f, LightingManager.NightAmount);
        }
    }

    // ---------------------------------------------------------------- Helpers

    /// <summary>Bounds of every mesh under <paramref name="root"/>, in root's local space.</summary>
    private static Bounds LocalBounds(Transform root)
    {
        bool any = false;
        Bounds result = new Bounds();
        Matrix4x4 toRoot = root.worldToLocalMatrix;
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null)
                continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                else result.Encapsulate(p);
            }
        }
        if (!any)
            result = new Bounds(Vector3.up * 0.7f, new Vector3(1.8f, 1.4f, 4.2f));
        return result;
    }
}
