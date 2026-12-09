using UnityEngine;
using System.Collections.Generic;

[ExecuteAlways]
public class LightingManager : MonoBehaviour
{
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
        float dusk = Mathf.Clamp01(1f - Mathf.Abs(elevation - 0.04f) / 0.28f);

        // Fog takes the sky's colour so the far edge melts into it instead of a flat grey
        Color sky = Color.Lerp(NightSky, DaySky, day);
        sky = Color.Lerp(sky, DuskSky, dusk * 0.55f);
        sky = Color.Lerp(sky, OvercastSky * Mathf.Lerp(0.3f, 1f, day), overcast * 0.75f);
        RenderSettings.fogColor = sky;

        // Ambient: the preset's colour, a touch brighter and sky-tinted during the day
        Color ambient = Preset.AmbientColor.Evaluate(timePercent);
        Color tinted = Color.Lerp(ambient, sky, 0.3f) * 1.08f;
        ambient = Color.Lerp(ambient, tinted, day);
        float grey = ambient.grayscale;
        ambient = Color.Lerp(ambient, new Color(grey, grey, grey), overcast * 0.4f);
        ambient.a = 1f;
        RenderSettings.ambientLight = ambient;

        if (DirectionalLight != null)
        {
            // Warm sun, orange near the horizon, dimmer and softer-shadowed when it's cloudy
            float strength = Preset.DirectionalColor.Evaluate(timePercent).maxColorComponent * 1.15f;
            Color warm = Color.Lerp(LowSun, HighSun, Mathf.InverseLerp(0.05f, 0.5f, elevation));
            Color sun = warm * strength * Mathf.Lerp(1f, 0.55f, overcast);
            sun.a = 1f;
            DirectionalLight.color = sun;
            DirectionalLight.shadowStrength = Mathf.Lerp(0.82f, 0.45f, overcast);
            DirectionalLight.transform.rotation = Quaternion.LookRotation(-sunPos, Vector3.up);
        }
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
