using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// The city's colour look, in the spirit of Schedule I's clean, bright, slightly stylised style. It's a
/// global post-processing volume made in code when MainScene loads, with no scene or model edits.
///   - Neutral tonemapping: highlights roll off softly instead of clipping to white
///   - A touch more contrast and colour, a slightly warm white balance
///   - Gentle bloom on bright things (signs, lights, the sky at sunset)
///   - A light vignette
///   - Warm sunlight with soft, blue-tinted shadows
/// Day/night still comes from the LightingManager. The Brightness setting still works on top of this,
/// and Settings > Post-Processing off turns it all off.
/// To try the game without it, set <see cref="Enabled"/> to false.
/// </summary>
public static class CityLook
{
    public static bool Enabled = true;

    private static Volume volume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive)
            return; // a shop on top of the city keeps the city's look
        bool city = Enabled && scene.name == CityPerformance.CityScene;
        if (city && volume == null)
            Build();
        if (volume != null)
            volume.gameObject.SetActive(city);
    }

    private static void Build()
    {
        var go = new GameObject("City Look Volume");
        Object.DontDestroyOnLoad(go);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 50f; // over the scene's own volumes, under the Settings one (brightness)
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.profile = profile;

        Tonemapping tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.Neutral);

        ColorAdjustments colour = profile.Add<ColorAdjustments>(false);
        colour.postExposure.Override(0.1f);
        colour.contrast.Override(12f);
        colour.saturation.Override(14f);

        WhiteBalance white = profile.Add<WhiteBalance>(false);
        white.temperature.Override(6f);

        // Warm light, cool shadows: the sunny, clean feel
        ShadowsMidtonesHighlights smh = profile.Add<ShadowsMidtonesHighlights>(false);
        smh.shadows.Override(new Vector4(0.96f, 0.99f, 1.06f, 0f));
        smh.highlights.Override(new Vector4(1.04f, 1.01f, 0.96f, 0f));

        Bloom bloom = profile.Add<Bloom>(false);
        bloom.threshold.Override(1.05f);
        bloom.intensity.Override(0.3f);
        bloom.scatter.Override(0.6f);

        Vignette vignette = profile.Add<Vignette>(false);
        vignette.intensity.Override(0.18f);
        vignette.smoothness.Override(0.45f);
    }
}
