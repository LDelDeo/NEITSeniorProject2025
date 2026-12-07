using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneHelper
{
    /// <summary>Saves, then loads the scene. Returns false if it was blocked (online co-op).</summary>
    public static bool SaveAndLoadScene(string sceneName)
    {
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
            PlayerPrefs.SetFloat("TimeOfDay", lighting.GetCurrentTimeOfDay());
        }

        PlayerPrefs.Save();

        // Load new scene with fallback
        if (LoadingScreenManager.Instance != null)
        {
            LoadingScreenManager.Instance.LoadSceneWithLoadingScreen(sceneName);
        }
        else
        {
            Debug.LogWarning("LoadingScreenManager.Instance is null. Falling back to SceneManager.LoadScene.");
            SceneManager.LoadScene(sceneName);
        }
        return true;
    }
}


