using TMPro;
using UnityEngine;

/// <summary>A short message at the top of the screen, e.g. "Not available in online co-op yet".</summary>
public class MultiplayerToast : MonoBehaviour
{
    private const float ShowSeconds = 3f;
    private const float FadeSeconds = 0.4f;

    private static MultiplayerToast instance;

    private CanvasGroup group;
    private TextMeshProUGUI label;
    private float timer;

    public static void Show(string message)
    {
        if (instance == null)
            Create();

        instance.label.text = message;
        instance.timer = ShowSeconds;
        instance.group.alpha = 1f;
        instance.gameObject.SetActive(true);
    }

    private static void Create()
    {
        Canvas canvas = RuntimeUI.CreateOverlayCanvas("MultiplayerToast", 200);
        // Placed below the compass, the event pill and the chase's BUSTED meter, so it covers none of them
        DontDestroyOnLoad(canvas.gameObject);
        instance = canvas.gameObject.AddComponent<MultiplayerToast>();
        instance.group = canvas.gameObject.AddComponent<CanvasGroup>();
        instance.group.blocksRaycasts = false;
        instance.group.interactable = false;

        var bg = RuntimeUI.Panel("Background", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0, -300), new Vector2(900, 80), RuntimeUI.PanelColor);
        instance.label = RuntimeUI.Text("Message", bg.transform, "", 32, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, 80));
    }

    void Update()
    {
        // Unscaled, so it still fades while paused
        timer -= Time.unscaledDeltaTime;
        group.alpha = Mathf.Clamp01(timer / FadeSeconds);
        if (timer <= 0f)
            gameObject.SetActive(false);
    }
}
