using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Every setting on the Settings screen (display, graphics, audio, controls, gameplay), stored
/// in PlayerPrefs under "Set_..." and applied by itself when the game starts. They're shared by
/// single player and co-op and survive New Game (see <see cref="GameSave"/>).
///
/// The original three sliders and the fullscreen toggle keep their old keys ("SFXVolume",
/// "MusicVolume", "Sensitivity", "Fullscreen"); the window mode here keeps "Fullscreen" in step.
///
/// Camera settings (field of view, anti-aliasing, shadows, post-processing) are applied to every
/// game camera right before it draws, so they work for the on-foot camera, the car cameras and
/// Cinemachine without touching any prefab. Brightness and motion blur come from a global
/// post-processing volume this creates.
/// </summary>
public static class GameSettings
{
    // ---------------------------------------------------------------- Keys
    // Display
    public const string WindowMode = "Set_WindowMode";
    public const string ResWidth = "Set_ResW";
    public const string ResHeight = "Set_ResH";
    public const string VSync = "Set_VSync";
    public const string FrameCap = "Set_FrameCap";
    public const string FieldOfView = "Set_FOV";
    public const string Brightness = "Set_Brightness";
    public const string ShowFps = "Set_ShowFPS";
    // Graphics
    public const string Preset = "Set_Preset";
    public const string RenderScale = "Set_RenderScale";
    public const string Upscaler = "Set_Upscaler";
    public const string AntiAliasing = "Set_AA";
    public const string Shadows = "Set_Shadows";
    public const string ShadowDistance = "Set_ShadowDist";
    public const string DrawDistance = "Set_DrawDist";
    public const string Textures = "Set_Textures";
    public const string Anisotropic = "Set_Aniso";
    public const string PostProcessing = "Set_PostFX";
    public const string MotionBlur = "Set_MotionBlur";
    public const string AmbientOcclusion = "Set_AO";
    public const string Bloom = "Set_Bloom";
    // Audio
    public const string MuteInBackground = "Set_MuteBG";
    // Controls
    public const string InvertY = "Set_InvertY";
    public const string CameraShake = "Set_Shake";
    public const string HeadBob = "Set_HeadBob";
    // Gameplay / HUD
    public const string Crosshair = "Set_Crosshair";
    public const string CrosshairSize = "Set_CrosshairSize";
    public const string Nameplates = "Set_Nameplates";
    public const string Chat = "Set_Chat";

    private static readonly Dictionary<string, float> Defaults = new Dictionary<string, float>
    {
        { WindowMode, 1 }, { ResWidth, 0 }, { ResHeight, 0 }, { VSync, 0 }, { FrameCap, 7 },
        { FieldOfView, BaseFov }, { Brightness, 0 }, { ShowFps, 1 },
        { Preset, 4 }, { RenderScale, 1 }, { Upscaler, 0 }, { AntiAliasing, 0 }, { Shadows, 2 }, { ShadowDistance, 70 },
        { DrawDistance, 450 }, { Textures, 0 }, { Anisotropic, 1 }, { PostProcessing, 1 }, { MotionBlur, 1 }, { AmbientOcclusion, 1 }, { Bloom, 1 },
        { MuteInBackground, 0 },
        { InvertY, 0 }, { CameraShake, 1 }, { HeadBob, 1 },
        { Crosshair, 1 }, { CrosshairSize, 1 }, { Nameplates, 1 }, { Chat, 1 },
    };

    // The values each setting can have. A saved value outside its range (or not a number) is
    // treated as missing, so a broken PlayerPrefs entry falls back to the default instead of
    // being applied
    private static readonly Dictionary<string, Vector2> Ranges = new Dictionary<string, Vector2>
    {
        { WindowMode, new Vector2(0, 2) }, { ResWidth, new Vector2(0, 16384) }, { ResHeight, new Vector2(0, 16384) },
        { VSync, new Vector2(0, 1) }, { FrameCap, new Vector2(0, 7) }, { FieldOfView, new Vector2(60, 100) },
        { Brightness, new Vector2(-1, 1) }, { ShowFps, new Vector2(0, 1) },
        { Preset, new Vector2(0, 4) }, { RenderScale, new Vector2(0.5f, 1) }, { Upscaler, new Vector2(0, 1) },
        { AntiAliasing, new Vector2(0, 4) }, { Shadows, new Vector2(0, 3) }, { ShadowDistance, new Vector2(10, 150) },
        { DrawDistance, new Vector2(250, 1000) }, { Textures, new Vector2(0, 2) }, { Anisotropic, new Vector2(0, 2) },
        { PostProcessing, new Vector2(0, 1) }, { MotionBlur, new Vector2(0, 1) }, { AmbientOcclusion, new Vector2(0, 1) },
        { Bloom, new Vector2(0, 1) }, { MuteInBackground, new Vector2(0, 1) },
        { InvertY, new Vector2(0, 1) }, { CameraShake, new Vector2(0, 1) }, { HeadBob, new Vector2(0, 1) },
        { Crosshair, new Vector2(0, 1) }, { CrosshairSize, new Vector2(0.5f, 2) }, { Nameplates, new Vector2(0, 1) }, { Chat, new Vector2(0, 1) },
    };

