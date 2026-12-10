using UnityEngine;
using System.Collections.Generic;

[ExecuteAlways]
public class LightingManager : MonoBehaviour
{
    /// <summary>0 in full daylight, 1 at night (eases through dusk and dawn).</summary>
    public static float NightAmount;
    [Header("Lighting Settings")]
    [SerializeField] private Light DirectionalLight;
    [SerializeField] private LightingPreset Preset;
    [SerializeField, Range(0f, 1f)] public float TimeOfDay;
    [SerializeField] private float DayDuration = 300f; // 5 minutes for full day cycle

    private List<Light> streetLights = new List<Light>();

    // Street lights are re-scanned now and then (some get turned on/off by other systems),
    // instead of every single frame at night like before
    private const float StreetLightRescanInterval = 5f;
    private float rescanTimer;
    private bool? lastIsDay;

    [Tooltip("At night, street lights further than this from the camera are switched off (performance)")]
    [SerializeField] private float streetLightCullDistance = 90f;
    private const float StreetLightDistanceCheckInterval = 0.5f;
    private float distanceTimer;

    [Header("Look")]
    [Tooltip("Fog follows the sky colour, warmer sun on a lower arc, softer shadows on cloudy days. Off = the old flat lighting")]
    [SerializeField] private bool skyLook = true;
    [Tooltip("How high the sun gets at noon (90 = straight overhead, which flattens everything)")]
    [SerializeField, Range(30f, 90f)] private float noonSunHeight = 58f;

    private static readonly Color DaySky = new Color(0.66f, 0.78f, 0.90f);
    private static readonly Color DuskSky = new Color(0.94f, 0.66f, 0.50f);
    private static readonly Color NightSky = new Color(0.11f, 0.14f, 0.23f);
    private static readonly Color OvercastSky = new Color(0.60f, 0.63f, 0.66f);
    private static readonly Color HighSun = new Color(1f, 0.94f, 0.82f);
    private static readonly Color LowSun = new Color(1f, 0.68f, 0.44f);
    private const float SunIntensity = 1.9f;
    private static readonly Color MoonLight = new Color(0.62f, 0.72f, 1f);
    private const float MoonIntensity = 0.35f;
    private float overcast;

    private const float PointLightNightIntensity = 2f;
    private const float SpotLightNightIntensity = 100f;

    /* 
        Cycle Times 
        0.00 - Midnight 
        0.25 - 6 AM (Sunrise) 
        0.50 - Noon 
        0.75 - 6 PM (Sunset) 
        1.00 - Midnight (Again/Resets) 
    */

    private void Start()
    {
        TimeOfDay = GameSave.GetFloat("TimeOfDay", 0.3f);

        CacheStreetLights();
    }

#if UNITY_EDITOR
    private void OnEnable()
    {
        if (!Application.isPlaying)
            CacheStreetLights();
    }
#endif
    public float GetCurrentTimeOfDay()
    {
        return TimeOfDay;
    }

    private void CacheStreetLights()
    {
        streetLights.Clear();

        GameObject[] taggedObjects = GameObject.FindGameObjectsWithTag("StreetLight");

        foreach (GameObject obj in taggedObjects)
        {
            Light light = obj.GetComponent<Light>();
            if (light != null && (light.type == LightType.Point || light.type == LightType.Spot))
            {
                streetLights.Add(light);
            }
        }
    }

    private void Update()
    {
        if (Preset == null)
            return;

        if (Application.isPlaying)
        {
            TimeOfDay += Time.deltaTime / DayDuration;
            TimeOfDay %= 1f;
        }

        UpdateLighting(TimeOfDay);
        UpdateStreetLights(TimeOfDay);
    }

