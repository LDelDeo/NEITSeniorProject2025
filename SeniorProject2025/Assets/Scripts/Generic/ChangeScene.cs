using UnityEngine;
using UnityEngine.SceneManagement;

public class ChangeScene : MonoBehaviour
{
    [Header("Fields")]
    public string key = "space";
    public string sceneName;

    private KeyCode parsedKey;
    private bool isLoading;

    void Start()
    {
        if (!System.Enum.TryParse(key, true, out parsedKey))
            Debug.LogError($"Invalid key name: '{key}'. Please use a valid KeyCode name.");
    }

    void Update()
    {
        if (isLoading || !Input.GetKeyDown(parsedKey))
            return;

        // Only load once, even if the key is pressed again during the fade
        isLoading = true;
        string target = string.IsNullOrEmpty(sceneName) ? "MainScene" : sceneName;

        if (LoadingScreenManager.Instance != null)
            LoadingScreenManager.Instance.LoadSceneWithLoadingScreen(target);
        else
            SceneManager.LoadScene(target);
    }
}