    /// <summary>
    /// The settings that can leave the screen black or the game frozen on some PCs (window,
    /// resolution and the heavier graphics options). Changing one from the settings screen starts
    /// a trial: the old values are kept until the player confirms (see <see cref="BeginTrial"/>).
    /// </summary>
    public static readonly string[] RiskyKeys =
        { WindowMode, ResWidth, ResHeight, Preset, RenderScale, Upscaler, AntiAliasing, Shadows, AmbientOcclusion, PostProcessing };

    /// <summary>The Display and Graphics keys, put back to defaults by the -safe-graphics launch option.</summary>
    private static readonly string[] GraphicsKeys =
    {
        WindowMode, ResWidth, ResHeight, VSync, FrameCap, Brightness,
        Preset, RenderScale, Upscaler, AntiAliasing, Shadows, ShadowDistance, DrawDistance, Textures, Anisotropic,
        PostProcessing, MotionBlur, AmbientOcclusion, Bloom,
    };

    /// <summary>All the keys above (New Game keeps these).</summary>
    public static IEnumerable<string> AllKeys => Defaults.Keys;

    // ---------------------------------------------------------------- Choices
    public static readonly string[] WindowModeNames = { "Fullscreen", "Borderless", "Windowed" };
    private static readonly FullScreenMode[] WindowModes =
        { FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };
    public static readonly string[] FrameCapNames = { "30", "60", "75", "120", "144", "165", "240", "Unlimited" };
    private static readonly int[] FrameCaps = { 30, 60, 75, 120, 144, 165, 240, -1 };
    public static readonly string[] PresetNames = { "Low", "Medium", "High", "Ultra", "Custom" };
    public const int CustomPreset = 4;
    public static readonly string[] AntiAliasingNames = { "Off", "FXAA", "SMAA", "MSAA 2x", "MSAA 4x" };
    public static readonly string[] ShadowNames = { "Off", "Low", "Medium", "High" };
    private static readonly int[] ShadowResolutions = { 1024, 1024, 2048, 4096 };
    public static readonly string[] TextureNames = { "Full", "Half", "Quarter" };
    public static readonly string[] AnisotropicNames = { "Off", "On", "Forced" };
    // How a render resolution below 100% is scaled up. STP (Unity's temporal upscaler) is sharper,
    // but on some PCs it leaves the screen black or frozen, so it's opt-in and never set by a preset
    public static readonly string[] UpscalerNames = { "Standard", "STP (Experimental)" };

    public const float BaseFov = 60f; // what the player and car cameras are built with

    // What each preset sets: render scale, AA, shadows, shadow distance, draw distance, textures, anisotropic
    private static readonly float[][] PresetValues =
    {
        new float[] { 0.7f,  0, 1, 25, 300,  1, 0, 0 }, // Low
        new float[] { 0.85f, 1, 2, 40, 400,  0, 1, 1 }, // Medium
        new float[] { 1f,    2, 2, 70, 450,  0, 1, 1 }, // High
        new float[] { 1f,    4, 3, 110, 700, 0, 2, 1 }, // Ultra
    };
    private static readonly string[] PresetKeys = { RenderScale, AntiAliasing, Shadows, ShadowDistance, DrawDistance, Textures, Anisotropic, AmbientOcclusion };

    // ---------------------------------------------------------------- Reading

    public static float Get(string key)
    {
        if (key == WindowMode && !PlayerPrefs.HasKey(WindowMode))
            return PlayerPrefs.GetInt("Fullscreen", 1) == 1 ? 1 : 2; // follow the old fullscreen toggle
        float fallback = Defaults.TryGetValue(key, out float d) ? d : 0f;
        float v = PlayerPrefs.GetFloat(key, fallback);
        if (!IsValid(key, v))
            return fallback;
        return v;
    }