    private void UpdateLighting(float timePercent)
    {
        if (!skyLook)
        {
            RenderSettings.ambientLight = Preset.AmbientColor.Evaluate(timePercent);
            if (DirectionalLight != null)
            {
                DirectionalLight.color = Preset.DirectionalColor.Evaluate(timePercent);
                DirectionalLight.transform.localRotation =
                    Quaternion.Euler(new Vector3((timePercent * 360f) - 90f, 170f, 0));
            }
            return;
        }

        // A shop or casino on top of the city has its own sky and light until it closes
        if (Application.isPlaying && OverlaySceneLook.InUse)
            return;

        // Cloudy/rainy weather eases in over a few seconds
        float overcastTarget = Application.isPlaying ? Weather.OvercastTarget : 0f;
        overcast = Application.isPlaying
            ? Mathf.MoveTowards(overcast, overcastTarget, Time.deltaTime / 8f)
            : overcastTarget;

        // Same cycle as before (0.25 sunrise, 0.5 noon, 0.75 sunset), but the sun travels a tilted
        // arc so it never sits straight overhead: longer shadows, more shape on the buildings
        float a = ((timePercent * 360f) - 90f) * Mathf.Deg2Rad;
        float m = noonSunHeight * Mathf.Deg2Rad;
        Vector3 sunPos = new Vector3(Mathf.Sin(a) * Mathf.Cos(m), Mathf.Sin(a) * Mathf.Sin(m), -Mathf.Cos(a));
        sunPos = Quaternion.Euler(0f, 170f, 0f) * sunPos;
        float elevation = sunPos.y; // -1..1

        float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.12f, 0.30f, elevation));
        NightAmount = 1f - day; // read by NightLife (lit glass, lamps, headlights)
        float dusk = Mathf.Clamp01(1f - Mathf.Abs(elevation - 0.04f) / 0.28f);

        // Fog takes the sky's colour so the far edge melts into it instead of a flat grey
        Color sky = Color.Lerp(NightSky, DaySky, day);
        sky = Color.Lerp(sky, DuskSky, dusk * 0.55f);
        sky = Color.Lerp(sky, OvercastSky * Mathf.Lerp(0.3f, 1f, day), overcast * 0.75f);
        RenderSettings.fogColor = sky;

        // The light is split into a strong warm sun and a softer fill (ambient). The old preset had the
        // fill brighter than the sun, so every side of a building came out the same and shadows barely
        // showed: everything looked flat, and night looked like a grey day.
        //
        // Fill: three colours (sky above, plain to the sides, a warm dark below), so overhangs and
        // undersides read. Day is a soft sky blue, dusk goes warm, night is a dark navy.
        Color dayTop = new Color(0.64f, 0.72f, 0.84f), dayMid = new Color(0.60f, 0.61f, 0.64f), dayLow = new Color(0.34f, 0.31f, 0.27f);
        Color duskTop = new Color(0.52f, 0.45f, 0.50f), duskMid = new Color(0.50f, 0.40f, 0.36f), duskLow = new Color(0.24f, 0.19f, 0.16f);
        Color nightTop = new Color(0.13f, 0.17f, 0.30f), nightMid = new Color(0.12f, 0.14f, 0.23f), nightLow = new Color(0.05f, 0.05f, 0.07f);
        Color top = Color.Lerp(Color.Lerp(nightTop, dayTop, day), duskTop, dusk * 0.6f);
        Color mid = Color.Lerp(Color.Lerp(nightMid, dayMid, day), duskMid, dusk * 0.6f);
        Color low = Color.Lerp(Color.Lerp(nightLow, dayLow, day), duskLow, dusk * 0.6f);
        // Clouds: no direct sun, so the fill brightens a little and loses its colour
        float lift = 1f + 0.35f * overcast * day;
        top = Color.Lerp(top, Grey(top), overcast * 0.5f) * lift;
        mid = Color.Lerp(mid, Grey(mid), overcast * 0.5f) * lift;
        low *= lift;
        top.a = mid.a = low.a = 1f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = top;
        RenderSettings.ambientEquatorColor = mid;
        RenderSettings.ambientGroundColor = low;
        RenderSettings.ambientLight = mid;

        TintSky(sky, day, overcast);

        if (DirectionalLight != null)
        {
            if (elevation > -0.05f)
            {
                // Sun: warm white high up, orange near the horizon, fading out as it sets
                Color warm = Color.Lerp(LowSun, HighSun, Mathf.InverseLerp(0.05f, 0.5f, elevation));
                float strength = SunIntensity * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.05f, 0.18f, elevation));
                DirectionalLight.color = warm;
                DirectionalLight.intensity = strength * Mathf.Lerp(1f, 0.4f, overcast);
                DirectionalLight.shadowStrength = Mathf.Lerp(0.9f, 0.4f, overcast);
                DirectionalLight.transform.rotation = Quaternion.LookRotation(-sunPos, Vector3.up);
            }
            else
            {
                // Moon: the same light from the opposite side of the sky, cool and faint, soft shadows
                Vector3 moonPos = -sunPos;
                moonPos.y = Mathf.Max(moonPos.y, 0.35f);
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.05f, -0.2f, elevation));
                DirectionalLight.color = MoonLight;
                DirectionalLight.intensity = MoonIntensity * rise * Mathf.Lerp(1f, 0.5f, overcast);
                DirectionalLight.shadowStrength = 0.6f;
                DirectionalLight.transform.rotation = Quaternion.LookRotation(-moonPos.normalized, Vector3.up);
            }
        }
    }

    private static Color Grey(Color c)
    {
        float g = c.grayscale;
        return new Color(g, g, g, 1f);
    }

    private Material skyMaterial;

    // The scene uses Unity's default procedural sky, which is a pale washed-out blue by day and
    // nearly black at night. A copy of it is tinted to match the fog: a deeper clean blue in the day,
    // a horizon that melts into the fog, greyer when it's cloudy
    private void TintSky(Color sky, float day, float overcastAmount)
    {
        if (!Application.isPlaying)
            return;
        if (skyMaterial == null)
        {
            Material current = RenderSettings.skybox;
            if (current == null || current.shader == null || current.shader.name != "Skybox/Procedural")
                return;
            skyMaterial = new Material(current) { name = "City Sky (tinted)" };
            RenderSettings.skybox = skyMaterial;
        }
        skyMaterial.SetColor("_SkyTint", Color.Lerp(new Color(0.42f, 0.55f, 0.78f), new Color(0.5f, 0.5f, 0.5f), overcastAmount * 0.8f));
        skyMaterial.SetFloat("_AtmosphereThickness", Mathf.Lerp(0.85f, 1.15f, overcastAmount));
        skyMaterial.SetColor("_GroundColor", sky * 0.8f);
        skyMaterial.SetFloat("_Exposure", Mathf.Lerp(1.1f, 1.3f, day));
    }

    private void UpdateStreetLights(float timePercent)
    {
        // Daytime between 6 AM (0.25) and 6 PM (0.75)
        bool isDay = timePercent >= 0.25f && timePercent < 0.75f;

        bool rescanned = false;
        rescanTimer -= Application.isPlaying ? Time.deltaTime : StreetLightRescanInterval;
        if (rescanTimer <= 0f)
        {
            rescanTimer = StreetLightRescanInterval;
            CacheStreetLights();
            rescanned = true;
        }

        // At night, re-check which lights are near the camera a couple of times a second
        bool distanceCheck = false;
        if (Application.isPlaying && !isDay)
        {
            distanceTimer -= Time.deltaTime;
            if (distanceTimer <= 0f)
            {
                distanceTimer = StreetLightDistanceCheckInterval;
                distanceCheck = true;
            }
        }

        // Only touch the lights when day/night flips, the list was refreshed, or it's time for a distance check
        if (!rescanned && !distanceCheck && lastIsDay == isDay)
            return;
        lastIsDay = isDay;

        Camera cam = Application.isPlaying ? Camera.main : null;
        Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
        float maxDistSqr = streetLightCullDistance * streetLightCullDistance;

        foreach (Light light in streetLights)
        {
            if (light == null) continue;

            float nightIntensity = light.type == LightType.Point ? PointLightNightIntensity : SpotLightNightIntensity;
            if (light.intensity != nightIntensity)
                light.intensity = nightIntensity;

            if (!Application.isPlaying)
            {
                // Edit mode: keep the old behaviour so the scene view looks the same
                light.enabled = true;
                if (isDay) light.intensity = 0f;
                continue;
            }

            // Disabled lights cost nothing; an intensity-0 light was still being processed by the renderer.
            // At night only the lights near the camera are kept on (far ones are barely visible anyway).
            bool on = !isDay && (cam == null || (light.transform.position - camPos).sqrMagnitude <= maxDistSqr);
            if (light.enabled != on)
                light.enabled = on;
        }
    }

    [System.Obsolete]
    private void OnValidate()
    {
        if (DirectionalLight != null)
            return;

        if (RenderSettings.sun != null)
        {
            DirectionalLight = RenderSettings.sun;
        }
        else
        {
            Light[] lights = GameObject.FindObjectsOfType<Light>();
            foreach (Light light in lights)
            {
                if (light.type == LightType.Directional)
                {
                    DirectionalLight = light;
                    return;
                }
            }
        }
    }
}
