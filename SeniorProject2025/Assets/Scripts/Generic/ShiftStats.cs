using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// This shift's numbers (since you last came in from the main menu): crimes, arrests, kills,
/// headshots, accuracy, credits and XP earned. Shown as a "THIS SHIFT" card on the left of the
/// pause menu.
/// </summary>
public static class ShiftStats
{
    public static int ShotsFired, ShotsHit, Headshots, Kills, Civilians, Crimes, Arrests, Credits, XP;
    private static float startTime;
    /// <summary>When you last killed an enemy (unscaled time), for the last-enemy slow motion.</summary>
    public static float LastKillTime = -100f;

    public static float Accuracy => ShotsFired > 0 ? (float)ShotsHit / ShotsFired : 0f;

    public static void Reset()
    {
        ShotsFired = ShotsHit = Headshots = Kills = Civilians = Crimes = Arrests = Credits = XP = 0;
        startTime = Time.unscaledTime;
    }

    public static string Summary()
    {
        int minutes = Mathf.FloorToInt((Time.unscaledTime - startTime) / 60f);
        string s =
            Line("On duty", minutes < 60 ? minutes + " min" : (minutes / 60) + "h " + (minutes % 60) + "m") +
            Line("Crimes stopped", Crimes.ToString()) +
            Line("Arrests", Arrests.ToString()) +
            Line("Kills", Kills.ToString()) +
            Line("Headshots", Headshots.ToString()) +
            Line("Accuracy", ShotsFired > 0 ? Mathf.RoundToInt(Accuracy * 100f) + "%" : "-") +
            Line("Credits earned", "$" + Credits.ToString("N0")) +
            Line("XP earned", XP.ToString("N0"));
        if (Civilians > 0)
            s += Line("<color=#FF6060>Civilians hit</color>", "<color=#FF6060>" + Civilians + "</color>");
        return s;
    }

    private static string Line(string label, string value) =>
        label + "<pos=68%><b>" + value + "</b>\n";

    // ---------------------------------------------------------------- Pause card

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        Reset();
        SceneManager.sceneLoaded += (scene, mode) =>
        {
            if (scene.name == MultiplayerSession.MenuScene)
                Reset();
        };
        GameObject go = new GameObject("ShiftReport");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<ShiftReportCard>();
    }
}

public class ShiftReportCard : MonoBehaviour
{
    private Canvas canvas;
    private TextMeshProUGUI body, rank;
    private CanvasGroup group;
    private float shownFor;

    private void Build()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("ShiftReportCanvas", 940);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = true; // for the CAREER button

        // In the gap between the pause buttons (left) and the ON DUTY card (right); on the left it covered the buttons
        Image bg = RuntimeUI.Panel("Card", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(30f, 90f),
            new Vector2(380f, 430f), RuntimeUI.PanelColor);
        RuntimeUI.Text("Title", bg.transform, "THIS SHIFT", 34, new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(340f, 50f));
        body = RuntimeUI.Text("Stats", bg.transform, "", 24, new Vector2(0.5f, 1f), new Vector2(0f, -232f), new Vector2(330f, 330f),
            TextAlignmentOptions.TopLeft);

        // Rank and perks, in a second card underneath
        Image rankBg = RuntimeUI.Panel("RankCard", bg.transform, new Vector2(0.5f, 0f), new Vector2(0f, -12f),
            new Vector2(380f, 170f), RuntimeUI.PanelColor);
        rankBg.rectTransform.pivot = new Vector2(0.5f, 1f);
        rank = RuntimeUI.Text("Rank", rankBg.transform, "", 28, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(340f, 150f));

        // Every rank, perk and level unlock
        Button career = RuntimeUI.Button("Career", rankBg.transform, "CAREER: RANKS & UNLOCKS", new Vector2(0.5f, 0f), new Vector2(0f, -38f),
            new Vector2(380f, 56f), ProgressScreen.Open);
        career.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
        ButtonJuice.Add(career);
        rank.richText = true;
        body.richText = true;
    }

    private void Update()
    {
        PauseMenu pause = PauseMenu.Current;
        bool show = pause != null && pause.IsPaused && pause.pauseButtonsGroup != null && pause.pauseButtonsGroup.activeInHierarchy
                    && !SettingsScreen.BlocksEscape && !OnlineOverlay.IsOpen && !ProgressScreen.IsOpen;
        if (show && canvas == null)
            Build();
        if (canvas == null)
            return;
        if (show != canvas.gameObject.activeSelf)
        {
            canvas.gameObject.SetActive(show);
            shownFor = 0f;
        }
        if (!show)
            return;

        // Slides in a little from the left
        shownFor += Time.unscaledDeltaTime;
        float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.35f), 3f);
        group.alpha = k;
        RectTransform card = (RectTransform)canvas.transform.Find("Card");
        card.anchoredPosition = new Vector2(Mathf.Lerp(-60f, 30f, k), 90f);
        body.text = ShiftStats.Summary();
        rank.text = Ranks.Summary();
    }
}