    private static bool IsValid(string key, float v)
    {
        if (float.IsNaN(v) || float.IsInfinity(v))
            return false;
        return !Ranges.TryGetValue(key, out Vector2 r) || (v >= r.x - 0.001f && v <= r.y + 0.001f);
    }

    public static int GetInt(string key) => Mathf.RoundToInt(Get(key));
    public static bool On(string key) => Get(key) > 0.5f;
    public static float Default(string key) => Defaults.TryGetValue(key, out float d) ? d : 0f;

    public static bool IsFullscreen => GetInt(WindowMode) != 2;

    // ---------------------------------------------------------------- Writing

    /// <summary>Saves a setting and applies it straight away.</summary>
    public static void Set(string key, float value)
    {
        if (!IsValid(key, value))
            value = Default(key);
        PlayerPrefs.SetFloat(key, value);

        if (System.Array.IndexOf(PresetKeys, key) >= 0 && !applyingPreset)
            PlayerPrefs.SetFloat(Preset, CustomPreset); // changed by hand

        switch (key)
        {
            case WindowMode:
                PlayerPrefs.SetInt("Fullscreen", value < 1.5f ? 1 : 0); // the old toggle
                ApplyWindow();
                break;
            case ResWidth:
            case ResHeight:
                ApplyWindow();
                break;
            case VSync:
            case FrameCap:
                ApplyFrameRate();
                break;
            case Preset:
                ApplyPreset(Mathf.RoundToInt(value));
                break;
            case RenderScale:
            case Upscaler:
            case AntiAliasing:
            case Shadows:
            case ShadowDistance:
            case Textures:
            case Anisotropic:
            case AmbientOcclusion:
                ApplyQuality();
                break;
            case DrawDistance:
                CityPerformance.ApplyFog();
                break;
            case Brightness:
            case MotionBlur:
            case Bloom:
                ApplyVolume();
                break;
            case MuteInBackground:
                GameAudio.ApplyMaster();
                break;
        }
        PlayerPrefs.Save();
    }

    /// <summary>Puts every key in the list back to its default.</summary>
    public static void ResetToDefaults(IEnumerable<string> keys)
    {
        foreach (string key in keys)
            if (Defaults.TryGetValue(key, out float d))
                Set(key, d);
    }

    private static bool applyingPreset;

    private static void ApplyPreset(int preset)
    {
        if (preset < 0 || preset >= PresetValues.Length)
            return; // Custom: leave everything as it is
        applyingPreset = true;
        for (int i = 0; i < PresetKeys.Length; i++)
            PlayerPrefs.SetFloat(PresetKeys[i], PresetValues[preset][i]);
        applyingPreset = false;
        ApplyQuality();
        CityPerformance.ApplyFog();
    }

    // ---------------------------------------------------------------- Applying

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyOnStart()
    {
        // Steam launch option (Properties > General > Launch Options): -safe-graphics puts the
        // display and graphics settings back to their defaults before anything is drawn
        if (HasLaunchArg("-safe-graphics"))
        {
            ResetRaw(GraphicsKeys);
            ClearTrial();
            Debug.Log("[Settings] -safe-graphics: display and graphics settings reset to defaults");
        }
        // The last session changed a graphics setting and never confirmed it (the game froze,
        // went black or was closed): go back to the settings from before that change
        else if (TrialPending)
        {
            RestoreTrial();
            Debug.Log("[Settings] Unconfirmed graphics change from the last session reverted");
        }

        try
        {
            ApplyWindow();
            ApplyFrameRate();
            ApplyQuality();
        }
        catch (System.Exception e)
        {
            // Never let a bad saved setting stop the game starting: fall back to the defaults
            Debug.LogError("[Settings] Applying saved settings failed, using defaults: " + e);
            ResetRaw(GraphicsKeys);
            try { ApplyWindow(); ApplyFrameRate(); ApplyQuality(); }
            catch (System.Exception e2) { Debug.LogError("[Settings] Defaults failed too: " + e2); }
        }

        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
        RenderPipelineManager.endCameraRendering -= AfterCamera;
        RenderPipelineManager.endCameraRendering += AfterCamera;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.focusChanged -= OnFocusChanged;
        Application.focusChanged += OnFocusChanged;
        Application.quitting -= RestorePipelineAsset;
        Application.quitting += RestorePipelineAsset;
    }

