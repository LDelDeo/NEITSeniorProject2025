using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Turns off shadow casting for small props (bottles, trash, small signs...) when a scene loads.
// The main scene has ~11,000 shadow-casting renderers, and every one of them inside the shadow
// distance is drawn again for each shadow cascade. Small props barely show a visible shadow,
// so this cuts a lot of draw calls for almost no visual change.
// No scene setup needed. Set Enabled to false (or delete this file) to go back to the old behaviour.
public static class SmallPropShadowCulling
{
    public static bool Enabled = true;

    // Renderers whose bounding box diagonal is smaller than this (in metres) stop casting shadows
    public const float MaxPropSize = 1.5f;

    private const int PlayerLayer = 14;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Apply();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

    private static void Apply()
    {
        if (!Enabled)
            return;

        MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (MeshRenderer r in renderers)
        {
            if (r.shadowCastingMode != ShadowCastingMode.On || r.gameObject.layer == PlayerLayer)
                continue;

            if (r.bounds.size.sqrMagnitude < MaxPropSize * MaxPropSize)
                r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
