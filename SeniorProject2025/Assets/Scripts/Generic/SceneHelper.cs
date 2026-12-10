using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneHelper
{
    /// <summary>Saves, then loads the scene. Returns false if it was blocked (online co-op).</summary>
    public static bool SaveAndLoadScene(string sceneName)
    {
        // Shops, the upgrade store and casino games open on top of the city instead of replacing it:
        // online always (the city is shared), and in single player too (no loading screens)
        if (MultiplayerSession.IsOnline || OnlineOverlay.InSinglePlayerCity)
        {
            if (sceneName == MultiplayerSession.GameScene)
                return OnlineOverlay.TryClose();
            if (OnlineOverlay.IsOverlayScene(sceneName))
            {
                if (!MultiplayerSession.IsOnline)
                    SaveForOverlay();
                OnlineOverlay.Open(sceneName);
                return false; // so the "press E" trigger works again when you come back
            }
        }

        if (MultiplayerSession.BlockSceneLoadIfOnline(sceneName))
            return false;

        // Save player and car position
        PlayerData data = LocalPlayer.Data;
        if (data != null)
        {
            data.SavePlayerPosition();
            data.SaveCarPosition();
        }

        // Save time of day
        LightingManager lighting = GameObject.FindFirstObjectByType<LightingManager>();
        if (lighting != null)
        {
            GameSave.SetFloat("TimeOfDay", lighting.GetCurrentTimeOfDay());
        }

        GameSave.Save();

        LoadingScreenManager.Load(sceneName);
        return true;
    }

    // The shop/casino scene reads money, level and upgrades from the save when it opens
    private static void SaveForOverlay()
    {
        PlayerData data = LocalPlayer.Data;
        if (data != null)
        {
            data.SavePlayerPosition();
            data.SaveCarPosition();
        }
        GameSave.Save();
    }
}