    private static bool HasLaunchArg(string arg)
    {
        foreach (string a in System.Environment.GetCommandLineArgs())
            if (string.Equals(a, arg, System.StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>Puts keys back to their defaults without applying anything (startup only).</summary>
    private static void ResetRaw(IEnumerable<string> keys)
    {
        foreach (string key in keys)
            PlayerPrefs.DeleteKey(key);
        PlayerPrefs.DeleteKey("Fullscreen"); // the old toggle, which the window mode follows
        PlayerPrefs.Save();
    }

    // ---------------------------------------------------------------- Trial (keep or revert)

    // While a trial is running, the values from before it are saved under "SetBak_..." and
    // "Set_Trial" is 1. Keep clears it; Revert, the countdown running out, or the next launch
    // finding it still set puts the old values back. So a setting that blacks out or freezes the
    // screen is undone by just waiting, or by restarting the game.
    private const string TrialFlag = "Set_Trial";
    private const string BackupPrefix = "SetBak_";
    private const string BackupMissing = "SetBak_Missing_";

    public static bool TrialPending => PlayerPrefs.GetInt(TrialFlag, 0) == 1;

    public static bool IsRisky(string key) => System.Array.IndexOf(RiskyKeys, key) >= 0;

    /// <summary>Saves the current settings so the next risky change can be undone. Does nothing
    /// if a trial is already running (the backup stays the one from before the first change).</summary>
    public static void BeginTrial()
    {
        if (TrialPending)
            return;
        foreach (string key in Defaults.Keys)
        {
            if (PlayerPrefs.HasKey(key))
            {
                PlayerPrefs.SetFloat(BackupPrefix + key, PlayerPrefs.GetFloat(key));
                PlayerPrefs.DeleteKey(BackupMissing + key);
            }
            else
            {
                PlayerPrefs.DeleteKey(BackupPrefix + key);
                PlayerPrefs.SetInt(BackupMissing + key, 1);
            }
        }
        PlayerPrefs.SetInt(BackupPrefix + "Fullscreen", PlayerPrefs.GetInt("Fullscreen", -1));
        PlayerPrefs.SetInt(TrialFlag, 1);
        PlayerPrefs.Save();
    }

    /// <summary>The player kept the new settings.</summary>
    public static void ConfirmTrial() => ClearTrial();

    /// <summary>Puts back the settings from before the trial and applies them.</summary>
    public static void RevertTrial()
    {
        if (!TrialPending)
            return;
        RestoreTrial();
        ApplyWindow();
        ApplyFrameRate();
        ApplyQuality();
        CityPerformance.ApplyFog();
        ApplyVolume();
    }

    private static void RestoreTrial()
    {
        foreach (string key in Defaults.Keys)
        {
            if (PlayerPrefs.HasKey(BackupPrefix + key))
                PlayerPrefs.SetFloat(key, PlayerPrefs.GetFloat(BackupPrefix + key));
            else if (PlayerPrefs.GetInt(BackupMissing + key, 0) == 1)
                PlayerPrefs.DeleteKey(key);
        }
        int fullscreen = PlayerPrefs.GetInt(BackupPrefix + "Fullscreen", -1);
        if (fullscreen >= 0) PlayerPrefs.SetInt("Fullscreen", fullscreen);
        else PlayerPrefs.DeleteKey("Fullscreen");
        ClearTrial();
    }

    private static void ClearTrial()
    {
        foreach (string key in Defaults.Keys)
        {
            PlayerPrefs.DeleteKey(BackupPrefix + key);
            PlayerPrefs.DeleteKey(BackupMissing + key);
        }
        PlayerPrefs.DeleteKey(BackupPrefix + "Fullscreen");
        PlayerPrefs.DeleteKey(TrialFlag);
        PlayerPrefs.Save();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyVolume();
        cameras.Clear();
    }

    private static void OnFocusChanged(bool focused) => GameAudio.ApplyMaster();

    /// <summary>True while "mute when in background" is on and the game window isn't focused.</summary>
    public static bool MutedInBackground => On(MuteInBackground) && !Application.isFocused;

    public static void ApplyWindow()
    {
        int modeIndex = Mathf.Clamp(GetInt(WindowMode), 0, WindowModes.Length - 1);
        FullScreenMode mode = WindowModes[modeIndex];
        int w = GetInt(ResWidth), h = GetInt(ResHeight);
        if (w <= 0 || h <= 0)
        {
            if (mode == FullScreenMode.Windowed) { w = 1280; h = 720; } // what the old toggle used
            else { w = Display.main.systemWidth; h = Display.main.systemHeight; }
        }
        Screen.SetResolution(w, h, mode);
    }

    public static void ApplyFrameRate()
    {
        QualitySettings.vSyncCount = On(VSync) ? 1 : 0;
        int cap = Mathf.Clamp(GetInt(FrameCap), 0, FrameCaps.Length - 1);
        Application.targetFrameRate = On(VSync) ? -1 : FrameCaps[cap];
    }

    /// <summary>The resolutions the monitor supports, biggest last, without refresh-rate duplicates.</summary>
    public static List<Vector2Int> Resolutions()
    {
        var list = new List<Vector2Int>();
        foreach (Resolution r in Screen.resolutions)
        {
            var size = new Vector2Int(r.width, r.height);
            if (size.x >= 800 && !list.Contains(size))
                list.Add(size);
        }
        list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        return list;
    }

    // -------- Render pipeline (render scale, MSAA, shadows)

    private static UniversalRenderPipelineAsset Pipeline => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

    // The asset's own values, put back when the game closes: in the editor, changing the asset
    // at runtime would otherwise save into the project file
    private static bool savedOriginal;
    private static float originalScale, originalShadowDistance;
    private static UpscalingFilterSelection originalFilter;
    private static int originalCascades = 2;
    private static Vector3 originalSplit4;
    private static Vector2 originalSplit3;
    private static int originalMsaa, originalShadowRes;

    public static void ApplyQuality()
    {
        QualitySettings.globalTextureMipmapLimit = Mathf.Clamp(GetInt(Textures), 0, 2);
        QualitySettings.anisotropicFiltering = (AnisotropicFiltering)Mathf.Clamp(GetInt(Anisotropic), 0, 2);

        UniversalRenderPipelineAsset asset = Pipeline;
        if (asset == null)
            return;
        if (!savedOriginal)
        {
            savedOriginal = true;
            originalScale = asset.renderScale;
            originalFilter = asset.upscalingFilter;
            originalShadowDistance = asset.shadowDistance;
            originalMsaa = asset.msaaSampleCount;
            originalShadowRes = asset.mainLightShadowmapResolution;
            originalCascades = asset.shadowCascadeCount;
            originalSplit4 = asset.cascade4Split;
            originalSplit3 = asset.cascade3Split;
        }

        asset.renderScale = Mathf.Clamp(Get(RenderScale), 0.5f, 1f);
        // Below full resolution: STP (Unity's temporal upscaler) only if the player picked it and
        // the GPU can run it. It used to be on for every scale below 100%, which left the screen
        // black and frozen on some PCs (the Low and Medium presets), and since the setting is
        // saved, the game stayed black on every launch after
        bool stp = GetInt(Upscaler) == 1 && SystemInfo.supportsComputeShaders && SystemInfo.graphicsShaderLevel >= 45;
        asset.upscalingFilter = asset.renderScale < 0.99f
            ? (stp ? UpscalingFilterSelection.STP : UpscalingFilterSelection.Linear)
            : originalFilter;
        int aa = GetInt(AntiAliasing);
        asset.msaaSampleCount = aa == 3 ? 2 : aa == 4 ? 4 : 1;
        int shadows = Mathf.Clamp(GetInt(Shadows), 0, ShadowResolutions.Length - 1);
        asset.mainLightShadowmapResolution = ShadowResolutions[shadows];
        asset.shadowDistance = Mathf.Clamp(Get(ShadowDistance), 10f, 150f);
        // Past 45 m, more cascades with most of the detail packed close to the camera, so nearby
        // shadows stay crisp while far ones still reach the distance: three on Medium, four on High
        // (each cascade draws the shadow casters again, so the cheaper settings keep two)
        int cascades = asset.shadowDistance <= 45f || shadows < 2 ? 2 : shadows >= 3 ? 4 : 3;
        asset.shadowCascadeCount = cascades;
        if (cascades == 3) asset.cascade3Split = new Vector2(0.12f, 0.35f);
        if (cascades == 4) asset.cascade4Split = new Vector3(0.07f, 0.18f, 0.42f);

        SetAmbientOcclusion(On(AmbientOcclusion));
    }

    // -------- Ambient occlusion (the SSAO feature on the renderer; soft contact shadows in corners)

    private static readonly List<ScriptableRendererFeature> aoFeatures = new List<ScriptableRendererFeature>();
    private static readonly List<bool> aoOriginal = new List<bool>();

    private static void SetAmbientOcclusion(bool on)
    {
        if (aoFeatures.Count == 0)
        {
            var field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field?.GetValue(Pipeline) is ScriptableRendererData[] list)
                foreach (ScriptableRendererData data in list)
                    if (data != null)
                        foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                            if (feature != null && feature.GetType().Name == "ScreenSpaceAmbientOcclusion")
                            {
                                aoFeatures.Add(feature);
                                aoOriginal.Add(feature.isActive);
                            }
        }
        for (int i = 0; i < aoFeatures.Count; i++)
            if (aoFeatures[i] != null)
                aoFeatures[i].SetActive(on && aoOriginal[i]);
    }

    private static void RestorePipelineAsset()
    {
#if UNITY_EDITOR
        UniversalRenderPipelineAsset asset = Pipeline;
        if (asset == null || !savedOriginal)
            return;
        asset.renderScale = originalScale;
        asset.upscalingFilter = originalFilter;
        asset.shadowDistance = originalShadowDistance;
        asset.msaaSampleCount = originalMsaa;
        asset.mainLightShadowmapResolution = originalShadowRes;
        asset.shadowCascadeCount = originalCascades;
        asset.cascade4Split = originalSplit4;
        asset.cascade3Split = originalSplit3;
        for (int i = 0; i < aoFeatures.Count; i++)
            if (aoFeatures[i] != null)
                aoFeatures[i].SetActive(aoOriginal[i]);
#endif
    }

    // -------- Brightness and motion blur (a global post-processing volume)

    private static Volume volume;
    private static ColorAdjustments colorAdjustments;
    private static UnityEngine.Rendering.Universal.MotionBlur motionBlur;
    private static UnityEngine.Rendering.Universal.Bloom bloom;

    public static void ApplyVolume()
    {
        if (volume == null)
        {
            var go = new GameObject("Settings Volume");
            Object.DontDestroyOnLoad(go);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1000f; // above the scenes' own volumes
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.profile = profile;
            colorAdjustments = profile.Add<ColorAdjustments>(false);
            motionBlur = profile.Add<UnityEngine.Rendering.Universal.MotionBlur>(false);
            bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>(false);
        }

        bloom.active = !On(Bloom); // on: leave the scene's bloom alone
        bloom.intensity.Override(0f);

        float brightness = Get(Brightness);
        colorAdjustments.active = Mathf.Abs(brightness) > 0.01f; // off: the scene's own look
        colorAdjustments.postExposure.Override(brightness);

        motionBlur.active = !On(MotionBlur); // on: leave the scene's motion blur alone
        motionBlur.intensity.Override(0f);
    }

    // -------- Per camera (field of view, anti-aliasing, shadows, post-processing)

    private class CameraState
    {
        public UniversalAdditionalCameraData data;
        public bool shadows, postProcessing;
        public float fovBefore;
    }

    private static readonly Dictionary<Camera, CameraState> cameras = new Dictionary<Camera, CameraState>();

    private static bool IsGameCamera(Camera cam) => CityPerformance.IsViewCamera(cam); // not the map cameras

    private static void BeforeCamera(ScriptableRenderContext context, Camera cam)
    {
        if (!IsGameCamera(cam))
            return;

        if (!cameras.TryGetValue(cam, out CameraState state))
        {
            state = new CameraState { data = cam.GetComponent<UniversalAdditionalCameraData>() };
            if (state.data != null)
            {
                state.shadows = state.data.renderShadows;
                state.postProcessing = state.data.renderPostProcessing;
            }
            cameras[cam] = state;
        }

        if (state.data != null)
        {
            int aa = GetInt(AntiAliasing);
            state.data.antialiasing = aa == 1 ? AntialiasingMode.FastApproximateAntialiasing
                                    : aa == 2 ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                                    : AntialiasingMode.None;
            state.data.antialiasingQuality = AntialiasingQuality.High;
            state.data.renderShadows = state.shadows && GetInt(Shadows) > 0;
            state.data.renderPostProcessing = state.postProcessing && On(PostProcessing);
        }

        // Field of view: added on top of whatever the game set this frame (the car widens it with
        // speed), then put back after drawing so the game's own scripts never see the change
        state.fovBefore = cam.fieldOfView;
        if (LocalPlayer.Transform != null)
            cam.fieldOfView = Mathf.Clamp(state.fovBefore + Get(FieldOfView) - BaseFov, 20f, 140f);
    }

    private static void AfterCamera(ScriptableRenderContext context, Camera cam)
    {
        if (IsGameCamera(cam) && cameras.TryGetValue(cam, out CameraState state))
            cam.fieldOfView = state.fovBefore;
    }
}
