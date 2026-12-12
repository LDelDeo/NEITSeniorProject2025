using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The two volume settings, in one place.
/// - Audio (master): scales every sound in the game, sound effects and music, through
///   AudioListener.volume. That covers every AudioSource automatically, including enemies,
///   casino games, UI clicks and anything spawned later, so no sound can miss the slider.
/// - Music: the music tracks only, on top of the master.
/// Both sliders use the same curve (value squared), which sounds even across the slider.
/// </summary>
public static class GameAudio
{
    public const string MasterKey = "SFXVolume";   // kept, so saved settings carry over
    public const string MusicKey = "MusicVolume";

    public static float Curve(float slider) => Mathf.Clamp01(slider) * Mathf.Clamp01(slider);

    /// <summary>Volume for a music AudioSource (the master is applied on top by the listener).</summary>
    public static float Music => Curve(GameSave.GetFloat(MusicKey, 1f));

    /// <summary>Puts the saved master volume on the listener (silent while the game is in the
    /// background, if that setting is on).</summary>
    public static void ApplyMaster() =>
        AudioListener.volume = GameSettings.MutedInBackground ? 0f : Curve(GameSave.GetFloat(MasterKey, 1f));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyOnStart()
    {
        ApplyMaster();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Shops have their own music players (plain AudioSources on an object named "Music" or
    // "MusicManager"), which ignored the Music slider. Scale them by it when their scene loads.
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        float music = Music;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (AudioSource source in root.GetComponentsInChildren<AudioSource>(true))
            {
                // Only 64 sounds can play at once: the city's ambience, NPCs and cars must not take a
                // voice from the gameplay sounds (arrests, hits, UI), which play at the top priority
                if (source.priority < 64)
                    source.priority = 64;
                string n = source.gameObject.name;
                if ((n == "Music" || n == "MusicManager") && source.GetComponent<MusicManager>() == null)
                    source.volume *= music;
            }
    }
}
