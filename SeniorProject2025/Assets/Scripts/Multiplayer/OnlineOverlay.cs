using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Online co-op (Phase 4): the casino games, upgrade store and shops open on top of the city
/// instead of replacing it, so you stay in the shared world while you're in them.
///
/// The scene is loaded additively and moved far above the city (it has its own camera, lights and
/// UI). The city keeps running underneath (crimes, enemies, teammates), but your city camera, HUD,
/// lights, audio listener and controls are switched off. Teammates don't see you (you're "inside"),
/// and enemies ignore you. Leaving the scene the usual way unloads it, switches the city back on
/// and reloads anything the scene may have changed (money, XP, upgrades, car, camo).
/// </summary>
public static class OnlineOverlay
{
    // Far enough above the city that neither camera sees the other's world
    private static readonly Vector3 Offset = new Vector3(0f, 3000f, 0f);

    // Your own city controls, switched off while a scene is open on top
    private static readonly Type[] ControlTypes =
    {
        typeof(FPController), typeof(FPShooting), typeof(PauseMenu), typeof(EnterCarScript),
        typeof(PlayerMap), typeof(CarController), typeof(DebugConsole),
        typeof(EnterCasinoGame), typeof(EnterUpgradeScene),
        typeof(LightingManager), // day/night would keep repainting the ambient light over the scene's own
    };

    private static string openScene;
    private static bool busy;
    private static readonly List<Behaviour> switchedOff = new List<Behaviour>();
    private static readonly List<AudioSource> pausedAudio = new List<AudioSource>();
    private static readonly List<Action> onClose = new List<Action>();

    public static bool IsOpen => openScene != null || busy;

    /// <summary>Single player, in the city: shops and casino games open on top of it too (no loading
    /// screen). While one is open in single player the city's crime clock and Heat stand still.</summary>
    public static bool SinglePlayerOverlays = true;
    public static bool InSinglePlayerCity =>
        SinglePlayerOverlays && !MultiplayerSession.IsOnline && (openScene != null || SceneManager.GetActiveScene().name == MultiplayerSession.GameScene);

    /// <summary>Single player with a shop or game open: the city waits for you.</summary>
    public static bool CityOnHold => IsOpen && !MultiplayerSession.IsOnline;

    /// <summary>Scenes that open as overlays online (everything except the city and the menu).</summary>
    public static bool IsOverlayScene(string sceneName) =>
        sceneName != MultiplayerSession.GameScene && sceneName != MultiplayerSession.MenuScene
        && Application.CanStreamedLevelBeLoaded(sceneName);

    /// <summary>Runs now, or once the open scene is closed (e.g. a crime payout screen).</summary>
    public static void WhenClosed(Action action)
    {
        if (IsOpen)
            onClose.Add(action);
        else
            action();
    }

    // ---------------------------------------------------------------- Open

