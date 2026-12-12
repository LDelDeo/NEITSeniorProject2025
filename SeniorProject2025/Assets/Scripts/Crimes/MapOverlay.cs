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
        float height = 150f + Districts.Count * rowStep + 200f;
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
        Key("Cleaned Up", StationScreen.DistrictColorCleaned, keyY - 34f);
        Key("Calm (low Heat)", StationScreen.HeatColor(10f), keyY - 64f);
        Key("Busy", StationScreen.HeatColor(50f), keyY - 94f);
        Key("Hot (high Heat)", StationScreen.HeatColor(90f), keyY - 124f);
        Key("Not on your beat yet", new Color(0.25f, 0.25f, 0.3f), keyY - 154f);
    }

    private void Key(string label, Color color, float y)
    {
        Image chip = RuntimeUI.Panel("Chip", card, new Vector2(0f, 1f), new Vector2(40f, y), new Vector2(18f, 18f), color);
        chip.raycastTarget = false;
        TextMeshProUGUI t = RuntimeUI.Text("Key", card, label, 18, new Vector2(0f, 1f), new Vector2(230f, y), new Vector2(340f, 26f), TextAlignmentOptions.Left);
        t.color = new Color(1f, 1f, 1f, 0.8f);
    }


    // ---------------------------------------------------------------- KEY (right side)
    // The scene's own KEY panel (KeyBG) is replaced by a card in the same style as DISTRICTS: one row
    // per entry with the same icon and label

    private RectTransform keyCard;
    private bool keyBuilt;

    private void BuildKeyCard()
    {
        keyBuilt = true;
        PlayerMap map = LocalPlayer.Map;
        if (map == null) return;
        // The scene's key is a world-space object ("Key") the map camera draws: a 3D label per entry
        // with its sprite icon(s) as children
        Transform keyRoot = null;
        foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
            if (t.name == "Key" && t.gameObject.scene.IsValid() && t.Find("KeyBG") != null) { keyRoot = t; break; }
        if (keyRoot == null) return;

        var entries = new System.Collections.Generic.List<(string label, SpriteRenderer icon, float y)>();
        foreach (Transform child in keyRoot)
        {
            if (child.name == "KeyBG") continue;
            TMP_Text label = child.GetComponent<TMP_Text>();
            if (label == null) continue;
            SpriteRenderer icon = null;
            foreach (SpriteRenderer sr in child.GetComponentsInChildren<SpriteRenderer>(true))
                if (sr.sprite != null) icon = sr; // the last one is the icon on top (the garage over its sign)
            string text = System.Text.RegularExpressions.Regex.Replace(label.text, @"\s+", " ").Trim().ToUpperInvariant();
            entries.Add((text, icon, child.position.z));
        }
        if (entries.Count == 0) return;
        entries.Sort((a, b) => b.y.CompareTo(a.y)); // top of the map first
        keyRoot.gameObject.SetActive(false);

        const float rowH = 56f, rowStep = 62f;
        float height = 96f + entries.Count * rowStep + 10f;
        Image panel = RuntimeUI.Panel("Key", canvas.transform, new Vector2(1f, 0.5f), new Vector2(-180f, 0f), new Vector2(300f, height), RuntimeUI.PanelColor);
        keyCard = panel.rectTransform;
        RuntimeUI.Panel("Stripe", keyCard, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, height), Gold).raycastTarget = false;
        TextMeshProUGUI head = RuntimeUI.Text("Head", keyCard, "KEY", 36, new Vector2(0f, 1f), new Vector2(160f, -44f), new Vector2(260f, 44f), TextAlignmentOptions.Left);
        head.fontStyle = FontStyles.Bold;

        for (int i = 0; i < entries.Count; i++)
        {
            float y = -96f - i * rowStep - rowH / 2f + 4f;
            Image row = RuntimeUI.Panel("Row " + entries[i].label, keyCard, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(264f, rowH), RowColor);
            row.raycastTarget = false;
            RuntimeUI.Panel("Stripe", row.transform, new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(4f, rowH), new Color(1f, 1f, 1f, 0.25f)).raycastTarget = false;
            if (entries[i].icon != null)
            {
                // A light chip behind it, so dark icons (the car, the garage) still read on the dark row
                RuntimeUI.Panel("Chip", row.transform, new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(46f, 46f), new Color(0.86f, 0.88f, 0.92f, 0.95f)).raycastTarget = false;
                Image icon = RuntimeUI.Panel("Icon", row.transform, new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(42f, 42f), entries[i].icon.color);
                icon.sprite = entries[i].icon.sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }
            TextMeshProUGUI n = RuntimeUI.Text("Label", row.transform, entries[i].label, 20, new Vector2(0f, 0.5f), new Vector2(172f, 0f), new Vector2(180f, rowH), TextAlignmentOptions.Left);
            n.fontStyle = FontStyles.Bold;
            n.textWrappingMode = TextWrappingModes.NoWrap;
            n.enableAutoSizing = true;
            n.fontSizeMin = 13f;
            n.fontSizeMax = 20f;
        }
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
            if (open && !keyBuilt) BuildKeyCard();
            if (open) Refresh();
        }
        if (!shown)
            return;

        shownFor += Time.unscaledDeltaTime;
        float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.25f), 3f);
        group.alpha = e;
        card.anchoredPosition = new Vector2(250f - 60f * (1f - e), 0f);
        if (keyCard != null) keyCard.anchoredPosition = new Vector2(-180f + 60f * (1f - e), 0f);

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
            Color heatColor = StationScreen.DistrictColor(d);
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
