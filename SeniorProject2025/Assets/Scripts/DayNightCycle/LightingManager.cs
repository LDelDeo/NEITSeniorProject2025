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
        TimeOfDay = PlayerPrefs.GetFloat("TimeOfDay", 0.3f);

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
        RenderSettings.ambientLight = Preset.AmbientColor.Evaluate(timePercent);
        //RenderSettings.fogColor = Preset.FogColor.Evaluate(timePercent);

        if (DirectionalLight != null)
        {
            DirectionalLight.color = Preset.DirectionalColor.Evaluate(timePercent);
            DirectionalLight.transform.localRotation =
                Quaternion.Euler(new Vector3((timePercent * 360f) - 90f, 170f, 0));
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
