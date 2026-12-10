using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The pause menu's look, built in code to match the HUD, the shops and the skill tree. PauseMenu
/// still does the pausing (time, cursor, controls); this is what you see: PAUSED with a gold stripe,
/// a column of buttons that slide in one after another, and an "ON DUTY" card on the right with
/// your level, credits, station and the district you're standing in (with its Heat).
///
/// Up/Down (or the stick) and Enter (or A) work too. Settings opens the full settings screen.
/// Quit asks once more before closing the game.
/// </summary>
public class PauseScreen : MonoBehaviour
{
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.88f);
    private static readonly Color RowFocus = new Color(0.10f, 0.14f, 0.22f, 0.95f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Poor = new Color(1f, 0.4f, 0.35f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.5f);

    private const float RowWidth = 520f;
    private const float RowHeight = 74f;
    private const float RowStep = 86f;

    private class Row
    {
        public string label, key;
        public Color color;
        public Action act;
        public RectTransform slide;
        public Image bg, stripe;
        public Outline outline;
        public CanvasGroup fade;
        public TextMeshProUGUI text, keyText;
        public float nudge;
    }

    private PauseMenu menu;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform root, titleBlock, card;
    private readonly List<Row> rows = new List<Row>();
    private int focus;
    private int hovered = -1;
    private float shownFor;
    private int navDir;
    private float navHold;
    private float quitArmed; // seconds left to click Quit again
    private Row quitRow, menuRow;
    private AudioSource audioSource;

    private TextMeshProUGUI subtitle, levelText, xpText, creditsText, stationText, districtName, districtHeat, crimesText, officersText;
    private Image xpBar, heatBar, districtStripe;

    public static PauseScreen Create(PauseMenu menu)
    {
        var go = new GameObject("PauseScreen");
        PauseScreen screen = go.AddComponent<PauseScreen>();
        screen.menu = menu;
        screen.Build();
        screen.canvas.gameObject.SetActive(false);
        return screen;
    }

    public bool IsShown => canvas != null && canvas.gameObject.activeSelf;

    public void Show()
    {
        if (canvas == null)
            return;
        canvas.gameObject.SetActive(true);
        shownFor = 0f;
        focus = 0;
        hovered = -1;
        quitArmed = 0f;
        navDir = 0;
        foreach (Row r in rows)
        {
            r.nudge = 0f;
            r.fade.alpha = 0f;
        }
        Refresh();
        Play(MultiplayerUIStyle.Current.resultsTick, 0.5f);
    }

    public void Hide()
    {
        if (canvas != null)
            canvas.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }

    // ---------------------------------------------------------------- Build

    private void Build()
    {
        RuntimeUI.EnsureEventSystem();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.ignoreListenerPause = true;

        // Under the settings screen (960), over the HUD
        canvas = RuntimeUI.CreateOverlayCanvas("PauseCanvas", 900);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        root = RuntimeUI.Rect("Root", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(root);

        Image backdrop = RuntimeUI.Panel("Backdrop", root, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.72f));
        RuntimeUI.Stretch(backdrop.rectTransform);

        // PAUSED, top left
        titleBlock = RuntimeUI.Rect("Title", root, new Vector2(0f, 1f), new Vector2(420f, -200f), new Vector2(600f, 140f));
        RuntimeUI.Panel("Stripe", titleBlock, new Vector2(0f, 0.5f), new Vector2(33f, 0f), new Vector2(6f, 120f), Gold).raycastTarget = false;
        TextMeshProUGUI title = RuntimeUI.Text("Paused", titleBlock, "PAUSED", 84, new Vector2(0.5f, 0.5f), new Vector2(30f, 18f), new Vector2(540f, 100f), TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        subtitle = RuntimeUI.Text("Sub", titleBlock, "", 24, new Vector2(0.5f, 0.5f), new Vector2(30f, -44f), new Vector2(540f, 34f), TextAlignmentOptions.Left);
        subtitle.color = Dim;

        AddRow("RESUME", "ESC", Gold, () => menu.Resume());
        AddRow("SETTINGS", "", new Color(0.30f, 0.62f, 1f), OpenSettings);
        menuRow = AddRow("MAIN MENU", "", new Color(0.55f, 0.65f, 1f), () => menu.MainMenu());
        quitRow = AddRow("QUIT GAME", "", Poor, Quit);

        BuildCard();

        TextMeshProUGUI hint = RuntimeUI.Text("Hint", root, "UP/DOWN  choose     ENTER  select     ESC  resume", 20,
            new Vector2(0f, 0f), new Vector2(420f, 50f), new Vector2(600f, 30f), TextAlignmentOptions.Left);
        hint.color = new Color(1f, 1f, 1f, 0.4f);
    }

    private Row AddRow(string label, string key, Color color, Action act)
    {
        int index = rows.Count;
        var row = new Row { label = label, key = key, color = color, act = act };
        RectTransform holder = RuntimeUI.Rect("Row " + label, root, new Vector2(0f, 1f), new Vector2(420f + 30f, -360f - index * RowStep), new Vector2(RowWidth, RowHeight));

        row.slide = RuntimeUI.Rect("Slide", holder, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(RowWidth, RowHeight));
        row.bg = row.slide.gameObject.AddComponent<Image>();
        row.bg.color = RowColor;
        row.outline = row.slide.gameObject.AddComponent<Outline>();
        row.outline.effectDistance = new Vector2(2f, -2f);
        row.outline.enabled = false;
        row.fade = row.slide.gameObject.AddComponent<CanvasGroup>();

        row.stripe = RuntimeUI.Panel("Stripe", row.slide, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, RowHeight), color);
        row.stripe.raycastTarget = false;
        row.text = RuntimeUI.Text("Label", row.slide, label, 34, new Vector2(0f, 0.5f), new Vector2(230f, 0f), new Vector2(400f, 50f), TextAlignmentOptions.Left);
        row.text.fontStyle = FontStyles.Bold;
        row.keyText = RuntimeUI.Text("Key", row.slide, key, 20, new Vector2(1f, 0.5f), new Vector2(-70f, 0f), new Vector2(110f, 34f), TextAlignmentOptions.Right);
        row.keyText.color = Dim;

        TechShopRow ev = row.slide.gameObject.AddComponent<TechShopRow>();
        ev.enter = () => { if (hovered != index) Play(MultiplayerUIStyle.Current.resultsTick, 0.3f); hovered = index; focus = index; };
        ev.exit = () => { if (hovered == index) hovered = -1; };
        ev.click = () => Activate(index);

        rows.Add(row);
        return row;
    }

    private void BuildCard()
    {
        Image panel = RuntimeUI.Panel("OnDuty", root, new Vector2(1f, 0.5f), new Vector2(-400f, 20f), new Vector2(560f, 560f), RuntimeUI.PanelColor);
        card = panel.rectTransform;
        RuntimeUI.Panel("Stripe", card, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 560f), Gold).raycastTarget = false;

        TextMeshProUGUI head = RuntimeUI.Text("Head", card, "ON DUTY", 26, new Vector2(0f, 1f), new Vector2(290f, -40f), new Vector2(500f, 36f), TextAlignmentOptions.Left);
        head.fontStyle = FontStyles.Bold;
        head.color = Gold;

        levelText = Line("Level", -96f, 40);
        levelText.fontStyle = FontStyles.Bold;
        xpBar = Bar(-136f, Gold);
        xpText = Line("XP", -160f, 20);
        xpText.color = Dim;

        creditsText = Line("Credits", -210f, 32);
        creditsText.color = Gold;
        stationText = Line("Station", -254f, 24);

        // The district you're in
        districtStripe = RuntimeUI.Panel("DistrictStripe", card, new Vector2(0f, 1f), new Vector2(40f, -340f), new Vector2(4f, 76f), Color.white);
        districtStripe.raycastTarget = false;
        districtName = RuntimeUI.Text("District", card, "", 32, new Vector2(0f, 1f), new Vector2(300f, -322f), new Vector2(480f, 40f), TextAlignmentOptions.Left);
        districtName.fontStyle = FontStyles.Bold;
        districtHeat = RuntimeUI.Text("Heat", card, "", 20, new Vector2(0f, 1f), new Vector2(300f, -356f), new Vector2(480f, 30f), TextAlignmentOptions.Left);
        heatBar = Bar(-384f, Poor, 60f);

        crimesText = Line("Crimes", -440f, 24);
        officersText = Line("Officers", -478f, 24);
    }

    private TextMeshProUGUI Line(string name, float y, float size)
    {
        TextMeshProUGUI t = RuntimeUI.Text(name, card, "", size, new Vector2(0f, 1f), new Vector2(290f, y), new Vector2(500f, size + 12f), TextAlignmentOptions.Left);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    private Image Bar(float y, Color color, float x = 40f)
    {
        float width = 520f - x;
        Image back = RuntimeUI.Panel("BarBack", card, new Vector2(0f, 1f), new Vector2(x + width * 0.5f, y), new Vector2(width, 8f), new Color(1f, 1f, 1f, 0.1f));
        back.raycastTarget = false;
        Image fill = RuntimeUI.Panel("Bar", back.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 8f), color);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        fill.raycastTarget = false;
        return fill;
    }

    private static void SetBar(Image bar, float t)
    {
        float width = ((RectTransform)bar.transform.parent).sizeDelta.x;
        bar.rectTransform.sizeDelta = new Vector2(width * Mathf.Clamp01(t), 8f);
    }

    // ---------------------------------------------------------------- Use

    private void Activate(int index)
    {
        if (index < 0 || index >= rows.Count)
            return;
        focus = index;
        Play(MultiplayerUIStyle.Current.resultsTick, 0.8f);
        rows[index].act?.Invoke();
    }

    private void OpenSettings()
    {
        OptionsMenuManager options = menu.PrepareOptions();
        SettingsScreen.Open(options);
    }

    private void Quit()
    {
        if (quitArmed > 0f)
        {
            menu.Quit();
            return;
        }
        quitArmed = 3f;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip, volume);
    }

    // ---------------------------------------------------------------- Every frame

    private void Update()
    {
        if (!IsShown)
            return;
        float dt = Time.unscaledDeltaTime;
        shownFor += dt;
        group.alpha = Mathf.Clamp01(shownFor / 0.18f);

        // The settings screen sits on top and takes the keys
        if (!SettingsScreen.IsOpen)
            HandleInput(dt);

        if (quitArmed > 0f)
            quitArmed -= dt;
        quitRow.text.text = quitArmed > 0f ? "CLICK AGAIN TO QUIT" : "QUIT GAME";
        menuRow.text.text = MultiplayerSession.IsOnline ? "LEAVE ROOM" : "MAIN MENU";

        // PAUSED slides down a touch, the rows slide in from the left one after another
        float tt = Ease(shownFor / 0.3f);
        titleBlock.anchoredPosition = new Vector2(420f, -200f + 30f * (1f - tt));
        card.anchoredPosition = new Vector2(-400f + 80f * (1f - Ease((shownFor - 0.1f) / 0.35f)), 20f);
        card.GetComponent<Image>().color = RuntimeUI.PanelColor * new Color(1f, 1f, 1f, Ease((shownFor - 0.1f) / 0.35f));

        for (int i = 0; i < rows.Count; i++)
        {
            Row r = rows[i];
            float enter = Ease((shownFor - 0.05f - 0.06f * i) / 0.3f);
            bool lit = i == focus;
            r.nudge = Mathf.Lerp(r.nudge, lit ? 18f : 0f, 1f - Mathf.Exp(-16f * dt));
            r.slide.anchoredPosition = new Vector2(Mathf.Lerp(-80f, 0f, enter) + r.nudge, 0f);
            r.fade.alpha = enter;
            r.bg.color = Color.Lerp(r.bg.color, lit ? RowFocus : RowColor, 1f - Mathf.Exp(-14f * dt));
            r.outline.enabled = lit;
            r.outline.effectColor = new Color(r.color.r, r.color.g, r.color.b, 0.9f);
            r.stripe.rectTransform.sizeDelta = new Vector2(lit ? 10f : 6f, RowHeight);
        }

        if (Time.frameCount % 15 == 0)
            Refresh();
    }

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - (1f - t) * (1f - t) * (1f - t);
    }

    private void HandleInput(float dt)
    {
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space) || GameInput.ConfirmPressed)
        {
            Activate(focus);
            return;
        }

        int dir = 0;
        if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W) || GameInput.MoveZ > 0.5f) dir = -1;
        else if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) || GameInput.MoveZ < -0.5f) dir = 1;
        if (dir != navDir)
        {
            navDir = dir;
            navHold = 0f;
            if (dir != 0) Move(dir);
        }
        else if (dir != 0)
        {
            navHold += dt;
            if (navHold > 0.4f)
            {
                navHold -= 0.12f;
                Move(dir);
            }
        }
    }

    private void Move(int dir)
    {
        int next = Mathf.Clamp(focus + dir, 0, rows.Count - 1);
        if (next != focus)
            Play(MultiplayerUIStyle.Current.resultsTick, 0.35f);
        focus = next;
    }

    private void Refresh()
    {
        subtitle.text = MultiplayerSession.IsOnline ? "ONLINE  /  THE CITY KEEPS RUNNING" : "SHIFT ON HOLD";

        PlayerData data = LocalPlayer.Data;
        if (data != null)
        {
            levelText.text = "LEVEL " + data.level;
            SetBar(xpBar, data.xpToNextLevel > 0 ? data.xp / (float)data.xpToNextLevel : 0f);
            xpText.text = data.xp.ToString("N0") + " / " + data.xpToNextLevel.ToString("N0") + " XP";
            creditsText.text = "$" + data.credits.ToString("N0");
        }
        else
        {
            levelText.text = "";
            xpText.text = "";
            creditsText.text = "";
            SetBar(xpBar, 0f);
        }

        int level = Station.Level;
        stationText.text = "STATION  " + Station.Names[Mathf.Clamp(level, 1, Station.Names.Length - 1)].ToUpperInvariant() + "  (LVL " + level + ")";

        if (LocalPlayer.Transform != null)
        {
            int d = Districts.Of(LocalPlayer.Transform.position);
            Color c = Districts.Colors[d];
            districtStripe.color = c;
            districtName.text = Districts.Names[d].ToUpperInvariant();
            districtName.color = c;
            if (!Districts.IsUnlocked(d))
            {
                districtHeat.text = "LOCKED  /  " + Districts.UnlockRequirement(d);
                SetBar(heatBar, 0f);
            }
            else if (Districts.IsCleanedUp(d))
            {
                districtHeat.text = "CLEANED UP  /  HEAT " + Mathf.RoundToInt(Districts.Heat(d));
                heatBar.color = StationScreen.HeatColor(Districts.Heat(d));
                SetBar(heatBar, Districts.Heat(d) / 100f);
            }
            else
            {
                districtHeat.text = Districts.Themes[d].ToUpperInvariant() + "  /  HEAT " + Mathf.RoundToInt(Districts.Heat(d));
                heatBar.color = StationScreen.HeatColor(Districts.Heat(d));
                SetBar(heatBar, Districts.Heat(d) / 100f);
            }
        }

        int crimes = CrimeSpawner.Instance != null ? CrimeSpawner.Instance.ActiveCrimes() : 0;
        crimesText.text = crimes == 0 ? "No open crimes" : crimes == 1 ? "1 open crime" : crimes + " open crimes";
        int hired = PoliceBots.HiredCount;
        officersText.text = hired == 0 ? "No officers hired" : hired + (hired == 1 ? " officer" : " officers") + " on the payroll";
    }
}
