using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Frame-rate settings for the city, set up by itself when MainScene loads (no scene edits):
/// - Draw distance: game cameras stop drawing at <see cref="FarClip"/> m (Settings > Graphics >
///   Draw Distance, 450 m by default) instead of 1000 m, with light distance fog so the edge fades
///   out instead of popping.
/// - Ambient smoke/steam effects placed in the scene: fewer particles, and paused while off screen.
/// (Occlusion culling and skipping tiny far-away meshes are turned on in the PC render settings.)
/// </summary>
public static class CityPerformance
{
    public const string CityScene = "MainScene";
    public static float FarClip => Mathf.Clamp(GameSettings.Get(GameSettings.DrawDistance), 250f, 1000f);
    // The fog starts a bit over half way out and is thick just before the cut-off (260-440 m at 450 m)
    private static float FogStart => FarClip * 0.58f;
    private static float FogEnd => FarClip * 0.98f;
    private const int MaxAmbientParticles = 200;

    private static bool inCity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        RenderPipelineManager.beginCameraRendering -= ClampCamera;
        RenderPipelineManager.beginCameraRendering += ClampCamera;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive)
            return; // a shop on top of the city keeps the city's settings
        inCity = scene.name == CityScene;
        if (!inCity)
        {
            SetFog(RenderSettings.fog); // don't carry the city's fog switch into other scenes
            return;
        }

        ApplyFog();

        // Ambient effects that loop forever (smoke from chimneys, steam...): fewer particles,
        // and they stop simulating while nobody can see them
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                if (!main.loop)
                    continue;
                if (main.maxParticles > MaxAmbientParticles)
                    main.maxParticles = MaxAmbientParticles;
                main.cullingMode = ParticleSystemCullingMode.Pause;
            }
    }

    /// <summary>Fades the far edge out (linear fog, in the scene's own fog colour). Also called when
    /// the draw distance setting changes.</summary>
    public static void ApplyFog()
    {
        if (!inCity)
            return;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = FogStart;
        RenderSettings.fogEndDistance = FogEnd;
    }

    /// <summary>A camera you look through (on foot, in the car), not the map cameras or previews.
    /// The big map is a normal perspective camera ~800 m up looking straight down (MapCamera): the
    /// 450 m draw distance and the fog made it draw nothing but the sky.</summary>
    public static bool IsViewCamera(Camera cam)
    {
        if (cam == null || cam.orthographic || cam.targetTexture != null || cam.cameraType != CameraType.Game)
            return false;
        if (cam.name.Contains("Map") || cam.transform.position.y > 300f)
            return false;
        return true;
    }

    // Fog on or off for the camera about to draw. RenderSettings alone isn't enough: the fog shader
    // switch can be set once per frame, before any camera draws, so flip that switch as well.
    private static void SetFog(bool on)
    {
        RenderSettings.fog = on;
        if (on && RenderSettings.fogMode == FogMode.Linear)
            Shader.EnableKeyword("FOG_LINEAR");
        else
            Shader.DisableKeyword("FOG_LINEAR");
    }

    // Every game camera in the city (on foot, in the car, Cinemachine or not), right before it draws.
    // Cameras that render to a texture (map, previews) and orthographic ones are left alone.
    private static void ClampCamera(ScriptableRenderContext context, Camera cam)
    {
        if (!inCity || cam == null)
            return;

        // The map camera floats ~800 m above the city, past where the fog is solid, so with fog on
        // the whole map came out grey. Fog only for the cameras you look through.
        bool viewCamera = IsViewCamera(cam);
        SetFog(viewCamera || cam.cameraType == CameraType.SceneView);
        if (!viewCamera)
            return;
        // The baked occlusion data is older than the current city, so it hid buildings that are
        // really in view (they popped out at a distance). Fog and the far clip do the culling instead.
        cam.useOcclusionCulling = false;
        float far = FarClip;
        if (cam.farClipPlane > far)
            cam.farClipPlane = far;
    }
}
