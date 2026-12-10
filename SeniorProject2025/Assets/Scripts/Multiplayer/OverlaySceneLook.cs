using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A shop or casino scene's own sky and ambient light, saved into the scene (by
/// Tools > Clocked In > Save Overlay Scene Looks, or BatchTasks.SaveOverlayLooks).
///
/// Those scenes open on top of the city (<see cref="OnlineOverlay"/>), and a scene loaded on top
/// uses the city's sky, ambient light and fog instead of its own, so the camo shop showed the city's
/// sky (or nothing) behind the guns. While one is open, this puts its own look back, and the city's
/// look returns when it closes.
/// </summary>
public class OverlaySceneLook : MonoBehaviour
{
    public Material skybox;
    public AmbientMode ambientMode;
    public Color ambientLight, ambientSky, ambientEquator, ambientGround;
    public float ambientIntensity = 1f;
    public float[] ambientProbe = new float[27]; // SphericalHarmonicsL2, 3 x 9
    public bool fog;
    public Color fogColor;
    public FogMode fogMode;
    public float fogDensity, fogStart, fogEnd;

    // The city's look, while an overlay is open
    private static bool saved;
    /// <summary>A shop or casino look is in use (the city's day/night must leave the sky and ambient alone).</summary>
    public static bool InUse => saved;
    private static Material cSkybox;
    private static AmbientMode cMode;
    private static Color cLight, cSky, cEquator, cGround, cFogColor;
    private static float cIntensity, cFogDensity, cFogStart, cFogEnd;
    private static SphericalHarmonicsL2 cProbe;
    private static bool cFog;
    private static FogMode cFogMode;

    public void Capture()
    {
        skybox = RenderSettings.skybox;
        ambientMode = RenderSettings.ambientMode;
        ambientLight = RenderSettings.ambientLight;
        ambientSky = RenderSettings.ambientSkyColor;
        ambientEquator = RenderSettings.ambientEquatorColor;
        ambientGround = RenderSettings.ambientGroundColor;
        ambientIntensity = RenderSettings.ambientIntensity;
        SphericalHarmonicsL2 sh = RenderSettings.ambientProbe;
        ambientProbe = new float[27];
        for (int c = 0; c < 3; c++)
            for (int i = 0; i < 9; i++)
                ambientProbe[c * 9 + i] = sh[c, i];
        fog = RenderSettings.fog;
        fogColor = RenderSettings.fogColor;
        fogMode = RenderSettings.fogMode;
        fogDensity = RenderSettings.fogDensity;
        fogStart = RenderSettings.fogStartDistance;
        fogEnd = RenderSettings.fogEndDistance;
    }

    /// <summary>The overlay scene finished loading: use its look (and give its cameras its sky).</summary>
    public void Use()
    {
        if (!saved)
        {
            cSkybox = RenderSettings.skybox; cMode = RenderSettings.ambientMode; cLight = RenderSettings.ambientLight;
            cSky = RenderSettings.ambientSkyColor; cEquator = RenderSettings.ambientEquatorColor; cGround = RenderSettings.ambientGroundColor;
            cIntensity = RenderSettings.ambientIntensity; cProbe = RenderSettings.ambientProbe;
            cFog = RenderSettings.fog; cFogColor = RenderSettings.fogColor; cFogMode = RenderSettings.fogMode;
            cFogDensity = RenderSettings.fogDensity; cFogStart = RenderSettings.fogStartDistance; cFogEnd = RenderSettings.fogEndDistance;
            saved = true;
        }

        RenderSettings.skybox = skybox;
        RenderSettings.ambientMode = ambientMode;
        RenderSettings.ambientLight = ambientLight;
        RenderSettings.ambientSkyColor = ambientSky;
        RenderSettings.ambientEquatorColor = ambientEquator;
        RenderSettings.ambientGroundColor = ambientGround;
        RenderSettings.ambientIntensity = ambientIntensity;
        if (ambientProbe != null && ambientProbe.Length == 27)
        {
            var sh = new SphericalHarmonicsL2();
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < 9; i++)
                    sh[c, i] = ambientProbe[c * 9 + i];
            RenderSettings.ambientProbe = sh;
        }
        RenderSettings.fog = fog;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogMode = fogMode;
        RenderSettings.fogDensity = fogDensity;
        RenderSettings.fogStartDistance = fogStart;
        RenderSettings.fogEndDistance = fogEnd;

        // A camera's own Skybox component wins over RenderSettings, so the sky is right from frame one
        if (skybox != null)
            foreach (Camera cam in FindCameras())
                if (cam.clearFlags == CameraClearFlags.Skybox)
                {
                    Skybox s = cam.GetComponent<Skybox>();
                    if (s == null) s = cam.gameObject.AddComponent<Skybox>();
                    if (s.material == null) s.material = skybox;
                }
        DynamicGI.UpdateEnvironment();
    }

    private Camera[] FindCameras()
    {
        var list = new System.Collections.Generic.List<Camera>();
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            list.AddRange(root.GetComponentsInChildren<Camera>(true));
        return list.ToArray();
    }

    /// <summary>Back to the city: its own look again.</summary>
    public static void RestoreCity()
    {
        if (!saved)
            return;
        saved = false;
        RenderSettings.skybox = cSkybox;
        RenderSettings.ambientMode = cMode;
        RenderSettings.ambientLight = cLight;
        RenderSettings.ambientSkyColor = cSky;
        RenderSettings.ambientEquatorColor = cEquator;
        RenderSettings.ambientGroundColor = cGround;
        RenderSettings.ambientIntensity = cIntensity;
        RenderSettings.ambientProbe = cProbe;
        RenderSettings.fog = cFog;
        RenderSettings.fogColor = cFogColor;
        RenderSettings.fogMode = cFogMode;
        RenderSettings.fogDensity = cFogDensity;
        RenderSettings.fogStartDistance = cFogStart;
        RenderSettings.fogEndDistance = cFogEnd;
        DynamicGI.UpdateEnvironment();
    }
}