    public static void Open(string sceneName)
    {
        if (IsOpen)
            return;
        busy = true;

        Scene city = SceneManager.GetActiveScene();
        SwitchCityOff(city);

        AsyncOperation load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
        if (load == null)
        {
            busy = false;
            SwitchCityOn();
            return;
        }
        load.completed += _ =>
        {
            Scene scene = SceneManager.GetSceneByName(sceneName);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                root.transform.position += Offset;
                // The scene's own sounds (cards, chips, buttons) always get a voice
                foreach (AudioSource a in root.GetComponentsInChildren<AudioSource>(true))
                    a.priority = 0;
            }
            // Its own sky and ambient light (a scene loaded on top otherwise gets the city's)
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (OverlaySceneLook look in root.GetComponentsInChildren<OverlaySceneLook>(true))
                    look.Use();
            // A scene without an EventSystem of its own uses the city's
            bool hasEvents = false;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<UnityEngine.EventSystems.EventSystem>(true) != null) { hasEvents = true; break; }
            if (!hasEvents)
                foreach (Behaviour b in switchedOff)
                    if (b is UnityEngine.EventSystems.EventSystem && b != null) b.enabled = true;
            openScene = sceneName;
            busy = false;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        };
    }

    private static void SwitchCityOff(Scene city)
    {
        switchedOff.Clear();

        // Silence the city while you're inside. In single player it's unloaded, but online all of its
        // sounds (traffic engines, enemies, teammates) kept playing out of earshot and used up the
        // limited voices, so the scene's quiet sounds (blackjack cards, upgrade buttons) got dropped.
        pausedAudio.Clear();
        foreach (AudioSource a in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (a != null && a.isPlaying)
            {
                a.Pause();
                pausedAudio.Add(a);
            }
        }

        foreach (GameObject root in city.GetRootGameObjects())
        {
            foreach (Behaviour b in root.GetComponentsInChildren<Behaviour>(true))
            {
                if (b == null || !b.enabled || !ShouldSwitchOff(b))
                    continue;
                b.enabled = false;
                switchedOff.Add(b);
            }
        }
    }

    private static bool ShouldSwitchOff(Behaviour b)
    {
        // the city's EventSystem too: the scene brings its own, and two at once warned every frame
        if (b is Camera || b is AudioListener || b is Canvas || b is Light || b is UnityEngine.EventSystems.EventSystem)
            return true;
        Type t = b.GetType();
        foreach (Type control in ControlTypes)
            if (control.IsAssignableFrom(t))
                return true;
        return false;
    }

    // ---------------------------------------------------------------- Close

    /// <summary>The open scene asked to go back to the city. Returns false if nothing was open.</summary>
    public static bool TryClose()
    {
        if (openScene == null || busy)
            return openScene != null || busy;

        busy = true;
        GameSave.Save();
        AsyncOperation unload = SceneManager.UnloadSceneAsync(openScene);
        openScene = null;
        if (unload == null)
        {
            Finish();
            return true;
        }
        unload.completed += _ => Finish();
        return true;
    }

    private static void Finish()
    {
        busy = false;
        OverlaySceneLook.RestoreCity();
        SwitchCityOn();
        ReloadFromSave();

        // Back to normal play (first person, mouse captured)
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Action[] queued = onClose.ToArray();
        onClose.Clear();
        foreach (Action a in queued)
            a();
    }

    private static void SwitchCityOn()
    {
        foreach (Behaviour b in switchedOff)
            if (b != null)
                b.enabled = true;
        switchedOff.Clear();
        foreach (AudioSource a in pausedAudio)
            if (a != null)
                a.UnPause();
        pausedAudio.Clear();
    }

    // The scene had its own copies of the save (money, upgrades...) and may have changed it
    private static void ReloadFromSave()
    {
        Scene city = SceneManager.GetActiveScene();
        foreach (GameObject root in city.GetRootGameObjects())
        {
            foreach (PlayerData d in root.GetComponentsInChildren<PlayerData>(true))
            {
                LocalPlayer.Register(d);
                d.ReloadFromSave();
            }
            foreach (PlayerStats s in root.GetComponentsInChildren<PlayerStats>(true))
            {
                LocalPlayer.Register(s);
                s.ReloadUpgrades();
            }
            foreach (FPShooting f in root.GetComponentsInChildren<FPShooting>(true))
                f.ReloadUpgrades();
            foreach (GunCamos c in root.GetComponentsInChildren<GunCamos>(true))
                c.Apply();
            foreach (CarBodies c in root.GetComponentsInChildren<CarBodies>(true))
                c.ApplySelected();
        }
    }

    /// <summary>Left the session: forget any open scene (the menu load replaces everything).</summary>
    public static void Reset()
    {
        openScene = null;
        busy = false;
        OverlaySceneLook.RestoreCity();
        switchedOff.Clear();
        pausedAudio.Clear();
        onClose.Clear();
    }
}
