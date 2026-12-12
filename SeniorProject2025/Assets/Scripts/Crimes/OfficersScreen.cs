using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The POLICE OFFICERS screen, opened from the upgrade NPC (it first asks: SKILL TREE or OFFICERS). Three officers,
/// one per tier: hire them, put them on or off duty, and pick each one's look (skin, shirt, pants)
/// on a turning 3D preview. Online, an officer a teammate already bought shows as theirs.
/// </summary>
public class OfficersScreen : MonoBehaviour
{
    private static OfficersScreen instance;
    private static int closedFrame = -1;

    public static bool IsOpen => instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf;
    /// <summary>Escape closes this screen, so the pause menu should ignore it this frame.</summary>
    public static bool BlocksEscape => IsOpen || Time.frameCount == closedFrame;
    /// <summary>The officers list itself is up (not the SKILL TREE / PRECINCT / OFFICERS chooser).</summary>
    public static bool ShowingOfficers => IsOpen && !instance.choosing;

    private static readonly Color OnColor = new Color(0.35f, 0.9f, 0.45f);
    private static readonly Color OffColor = new Color(1f, 1f, 1f, 0.35f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.82f);

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform content;
    private float shownFor;
    private int openedFrame;
    private AudioSource audioSource;

    private TextMeshProUGUI credits, selName, selTier, selNote;
    private Image selStripe;
    private RawImage previewImage;
    private OfficerPreview preview;
    private int selected = 1;

    private readonly RectTransform[] cards = new RectTransform[PoliceBots.Tiers + 1];
    private readonly Image[] cardEdge = new Image[PoliceBots.Tiers + 1];
    private readonly TextMeshProUGUI[] status = new TextMeshProUGUI[PoliceBots.Tiers + 1];
    private readonly Button[] action = new Button[PoliceBots.Tiers + 1];
    private readonly Image[] dutyLight = new Image[PoliceBots.Tiers + 1];
    private readonly TextMeshProUGUI[] districtName = new TextMeshProUGUI[PoliceBots.Tiers + 1];
    private readonly TextMeshProUGUI[] cardName = new TextMeshProUGUI[PoliceBots.Tiers + 1];
    private TMP_InputField nameField;
    private readonly Button[] districtLeft = new Button[PoliceBots.Tiers + 1], districtRight = new Button[PoliceBots.Tiers + 1];

    private enum Part { Skin, Shirt, Pants }
    private readonly TextMeshProUGUI[] partName = new TextMeshProUGUI[3];
    private readonly Image[] partSwatch = new Image[3];
    private readonly Button[] partLeft = new Button[3], partRight = new Button[3];

    // The controls switched off while the screen is up
    private Behaviour[] paused;

    // The first page at the upgrade NPC: skill tree (the store scene) or officers
    private RectTransform choice;
    private bool choosing;
    private System.Action toSkillTree;

    // ---------------------------------------------------------------- Open / close

    /// <summary>At the upgrade NPC: pick the skill tree (runs toSkillTree) or the officers.</summary>
    public static void OpenChoice(System.Action toSkillTree)
    {
        if (IsOpen)
            return;
        if (instance == null)
            instance = new GameObject("OfficersScreen").AddComponent<OfficersScreen>();
        instance.toSkillTree = toSkillTree;
        instance.choosing = true;
        instance.Show();
    }

    public static void Open()
    {
        if (IsOpen)
            return;
        if (instance == null)
        {
            var go = new GameObject("OfficersScreen");
            instance = go.AddComponent<OfficersScreen>();
        }
        instance.choosing = false;
        instance.Show();
    }

    public static void Close()
    {
        if (!IsOpen)
            return;
        instance.Hide();
    }

    private void Show()
    {
        if (canvas == null)
            Build();
        canvas.gameObject.SetActive(true);
        shownFor = 0f;
        openedFrame = Time.frameCount;
        content.gameObject.SetActive(!choosing);
        choice.gameObject.SetActive(choosing);

        // Stop walking and shooting while you're at the desk
        paused = new Behaviour[] { LocalPlayer.Controller, LocalPlayer.Shooting };
        foreach (Behaviour b in paused)
            if (b != null) b.enabled = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (!choosing)
            ShowOfficers();
    }

    private void ShowOfficers()
    {
        choosing = false;
        choice.gameObject.SetActive(false);
        content.gameObject.SetActive(true);
        shownFor = 0f;
        if (preview == null)
        {
            preview = OfficerPreview.Create(416, 600);
            if (preview != null)
            {
                preview.transform.SetParent(transform, false);
                previewImage.texture = preview.Texture;
                previewImage.color = Color.white;
            }
        }
        if (preview != null)
            preview.gameObject.SetActive(true);
        Select(selected);
    }

