using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The PRECINCT screen (from the upgrade NPC's first page): your station's level with the upgrade
/// button, and the four districts with their Heat and what it takes to open the next one.
/// </summary>
public class StationScreen : MonoBehaviour
{
    private static StationScreen instance;
    private static int closedFrame = -1;

    public static bool IsOpen => instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf;
    public static bool BlocksEscape => IsOpen || Time.frameCount == closedFrame;

    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Blue = new Color(0.25f, 0.45f, 1f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.55f);

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform content;
    private AudioSource audioSource;
    private float shownFor;
    private int openedFrame;
    private Behaviour[] paused;

    private TextMeshProUGUI credits, stationName, stationLevel, stationPerk, nextPerk, upgradeNote;
    private Button upgrade;
    private TextMeshProUGUI upgradeLabel;
    private readonly Image[] pips = new Image[Station.MaxLevel];

    private readonly TextMeshProUGUI[] dStatus = new TextMeshProUGUI[Districts.Count];
    private readonly TextMeshProUGUI[] dHeat = new TextMeshProUGUI[Districts.Count];
    private readonly Image[] dBar = new Image[Districts.Count];
    private readonly Image[] dEdge = new Image[Districts.Count];

    public static void Open()
    {
        if (IsOpen) return;
        if (instance == null)
            instance = new GameObject("StationScreen").AddComponent<StationScreen>();
        instance.Show();
    }

    public static void Close()
    {
        if (IsOpen) instance.Hide();
    }

    private void Show()
    {
        if (canvas == null) Build();
        canvas.gameObject.SetActive(true);
        shownFor = 0f;
        openedFrame = Time.frameCount;
        paused = new Behaviour[] { LocalPlayer.Controller, LocalPlayer.Shooting };
        foreach (Behaviour b in paused)
            if (b != null) b.enabled = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Refresh();
    }

    private void Hide()
    {
        canvas.gameObject.SetActive(false);
        closedFrame = Time.frameCount;
        if (paused != null)
            foreach (Behaviour b in paused)
                if (b != null) b.enabled = true;
        paused = null;
        if (!PauseMenu.IsPausedNow)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        PlayClip(MultiplayerUIStyle.Current.resultsClose);
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip);
    }

    // ---------------------------------------------------------------- Build

    private void Build()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("StationCanvas", 200);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        RuntimeUI.EnsureEventSystem();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        Image dim = RuntimeUI.Panel("Backdrop", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.95f));
        RuntimeUI.Stretch(dim.rectTransform);
        content = RuntimeUI.Rect("Content", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(content);

        // Header
        Image bar = RuntimeUI.Panel("Header", content, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(1800f, 96f), RuntimeUI.PanelColor);
        RuntimeUI.Panel("Stripe", bar.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 96f), Gold).raycastTarget = false;
        TextMeshProUGUI title = RuntimeUI.Text("Title", bar.transform, "PRECINCT", 54, new Vector2(0f, 0.5f), new Vector2(330f, 4f), new Vector2(620f, 70f), TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        string info = MultiplayerSession.IsOnline
            ? "The host's station and districts are the squad's. Clear crimes to cool a district's Heat."
            : "Clear crimes to cool a district's Heat. A calm district and a bigger station open the next one.";
        RuntimeUI.Text("Info", bar.transform, info, 20, new Vector2(0.5f, 0.5f), new Vector2(120f, 0f), new Vector2(760f, 60f)).color = Dim;
        credits = RuntimeUI.Text("Credits", bar.transform, "", 40, new Vector2(1f, 0.5f), new Vector2(-200f, 0f), new Vector2(360f, 60f), TextAlignmentOptions.Right);
        credits.color = Gold;
        credits.fontStyle = FontStyles.Bold;

        BuildStationCard();
        for (int d = 0; d < Districts.Count; d++)
            BuildDistrictCard(d);

        Button back = RuntimeUI.Button("Back", content, "BACK", new Vector2(0f, 0f), new Vector2(190f, 64f), new Vector2(260f, 64f), Close);
        back.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
        ButtonJuice.Add(back);
        RuntimeUI.Text("Hint", content, "ESC to leave", 20, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(900f, 30f)).color = new Color(1f, 1f, 1f, 0.45f);
    }

    private void BuildStationCard()
    {
        Image edge = RuntimeUI.Panel("Station", content, new Vector2(0.5f, 0.5f), new Vector2(-520f, -20f), new Vector2(680f, 700f), Gold);
        Image card = RuntimeUI.Panel("Card", edge.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(674f, 694f), RuntimeUI.PanelColor);
        Transform c = card.transform;

        RuntimeUI.Text("Label", c, "YOUR STATION", 24, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(600f, 36f)).color = Dim;
        stationName = RuntimeUI.Text("Name", c, "", 52, new Vector2(0.5f, 1f), new Vector2(0f, -95f), new Vector2(620f, 64f));
        stationName.fontStyle = FontStyles.Bold;
        stationName.color = Gold;
        stationLevel = RuntimeUI.Text("Level", c, "", 24, new Vector2(0.5f, 1f), new Vector2(0f, -145f), new Vector2(600f, 34f));

        for (int i = 0; i < Station.MaxLevel; i++)
            pips[i] = RuntimeUI.Panel("Pip" + i, c, new Vector2(0.5f, 1f), new Vector2((i - 2) * 92f, -190f), new Vector2(80f, 14f), Color.white);

        stationPerk = RuntimeUI.Text("Perk", c, "", 24, new Vector2(0.5f, 1f), new Vector2(0f, -260f), new Vector2(600f, 80f));

        RuntimeUI.Panel("Line", c, new Vector2(0.5f, 1f), new Vector2(0f, -320f), new Vector2(600f, 2f), new Color(1f, 1f, 1f, 0.15f));
        RuntimeUI.Text("NextLabel", c, "NEXT LEVEL", 22, new Vector2(0.5f, 1f), new Vector2(0f, -360f), new Vector2(600f, 32f)).color = Dim;
        nextPerk = RuntimeUI.Text("Next", c, "", 26, new Vector2(0.5f, 1f), new Vector2(0f, -425f), new Vector2(600f, 90f));

        upgrade = RuntimeUI.Button("Upgrade", c, "UPGRADE", new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(460f, 84f), OnUpgrade);
        upgradeLabel = upgrade.GetComponentInChildren<TextMeshProUGUI>();
        upgradeLabel.fontSize = 32;
        ButtonJuice.Add(upgrade);
        upgradeNote = RuntimeUI.Text("Note", c, "", 22, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(600f, 40f));
        upgradeNote.color = new Color(1f, 0.55f, 0.45f);
    }

    private void BuildDistrictCard(int d)
    {
        float y = 255f - d * 190f;
        Color col = Districts.Colors[d];
        Image edge = RuntimeUI.Panel(Districts.Names[d], content, new Vector2(0.5f, 0.5f), new Vector2(340f, y), new Vector2(900f, 170f), col);
        dEdge[d] = edge;
        Image card = RuntimeUI.Panel("Card", edge.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(894f, 164f), RuntimeUI.PanelColor);
        Transform c = card.transform;

        TextMeshProUGUI name = RuntimeUI.Text("Name", c, (d + 1) + ".  " + Districts.Names[d].ToUpper(), 38, new Vector2(0f, 1f), new Vector2(250f, -38f), new Vector2(460f, 50f), TextAlignmentOptions.Left);
        name.fontStyle = FontStyles.Bold;
        name.color = col;
        RuntimeUI.Text("Theme", c, Districts.Themes[d] + "  |  up to Tier " + CrimesHud.TierLabel(Districts.MaxTier[d]) + " crimes", 20,
            new Vector2(0f, 1f), new Vector2(250f, -76f), new Vector2(460f, 30f), TextAlignmentOptions.Left).color = Dim;

        dStatus[d] = RuntimeUI.Text("Status", c, "", 22, new Vector2(0f, 0f), new Vector2(370f, 38f), new Vector2(700f, 50f), TextAlignmentOptions.Left);

        // Heat bar
        RuntimeUI.Text("HeatLabel", c, "HEAT", 18, new Vector2(1f, 1f), new Vector2(-300f, -34f), new Vector2(200f, 26f), TextAlignmentOptions.Left).color = Dim;
        dHeat[d] = RuntimeUI.Text("Heat", c, "", 30, new Vector2(1f, 1f), new Vector2(-90f, -38f), new Vector2(140f, 40f), TextAlignmentOptions.Right);
        dHeat[d].fontStyle = FontStyles.Bold;
        RuntimeUI.Panel("HeatBack", c, new Vector2(1f, 1f), new Vector2(-190f, -78f), new Vector2(320f, 16f), new Color(1f, 1f, 1f, 0.12f));
        Image fill = RuntimeUI.Panel("HeatFill", c, new Vector2(1f, 1f), new Vector2(-350f, -78f), new Vector2(320f, 16f), Color.white);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        dBar[d] = fill;
    }

    private void OnUpgrade()
    {
        if (Station.TryUpgrade(LocalPlayer.Data))
            PlayClip(MultiplayerUIStyle.Current.resultsLevelUp != null ? MultiplayerUIStyle.Current.resultsLevelUp : MultiplayerUIStyle.Current.resultsCash);
        Refresh();
    }

    public static Color HeatColor(float heat) =>
        heat >= 60f ? new Color(1f, 0.35f, 0.3f) : heat >= Districts.UnlockHeat ? new Color(1f, 0.7f, 0.3f) : new Color(1f, 0.92f, 0.4f);

    /// <summary>Green once the district is Cleaned Up; otherwise the heat colour (yellow when cool).</summary>
    public static Color DistrictColor(int d) =>
        Districts.IsUnlocked(d) && Districts.IsCleanedUp(d) ? DistrictColorCleaned : HeatColor(Districts.Heat(d));
    public static readonly Color DistrictColorCleaned = new Color(0.4f, 0.9f, 0.5f);

    private void Refresh()
    {
        PlayerData data = LocalPlayer.Data;
        credits.text = data != null ? "$" + data.credits.ToString("N0") : "";

        int level = Station.Level;
        stationName.text = Station.Names[level];
        stationLevel.text = "Level " + level + " of " + Station.MaxLevel + "   |   " + Station.OfficerSlots + " officer slot" + (Station.OfficerSlots == 1 ? "" : "s");
        for (int i = 0; i < Station.MaxLevel; i++)
            pips[i].color = i < level ? Gold : new Color(1f, 1f, 1f, 0.15f);
        stationPerk.text = Station.Perks[level];

        if (level >= Station.MaxLevel)
        {
            nextPerk.text = "Your station is fully upgraded.";
            upgrade.gameObject.SetActive(false);
            upgradeNote.text = "";
        }
        else
        {
            int next = level + 1;
            nextPerk.text = Station.Names[next] + ": " + Station.Perks[next];
            upgrade.gameObject.SetActive(true);
            upgradeLabel.text = "UPGRADE  $" + Station.CostOf(next).ToString("N0");
            string blocker = Station.UpgradeBlocker(data);
            upgrade.interactable = blocker == "";
            upgradeNote.text = blocker;
        }

        for (int d = 0; d < Districts.Count; d++)
        {
            bool open = Districts.IsUnlocked(d);
            float heat = Districts.Heat(d);
            dEdge[d].color = open ? Districts.Colors[d] : new Color(0.3f, 0.3f, 0.35f);
            dHeat[d].text = open ? heat.ToString("0") : "-";
            dHeat[d].color = open ? DistrictColor(d) : Dim;
            dBar[d].color = open ? DistrictColor(d) : new Color(1f, 1f, 1f, 0.2f);
            dBar[d].rectTransform.sizeDelta = new Vector2(320f * (open ? heat / 100f : 0f), 16f);

            if (!open)
                dStatus[d].text = "<color=#999>LOCKED</color>   Opens with " + Districts.UnlockRequirement(d);
            else if (Districts.IsCleanedUp(d))
                dStatus[d].text = "<color=#6f6>CLEANED UP</color>   Keep it that way.";
            else
                dStatus[d].text = "<color=#8cf>ON YOUR BEAT</color>   Officers here: " + Districts.OfficersIn(d);
        }
    }

    private void Update()
    {
        if (!IsOpen) return;
        shownFor += Time.unscaledDeltaTime;
        float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.3f), 3f);
        group.alpha = k;
        content.anchoredPosition = new Vector2(0f, Mathf.Lerp(-40f, 0f, k));

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame && Time.frameCount != openedFrame)
        {
            Close();
            return;
        }
        if (LocalPlayer.Transform == null || PauseMenu.IsPausedNow)
        {
            Close();
            return;
        }
        if (Time.frameCount % 15 == 0)
            Refresh();
    }
}
