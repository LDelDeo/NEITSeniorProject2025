using UnityEngine;
using TMPro;

public class FPSDisplay : MonoBehaviour
{
    public TMP_Text fpsDisplayText;
    private float deltaTime = 0.0f;

    // Updating the text every frame allocates a new string each time; a few times a second is plenty
    private const float RefreshInterval = 0.25f;
    private float refreshTimer;

    void Update()
    {
        // Settings > Display > Show FPS Counter
        bool show = GameSettings.On(GameSettings.ShowFps);
        if (fpsDisplayText.enabled != show)
            fpsDisplayText.enabled = show;
        if (!show)
            return;

        deltaTime += (Time.unscaledDeltaTime - deltaTime) * 0.1f;

        refreshTimer -= Time.unscaledDeltaTime;
        if (refreshTimer > 0f)
            return;
        refreshTimer = RefreshInterval;

        float fps = 1.0f / deltaTime;
        fpsDisplayText.text = "FPS " + Mathf.CeilToInt(fps);
    }
}