    private void Hide()
    {
        canvas.gameObject.SetActive(false);
        closedFrame = Time.frameCount;
        if (preview != null)
            preview.gameObject.SetActive(false);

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

    private void OnDestroy()
    {
        if (preview != null)
            Destroy(preview.gameObject);
    }

    // ---------------------------------------------------------------- Build

    private void Build()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("OfficersCanvas", 200);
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
        RuntimeUI.Panel("Stripe", bar.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 96f), new Color(0.25f, 0.45f, 1f)).raycastTarget = false;
        TextMeshProUGUI title = RuntimeUI.Text("Title", bar.transform, "POLICE OFFICERS", 54, new Vector2(0f, 0.5f), new Vector2(330f, 4f), new Vector2(620f, 70f), TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        string info = MultiplayerSession.IsOnline
            ? "One of each officer per squad. Whoever buys it keeps it, and its pay is split evenly between everyone."
            : "On duty, they patrol their district and clear crimes up to their tier for half pay. Wages are paid each day.";
        RuntimeUI.Text("Info", bar.transform, info, 20, new Vector2(0.5f, 0.5f), new Vector2(120f, 0f), new Vector2(760f, 60f)).color = new Color(1f, 1f, 1f, 0.6f);
        credits = RuntimeUI.Text("Credits", bar.transform, "", 40, new Vector2(1f, 0.5f), new Vector2(-200f, 0f), new Vector2(360f, 60f), TextAlignmentOptions.Right);
        credits.color = Gold;
        credits.fontStyle = FontStyles.Bold;

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
            BuildTierCard(tier, 200f - (tier - 1) * 230f);

        BuildPreview();
        BuildCustomiser();

        Button back = RuntimeUI.Button("Back", content, "BACK", new Vector2(0f, 0f), new Vector2(190f, 64f), new Vector2(260f, 64f), Close);
        back.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
        ButtonJuice.Add(back);
        RuntimeUI.Text("Hint", content, "Pick an officer to change their look  |  ESC to leave", 20,
            new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(900f, 30f)).color = new Color(1f, 1f, 1f, 0.45f);

        BuildChoice();
    }

