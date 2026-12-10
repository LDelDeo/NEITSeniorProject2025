using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The big map's extras, in the HUD style.
///
/// The district names on the map itself are the scene's own MapNames labels (not added here, or
/// they show twice).
///
/// On screen, down the left while the map is open (under the HUD's CITY MAP card): a DISTRICTS card listing the four districts
/// (name, what kind of place it is, a Heat bar, and its status) and a key for the tint colours.
/// </summary>
public class MapOverlay : MonoBehaviour
{
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.5f);
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.88f);


    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform card;
    private readonly TextMeshProUGUI[] rowStatus = new TextMeshProUGUI[Districts.Count];
    private readonly Image[] rowBars = new Image[Districts.Count];
    private readonly Image[] rowStripes = new Image[Districts.Count];
    private TextMeshProUGUI hereText;

    private bool shown;
    private float shownFor;
    private float timer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name == MultiplayerSession.GameScene && FindFirstObjectByType<MapOverlay>() == null)
            new GameObject("MapOverlay").AddComponent<MapOverlay>();
    }

    private void Start()
    {
        BuildCard();
        canvas.gameObject.SetActive(false);
        Refresh();
    }

    // ---------------------------------------------------------------- On screen

    private void BuildCard()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("MapCanvas", 60);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;

        const float rowH = 84f, rowStep = 92f;
        float height = 150f + Districts.Count * rowStep + 170f;
        Image panel = RuntimeUI.Panel("Districts", canvas.transform, new Vector2(0f, 0.5f), new Vector2(250f, 0f), new Vector2(440f, height), RuntimeUI.PanelColor);
        card = panel.rectTransform;
        RuntimeUI.Panel("Stripe", card, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, height), Gold).raycastTarget = false;

        TextMeshProUGUI head = RuntimeUI.Text("Head", card, "DISTRICTS", 36, new Vector2(0f, 1f), new Vector2(220f, -44f), new Vector2(380f, 44f), TextAlignmentOptions.Left);
        head.fontStyle = FontStyles.Bold;
        hereText = RuntimeUI.Text("Here", card, "", 20, new Vector2(0f, 1f), new Vector2(220f, -82f), new Vector2(380f, 28f), TextAlignmentOptions.Left);
        hereText.color = Dim;

        for (int d = 0; d < Districts.Count; d++)
        {
            float y = -150f - d * rowStep;
            Image row = RuntimeUI.Panel("Row " + Districts.Names[d], card, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(400f, rowH), RowColor);
            row.raycastTarget = false;
            rowStripes[d] = RuntimeUI.Panel("Stripe", row.transform, new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(4f, rowH), Districts.Colors[d]);
            TextMeshProUGUI n = RuntimeUI.Text("Name", row.transform, Districts.Names[d].ToUpperInvariant(), 24, new Vector2(0f, 1f), new Vector2(110f, -22f), new Vector2(200f, 30f), TextAlignmentOptions.Left);
            n.fontStyle = FontStyles.Bold;
            n.color = Districts.Colors[d];
            TextMeshProUGUI theme = RuntimeUI.Text("Theme", row.transform, Districts.Themes[d], 16, new Vector2(0f, 1f), new Vector2(110f, -46f), new Vector2(200f, 22f), TextAlignmentOptions.Left);
            theme.color = Dim;
            rowStatus[d] = RuntimeUI.Text("Status", row.transform, "", 18, new Vector2(1f, 1f), new Vector2(-90f, -22f), new Vector2(160f, 28f), TextAlignmentOptions.Right);
            rowStatus[d].fontStyle = FontStyles.Bold;

            Image back = RuntimeUI.Panel("BarBack", row.transform, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(370f, 6f), new Color(1f, 1f, 1f, 0.1f));
            back.raycastTarget = false;
            rowBars[d] = RuntimeUI.Panel("Bar", back.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 6f), Color.white);
            rowBars[d].rectTransform.pivot = new Vector2(0f, 0.5f);
            rowBars[d].raycastTarget = false;
        }

        // Key for the tint colours
        float keyY = -150f - Districts.Count * rowStep - 10f;
        TextMeshProUGUI keyHead = RuntimeUI.Text("KeyHead", card, "MAP KEY", 18, new Vector2(0f, 1f), new Vector2(220f, keyY), new Vector2(380f, 26f), TextAlignmentOptions.Left);
        keyHead.color = Dim;
        Key("Calm (low Heat)", StationScreen.HeatColor(10f), keyY - 34f);
        Key("Busy", StationScreen.HeatColor(50f), keyY - 64f);
        Key("Hot (high Heat)", StationScreen.HeatColor(90f), keyY - 94f);
        Key("Not on your beat yet", new Color(0.25f, 0.25f, 0.3f), keyY - 124f);
    }

    private void Key(string label, Color color, float y)
    {
        Image chip = RuntimeUI.Panel("Chip", card, new Vector2(0f, 1f), new Vector2(40f, y), new Vector2(18f, 18f), color);
        chip.raycastTarget = false;
        TextMeshProUGUI t = RuntimeUI.Text("Key", card, label, 18, new Vector2(0f, 1f), new Vector2(230f, y), new Vector2(340f, 26f), TextAlignmentOptions.Left);
        t.color = new Color(1f, 1f, 1f, 0.8f);
    }

    // ---------------------------------------------------------------- Every frame

    private void Update()
    {
        PlayerMap map = LocalPlayer.Map;
        bool open = map != null && map.isMapOpen && !PauseMenu.IsPausedNow;
        if (open != shown)
        {
            shown = open;
            canvas.gameObject.SetActive(open);
            shownFor = 0f;
            if (open) Refresh();
        }
        if (!shown)
            return;

        shownFor += Time.unscaledDeltaTime;
        float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.25f), 3f);
        group.alpha = e;
        card.anchoredPosition = new Vector2(250f - 60f * (1f - e), 0f);

        if ((timer -= Time.unscaledDeltaTime) <= 0f)
        {
            timer = 0.5f;
            Refresh();
        }
    }

    private void Refresh()
    {
        for (int d = 0; d < Districts.Count; d++)
        {
            float heat = Districts.Heat(d);
            bool unlocked = Districts.IsUnlocked(d);
            bool clean = unlocked && Districts.IsCleanedUp(d);
            Color heatColor = StationScreen.HeatColor(heat);
            string status = !unlocked ? "LOCKED" : clean ? "CLEANED UP" : "HEAT " + Mathf.RoundToInt(heat);

            if (rowStatus[d] != null)
            {
                rowStatus[d].text = status;
                rowStatus[d].color = unlocked ? heatColor : new Color(1f, 1f, 1f, 0.4f);
                rowBars[d].color = heatColor;
                rowBars[d].rectTransform.sizeDelta = new Vector2(370f * (unlocked ? Mathf.Clamp01(heat / 100f) : 0f), 6f);
                rowStripes[d].color = unlocked ? Districts.Colors[d] : new Color(0.3f, 0.3f, 0.35f);
            }
        }

        if (hereText != null)
            hereText.text = LocalPlayer.Transform != null
                ? "You're in " + Districts.Names[Districts.Of(LocalPlayer.Transform.position)]
                : "";
    }
}