    private void BuildChoice()
    {
        choice = RuntimeUI.Rect("Choice", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(choice);
        TextMeshProUGUI title = RuntimeUI.Text("Title", choice, "PLAYER UPGRADES", 60, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(1000f, 80f));
        title.fontStyle = FontStyles.Bold;
        RuntimeUI.Text("Sub", choice, "What do you want to look at?", 24, new Vector2(0.5f, 0.5f), new Vector2(0f, 195f), new Vector2(1000f, 40f))
            .color = new Color(1f, 1f, 1f, 0.6f);

        ChoiceCard("SKILL TREE", "Firearm, baton, vitality and ammo upgrades.", new Color(1f, 0.80f, 0.25f), -540f, () =>
        {
            System.Action go = toSkillTree;
            Close();
            go?.Invoke();
        });
        ChoiceCard("PRECINCT", "Upgrade your station, see each district's Heat and what opens next.", new Color(0.45f, 0.85f, 0.5f), 0f, () =>
        {
            Close();
            StationScreen.Open();
        });
        ChoiceCard("POLICE OFFICERS", "Hire officers, send them on duty, pick their looks.", new Color(0.25f, 0.45f, 1f), 540f, () =>
        {
            PlayClip(MultiplayerUIStyle.Current.resultsTick);
            ShowOfficers();
        });

        Button back = RuntimeUI.Button("Back", choice, "BACK", new Vector2(0.5f, 0.5f), new Vector2(0f, -270f), new Vector2(260f, 64f), Close);
        back.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
        ButtonJuice.Add(back);
        RuntimeUI.Text("Hint", choice, "ESC to leave", 20, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(900f, 30f))
            .color = new Color(1f, 1f, 1f, 0.45f);
    }

    private void ChoiceCard(string name, string blurb, Color colour, float x, UnityEngine.Events.UnityAction onClick)
    {
        Image edge = RuntimeUI.Panel(name, choice, new Vector2(0.5f, 0.5f), new Vector2(x, 10f), new Vector2(480f, 260f), colour);
        Image card = RuntimeUI.Panel("Card", edge.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(474f, 254f), RuntimeUI.PanelColor);
        card.raycastTarget = false;
        RuntimeUI.Panel("Stripe", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(474f, 8f), colour).raycastTarget = false;
        TextMeshProUGUI t = RuntimeUI.Text("Name", card.transform, name, 40, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(440f, 56f));
        t.fontStyle = FontStyles.Bold;
        t.color = colour;
        RuntimeUI.Text("Blurb", card.transform, blurb, 22, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(400f, 70f))
            .color = new Color(1f, 1f, 1f, 0.7f);
        Button b = edge.gameObject.AddComponent<Button>();
        ColorBlock cb = b.colors;
        cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        b.colors = cb;
        b.onClick.AddListener(onClick);
        ButtonJuice.Add(b);
    }

    private void BuildTierCard(int tier, float y)
    {
        Color tc = CrimesHud.TierColor(tier);
        int t = tier;

        // The whole card selects the officer
        Image edge = RuntimeUI.Panel("Tier" + tier, content, new Vector2(0.5f, 0.5f), new Vector2(-520f, y), new Vector2(680f, 206f), tc);
        cardEdge[tier] = edge;
        cards[tier] = edge.rectTransform;
        Button pick = edge.gameObject.AddComponent<Button>();
        pick.transition = Selectable.Transition.None;
        pick.onClick.AddListener(() => Select(t));
        Image c = RuntimeUI.Panel("Card", edge.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(676f, 202f), RuntimeUI.PanelColor);
        c.raycastTarget = false;
        RuntimeUI.Panel("Stripe", c.transform, new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(8f, 202f), tc).raycastTarget = false;

        Image badge = RuntimeUI.Panel("Badge", c.transform, new Vector2(0f, 1f), new Vector2(70f, -54f), new Vector2(84f, 64f), tc);
        badge.raycastTarget = false;
        TextMeshProUGUI bl = RuntimeUI.Text("BadgeText", badge.transform, CrimesHud.TierLabel(tier), 38, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(84f, 64f));
        bl.color = new Color(0.05f, 0.05f, 0.05f);
        bl.fontStyle = FontStyles.Bold;

        TextMeshProUGUI name = cardName[tier] = RuntimeUI.Text("Name", c.transform, PoliceBots.SquadNameOf(tier), 32, new Vector2(0f, 1f), new Vector2(330f, -40f), new Vector2(330f, 40f), TextAlignmentOptions.Left);
        name.fontStyle = FontStyles.Bold;
        RuntimeUI.Text("Role", c.transform, "TIER " + CrimesHud.TierLabel(tier) + " OFFICER", 20, new Vector2(0f, 1f), new Vector2(330f, -74f), new Vector2(330f, 30f), TextAlignmentOptions.Left)
            .color = tc;
        RuntimeUI.Text("Handles", c.transform, "Handles Tier " + (tier == 1 ? "I" : "I-" + CrimesHud.TierLabel(tier)) + " crimes in their district  |  " + PoliceBots.WorkSeconds(tier).ToString("0") + "s on scene", 19,
            new Vector2(0f, 1f), new Vector2(340f, -116f), new Vector2(620f, 30f), TextAlignmentOptions.Left).color = new Color(1f, 1f, 1f, 0.7f);

        dutyLight[tier] = RuntimeUI.Panel("DutyLight", c.transform, new Vector2(0f, 0f), new Vector2(42f, 40f), new Vector2(16f, 16f), OffColor);
        dutyLight[tier].raycastTarget = false;
        status[tier] = RuntimeUI.Text("Status", c.transform, "", 22, new Vector2(0f, 0f), new Vector2(230f, 40f), new Vector2(340f, 36f), TextAlignmentOptions.Left);

        // Which district they patrol
        Image drow = RuntimeUI.Panel("District", c.transform, new Vector2(1f, 1f), new Vector2(-150f, -42f), new Vector2(260f, 46f), RowColor);
        drow.raycastTarget = false;
        districtLeft[tier] = RuntimeUI.Button("Left", drow.transform, "<", new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(40f, 40f), () => StepDistrict(t, -1));
        districtRight[tier] = RuntimeUI.Button("Right", drow.transform, ">", new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(40f, 40f), () => StepDistrict(t, 1));
        districtLeft[tier].GetComponentInChildren<TextMeshProUGUI>().fontSize = 26;
        districtRight[tier].GetComponentInChildren<TextMeshProUGUI>().fontSize = 26;
        districtName[tier] = RuntimeUI.Text("Name", drow.transform, "", 20, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(170f, 40f));
        districtName[tier].fontStyle = FontStyles.Bold;

        action[tier] = RuntimeUI.Button("Action", c.transform, "", new Vector2(1f, 0f), new Vector2(-150f, 42f), new Vector2(260f, 54f), () => Press(t));
        action[tier].GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
        ButtonJuice.Add(action[tier]);
    }

    private void BuildPreview()
    {
        Image back = RuntimeUI.Panel("PreviewBack", content, new Vector2(0.5f, 0.5f), new Vector2(160f, -30f), new Vector2(440f, 680f), RuntimeUI.PanelColor);
        back.raycastTarget = false;
        selStripe = RuntimeUI.Panel("Stripe", back.transform, new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(440f, 6f), Color.white);
        selStripe.raycastTarget = false;
        selName = RuntimeUI.Text("Name", back.transform, "", 34, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(420f, 44f));
        // Your own officers: click the name to rename them
        nameField = RuntimeUI.InputField("NameField", back.transform, "Name your officer", new Vector2(0.5f, 1f), new Vector2(0f, -42f), new Vector2(400f, 52f), PoliceBots.MaxNameLength);
        nameField.textComponent.alignment = TextAlignmentOptions.Center;
        nameField.textComponent.fontStyle = FontStyles.Bold;
        nameField.onEndEdit.AddListener(v =>
        {
            PoliceBots.SetName(selected, v);
            PlayClip(MultiplayerUIStyle.Current.resultsTick);
            Refresh();
        });
        // Saved as you type too: closing the screen with the field still focused used to lose the name
        nameField.onValueChanged.AddListener(v => { if (nameField.isFocused) PoliceBots.SetName(selected, v); });
        selName.fontStyle = FontStyles.Bold;
        selTier = RuntimeUI.Text("Tier", back.transform, "", 20, new Vector2(0.5f, 1f), new Vector2(0f, -74f), new Vector2(420f, 30f));

        RectTransform img = RuntimeUI.Rect("Preview", back.transform, new Vector2(0.5f, 0f), new Vector2(0f, 300f), new Vector2(416f, 580f));
        previewImage = img.gameObject.AddComponent<RawImage>();
        previewImage.raycastTarget = false;
        previewImage.color = new Color(0f, 0f, 0f, 0f);
    }

    private void BuildCustomiser()
    {
        Image panel = RuntimeUI.Panel("Look", content, new Vector2(0.5f, 0.5f), new Vector2(650f, -30f), new Vector2(500f, 680f), RuntimeUI.PanelColor);
        panel.raycastTarget = false;
        TextMeshProUGUI head = RuntimeUI.Text("Title", panel.transform, "APPEARANCE", 30, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(460f, 40f));
        head.fontStyle = FontStyles.Bold;

        string[] labels = { "SKIN", "SHIRT", "PANTS" };
        for (int i = 0; i < 3; i++)
        {
            int p = i;
            float y = -140f - i * 130f;
            RuntimeUI.Text("Label", panel.transform, labels[i], 20, new Vector2(0.5f, 1f), new Vector2(0f, y + 34f), new Vector2(440f, 28f), TextAlignmentOptions.Left)
                .color = new Color(1f, 1f, 1f, 0.55f);
            Image row = RuntimeUI.Panel("Row", panel.transform, new Vector2(0.5f, 1f), new Vector2(0f, y - 20f), new Vector2(440f, 70f), RowColor);
            row.raycastTarget = false;
            partLeft[i] = RuntimeUI.Button("Left", row.transform, "<", new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(56f, 56f), () => Step((Part)p, -1));
            partRight[i] = RuntimeUI.Button("Right", row.transform, ">", new Vector2(1f, 0.5f), new Vector2(-36f, 0f), new Vector2(56f, 56f), () => Step((Part)p, 1));
            ButtonJuice.Add(partLeft[i]);
            ButtonJuice.Add(partRight[i]);
            partSwatch[i] = RuntimeUI.Panel("Swatch", row.transform, new Vector2(0f, 0.5f), new Vector2(104f, 0f), new Vector2(40f, 40f), Color.white);
            partSwatch[i].raycastTarget = false;
            partName[i] = RuntimeUI.Text("Name", row.transform, "", 26, new Vector2(0.5f, 0.5f), new Vector2(40f, 0f), new Vector2(240f, 50f), TextAlignmentOptions.Left);
        }

        Button random = RuntimeUI.Button("Random", panel.transform, "RANDOMIZE", new Vector2(0.5f, 0f), new Vector2(0f, 170f), new Vector2(300f, 58f), Randomize);
        random.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
        ButtonJuice.Add(random);
        selNote = RuntimeUI.Text("Note", panel.transform, "", 20, new Vector2(0.5f, 0f), new Vector2(0f, 80f), new Vector2(440f, 90f));
        selNote.color = new Color(1f, 1f, 1f, 0.6f);
    }

    // ---------------------------------------------------------------- Use

    private void PlayClip(AudioClip clip)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip);
    }

    private void Select(int tier)
    {
        selected = tier;
        Refresh();
    }

    private bool TeammateHas(int tier, out NetworkPlayer owner)
    {
        owner = PoliceBots.IsHired(tier) ? null : PoliceBots.TeammateOwner(tier);
        return owner != null;
    }

    private void Press(int tier)
    {
        Select(tier);
        if (TeammateHas(tier, out _))
            return;
        if (!PoliceBots.IsHired(tier))
        {
            if (!PoliceBots.TryHire(tier, LocalPlayer.Data))
                return;
            PlayClip(MultiplayerUIStyle.Current.resultsCash);
            MultiplayerToast.Show(PoliceBots.NameOf(tier) + " joined your squad and is on duty");
        }
        else
            PoliceBots.SetDuty(tier, !PoliceBots.OnDuty(tier));
        Refresh();
    }

    // Next/previous district that's on your beat
    private void StepDistrict(int tier, int dir)
    {
        Select(tier);
        if (TeammateHas(tier, out _) || !PoliceBots.IsHired(tier))
            return;
        int d = PoliceBots.DistrictOf(tier);
        for (int i = 0; i < Districts.Count; i++)
        {
            d = Wrap(d + dir, Districts.Count);
            if (Districts.IsUnlocked(d))
                break;
        }
        PoliceBots.SetDistrict(tier, d);
        PlayClip(MultiplayerUIStyle.Current.resultsTick);
        Refresh();
    }

    private void Step(Part part, int dir)
    {
        if (TeammateHas(selected, out _))
            return;
        PoliceBots.LookParts(PoliceBots.LookOf(selected), out int skin, out int shirt, out int pants);
        switch (part)
        {
            case Part.Skin: skin = Wrap(skin + dir, OfficerLook.Skins.Length); break;
            case Part.Shirt: shirt = Wrap(shirt + dir, OfficerLook.Shirts.Length); break;
            default: pants = Wrap(pants + dir, OfficerLook.Pants.Length); break;
        }
        PoliceBots.SetLook(selected, PoliceBots.PackLook(skin, shirt, pants));
        PlayClip(MultiplayerUIStyle.Current.resultsTick);
        Refresh();
    }

    private void Randomize()
    {
        if (TeammateHas(selected, out _))
            return;
        PoliceBots.SetLook(selected, PoliceBots.PackLook(Random.Range(1, OfficerLook.Skins.Length),
            Random.Range(0, OfficerLook.Shirts.Length), Random.Range(0, OfficerLook.Pants.Length)));
        PlayClip(MultiplayerUIStyle.Current.resultsTick);
        Refresh();
    }

    private static int Wrap(int i, int n) => ((i % n) + n) % n;

    // ---------------------------------------------------------------- Show

    private void Refresh()
    {
        PlayerData data = LocalPlayer.Data;
        int level = data != null ? data.level : 1;
        credits.text = data != null ? "$" + data.credits.ToString("N0") : "";

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
        {
            bool mine = PoliceBots.IsHired(tier) && !TeammateHas(tier, out _);
            int district = TeammateHas(tier, out NetworkPlayer patrolOwner) ? patrolOwner.OfficerDistrict(tier) : PoliceBots.DistrictOf(tier);
            districtName[tier].text = Districts.Names[district].ToUpperInvariant();
            districtName[tier].color = Districts.Colors[district];
            districtLeft[tier].interactable = districtRight[tier].interactable = mine && Districts.IsUnlocked(1);

            TextMeshProUGUI label = action[tier].GetComponentInChildren<TextMeshProUGUI>();
            if (TeammateHas(tier, out NetworkPlayer owner))
            {
                bool on = owner.OfficerOnDuty(tier);
                status[tier].text = "OWNED BY " + PoliceBots.PlayerName(owner).ToUpperInvariant();
                status[tier].color = Gold;
                dutyLight[tier].color = on ? OnColor : OffColor;
                label.text = "SQUAD OFFICER";
                action[tier].interactable = false;
            }
            else if (!PoliceBots.IsHired(tier))
            {
                bool levelOk = level >= PoliceBots.RequiredLevel(tier);
                bool slotOk = PoliceBots.HasFreeSlot;
                status[tier].text = !levelOk ? "UNLOCKS AT LEVEL " + PoliceBots.RequiredLevel(tier)
                    : !slotOk ? "NO FREE SLOT (UPGRADE STATION)" : "NOT HIRED";
                status[tier].color = OffColor;
                dutyLight[tier].color = OffColor;
                label.text = "HIRE  $" + PoliceBots.HireCost(tier).ToString("N0");
                action[tier].interactable = levelOk && slotOk && data != null && data.credits >= PoliceBots.HireCost(tier);
            }
            else
            {
                bool on = PoliceBots.OnDuty(tier);
                status[tier].text = on ? "ON DUTY  $" + PoliceBots.Wage(tier) + "/DAY" : "OFF DUTY";
                status[tier].color = on ? OnColor : OffColor;
                bool blink = Mathf.Repeat(Time.unscaledTime * 2f, 1f) < 0.5f;
                dutyLight[tier].color = on ? (blink ? new Color(0.95f, 0.2f, 0.2f) : new Color(0.25f, 0.45f, 1f)) : OffColor;
                label.text = on ? "SEND OFF DUTY" : "PUT ON DUTY";
                action[tier].interactable = true;
            }
        }

        // The selected officer: preview and look
        int s = selected;
        Color tc = CrimesHud.TierColor(s);
        bool theirs = TeammateHas(s, out NetworkPlayer who);
        int look = theirs ? who.OfficerLookOf(s) : PoliceBots.LookOf(s);
        selStripe.color = tc;
        selName.text = PoliceBots.SquadNameOf(s);
        selName.gameObject.SetActive(theirs);
        nameField.gameObject.SetActive(!theirs);
        if (!nameField.isFocused)
            nameField.SetTextWithoutNotify(PoliceBots.NameOf(s));
        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
            cardName[tier].text = PoliceBots.SquadNameOf(tier);
        selTier.text = "TIER " + CrimesHud.TierLabel(s) + " OFFICER";
        selTier.color = tc;
        if (preview != null)
            preview.Show(look);

        PoliceBots.LookParts(look, out int skin, out int shirt, out int pants);
        int[] picks = { skin, shirt, pants };
        for (int i = 0; i < 3; i++)
        {
            int pick = picks[i];
            string n = i == 0 ? OfficerLook.SkinNames[pick] : i == 1 ? OfficerLook.ShirtNames[pick] : OfficerLook.PantsNames[pick];
            Color col = i == 0 ? OfficerLook.Skins[pick] : i == 1 ? OfficerLook.Shirts[pick] : OfficerLook.Pants[pick];
            partName[i].text = n;
            partSwatch[i].color = pick == 0 ? new Color(1f, 1f, 1f, 0.15f) : col; // "Standard": the uniform's own colour
            partLeft[i].interactable = !theirs;
            partRight[i].interactable = !theirs;
        }
        selNote.text = theirs
            ? PoliceBots.PlayerName(who) + " owns this officer, so only they can change their look."
            : PoliceBots.IsHired(s) ? "Click their name to rename them. Changes show next time they head out."
            : "Name them and set their look now, it's kept when you hire them.";

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
        {
            bool on = tier == selected;
            cardEdge[tier].color = on ? CrimesHud.TierColor(tier) : new Color(1f, 1f, 1f, 0.06f);
        }
    }

    private void Update()
    {
        if (!IsOpen)
            return;
        float dt = Time.unscaledDeltaTime;

        // Fades and rises in
        shownFor += dt;
        float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.3f), 3f);
        group.alpha = choosing ? 1f : k;
        (choosing ? choice : content).anchoredPosition = new Vector2(0f, Mathf.Lerp(-40f, 0f, k));

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
        {
            float target = tier == selected ? 1.03f : 1f;
            float sc = Mathf.Lerp(cards[tier].localScale.x, target, 1f - Mathf.Exp(-14f * dt));
            cards[tier].localScale = Vector3.one * sc;
        }

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame && Time.frameCount != openedFrame)
        {
            Close();
            return;
        }
        // Leaving the city (or dying) closes it
        if (LocalPlayer.Transform == null || PauseMenu.IsPausedNow)
        {
            Close();
            return;
        }

        // Credits and teammates' hires change while it's open, and the duty lights blink
        if (Time.frameCount % 10 == 0)
            Refresh();
    }
}
