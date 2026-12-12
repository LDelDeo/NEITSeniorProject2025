using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The "Online Co-op" part of the main menu: pick a name, host a room or join one by code,
/// then wait in the room until the host starts.
///
/// Builds its own UI when the MainMenu scene loads, so the scene file doesn't need editing.
/// Its "CO-OP" button sits on the Play screen under New Game and Continue: it's a copy of the
/// Continue button (same look and sound), and slides in with the other two.
/// </summary>
public class MultiplayerMenu : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != MultiplayerSession.MenuScene || FindFirstObjectByType<MultiplayerMenu>() != null)
            return;

        GameObject go = new GameObject("MultiplayerMenu");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<MultiplayerMenu>();
    }

    private Menu mainMenu;
    private Canvas canvas;
    // Character customiser (Phase 6)
    private GameObject lookPanel;
    private RectTransform coopButton;
    private RectTransform newGameRect;
    private RectTransform continueRect;
    private bool openedFromPlayScreen;

    // Play screen layout (its canvas is 800 x 450): three buttons 76 apart, clear of the Back button
    private const float FirstButtonY = 10f;
    private const float ButtonSpacing = 62f;
    private GameObject connectPanel;
    private GameObject roomPanel;

    private TMP_InputField nameField;
    private TMP_InputField codeField;
    private TextMeshProUGUI statusText;
    private Button hostButton;
    private Button joinButton;

    private TextMeshProUGUI codeText;
    private TextMeshProUGUI playersText;
    private TextMeshProUGUI roomStatusText;
    private Button startButton;

    // Room name, public/private, and the PUBLIC ROOMS list
    private TMP_InputField roomNameField;
    private TextMeshProUGUI visibilityText;
    private bool hostPublic;
    private RectTransform roomList;
    private TextMeshProUGUI roomListNote;
    private TextMeshProUGUI roomNameText;
    private float browseTimer;
    private bool browsing;
    private const string PublicKey = "OnlineRoomPublic";
    private const string RoomNameKey = "OnlineRoomName";

    private bool panelOpen;
    private bool lookOpen;
    private float rosterTimer;
    private MultiplayerSession session;

    void Start()
    {
        mainMenu = FindFirstObjectByType<Menu>();
        RuntimeUI.EnsureEventSystem();
        BuildUI();
        BuildCoopButton();
        BuildOfficerCard();

        session = MultiplayerSession.Instance;
        session.StatusChanged += SetStatus;

        // Sent back here from a game? Show why, and reopen the panel
        if (!string.IsNullOrEmpty(MultiplayerSession.LastDisconnectReason))
        {
            OpenPanel();
            SetStatus(MultiplayerSession.LastDisconnectReason);
            MultiplayerSession.LastDisconnectReason = null;
        }
        else if (MultiplayerSession.IsOnline)
        {
            // Came back to the menu while still in a room (shouldn't normally happen)
            OpenPanel();
        }
        else
        {
            HidePanel();
        }
    }

    // A copy of the Continue button on the Play screen, labelled CO-OP
    private void BuildCoopButton()
    {
        if (mainMenu == null || mainMenu.continueButton == null)
            return;

        GameObject source = mainMenu.continueButton;
        GameObject copy = Instantiate(source, source.transform.parent);
        copy.name = "CoopGame";
        copy.SetActive(true);
        coopButton = copy.GetComponent<RectTransform>();
        continueRect = source.GetComponent<RectTransform>();
        newGameRect = mainMenu.newGameButton != null ? mainMenu.newGameButton.GetComponent<RectTransform>() : null;

        TMP_Text label = copy.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
            label.text = "CO-OP";

        Button button = copy.GetComponent<Button>();
        if (button != null)
        {
            button.onClick = new Button.ButtonClickedEvent(); // drop Continue's own click
            button.onClick.AddListener(OpenFromPlayScreen);
        }
    }

    // The Play screen's animation slides New Game and Continue in from the side (x only). The
    // buttons follow New Game one after another: Continue a moment later, CO-OP a moment after
    // that, so they cascade in.
    void LateUpdate()
    {
        if (coopButton == null || continueRect == null)
            return;

        // Opening the Play screen starts a fresh slide: forget where the buttons were last time,
        // or CO-OP would flash at its old spot before sliding in
        bool screenShown = coopButton.gameObject.activeInHierarchy;
        if (screenShown && !wasShown)
            slideHistory.Clear();
        wasShown = screenShown;

        bool continueShown = continueRect.gameObject.activeSelf;
        float leadX = newGameRect != null ? newGameRect.anchoredPosition.x
            : continueShown ? continueRect.anchoredPosition.x : coopButton.anchoredPosition.x;
        Record(leadX);

        float y = FirstButtonY;
        int step = 0;
        if (newGameRect != null)
        {
            newGameRect.anchoredPosition = new Vector2(leadX, y);
            y -= ButtonSpacing;
            step++;
        }
        if (continueShown)
        {
            continueRect.anchoredPosition = new Vector2(newGameRect != null ? DelayedX(step * SlideDelay) : leadX, y);
            y -= ButtonSpacing;
            step++;
        }
        coopButton.anchoredPosition = new Vector2(step > 0 ? DelayedX(step * SlideDelay) : leadX, y);
    }

    // Each button follows the one above it this much later
    private const float SlideDelay = 0.12f;
    private readonly List<Vector2> slideHistory = new List<Vector2>(); // (time, x)
    private bool wasShown;

    private void Record(float x)
    {
        float now = Time.unscaledTime;
        slideHistory.Add(new Vector2(now, x));
        // Keep enough history to look three delays back
        while (slideHistory.Count > 2 && slideHistory[1].x <= now - SlideDelay * 3f)
            slideHistory.RemoveAt(0);
    }

    // Where the lead button was this many seconds ago (or its first position this slide)
    private float DelayedX(float delay)
    {
        float t = Time.unscaledTime - delay;
        for (int i = slideHistory.Count - 1; i >= 0; i--)
            if (slideHistory[i].x <= t)
                return slideHistory[i].y;
        return slideHistory.Count > 0 ? slideHistory[0].y : 0f;
    }

    void OnDestroy()
    {
        if (session != null)
            session.StatusChanged -= SetStatus;
    }

    void Update()
    {
        UpdateOfficerCard();
        // Accepted a Steam invite: open the co-op screen and join that room
        if (!MultiplayerSession.IsOnline && session != null && !session.IsBusy && SteamInvites.PendingCode != null && SteamInvites.TakePendingCode(out string inviteCode))
        {
            if (!panelOpen)
                OpenPanel();
            codeField.text = inviteCode;
            Join();
        }

        if (!panelOpen)
            return;

        bool inRoom = MultiplayerSession.IsOnline;
        if (lookOpen && !inRoom)
            return; // customiser showing over the connect page
        if (lookOpen)
            CloseLook();
        connectPanel.SetActive(!inRoom);
        roomPanel.SetActive(inRoom);

        bool busy = MultiplayerSession.Instance.IsBusy;
        hostButton.interactable = !busy;
        joinButton.interactable = !busy;

        // The public rooms list refreshes itself every 15 seconds while you're looking at it
        if (!inRoom && !busy && !browsing)
        {
            browseTimer -= Time.unscaledDeltaTime;
            if (browseTimer <= 0f)
                RefreshRooms();
        }

        if (inRoom)
        {
            rosterTimer -= Time.unscaledDeltaTime;
            if (rosterTimer <= 0f)
            {
                rosterTimer = 0.25f;
                RefreshRoom();
            }
        }
    }

    // ---------------------------------------------------------------- Buttons

    private void OpenFromPlayScreen()
    {
        openedFromPlayScreen = true;
        OpenPanel();
    }

    private void OpenPanel()
    {
        panelOpen = true;
        if (mainMenu != null && mainMenu.mainMenu != null)
            mainMenu.mainMenu.SetActive(false);
        if (mainMenu != null && mainMenu.playScreen != null)
            mainMenu.playScreen.SetActive(false);
        nameField.text = MultiplayerSession.PlayerName;
        roomNameField.text = PlayerPrefs.GetString(RoomNameKey, "");
        hostPublic = PlayerPrefs.GetInt(PublicKey, 0) == 1;
        RefreshVisibility();
        browseTimer = 0f; // load the public rooms now
        SetStatus("");
    }

    // ---------------------------------------------------------------- Character customiser

    private void OpenLook()
    {
        connectPanel.SetActive(false);
        lookPanel.SetActive(true);
        lookOpen = true;
        if (preview == null)
        {
            preview = OfficerPreview.Create(PreviewWidth, PreviewHeight);
            if (preview != null)
            {
                previewImage.texture = preview.Texture;
                previewImage.color = Color.white;
            }
        }
        nameField.text = MultiplayerSession.PlayerName;
        ShowLookTab(3); // always opens on RACE
    }

    // ---------------------------------------------------------------- Your officer on the main menu
    // A card on the right of the play screen (after PLAY): your officer turning slowly, name, rank and
    // race, and an EDIT OFFICER button that opens the customiser (back to the play screen when done).

    private GameObject officerCard;
    private RawImage cardImage;
    private TextMeshProUGUI cardName, cardInfo;
    private OfficerPreview cardPreview;
    private bool lookFromMainMenu;

    private void BuildOfficerCard()
    {
        Canvas cardCanvas = RuntimeUI.CreateOverlayCanvas("OfficerCardCanvas", 35);
        cardCanvas.transform.SetParent(transform, false);
        Vector2 right = new Vector2(1f, 0.5f);
        Image bg = RuntimeUI.Panel("OfficerCard", cardCanvas.transform, right, new Vector2(-70f, -10f), new Vector2(420f, 700f), RuntimeUI.PanelColor);
        bg.rectTransform.pivot = new Vector2(1f, 0f); // bottom edge lined up with QUIT (AlignOfficerCard)
        officerCard = bg.gameObject;
        cardGroup = officerCard.AddComponent<CanvasGroup>();
        Transform p = bg.transform;
        Vector2 top = new Vector2(0.5f, 1f);

        Image stripe = RuntimeUI.Panel("Stripe", p, top, new Vector2(0f, -3f), new Vector2(420f, 6f), MultiplayerUIStyle.Current.accentColor);
        stripe.raycastTarget = false;
        TextMeshProUGUI header = RuntimeUI.Text("Header", p, "YOUR OFFICER", 30, top, new Vector2(0f, -40f), new Vector2(380f, 40f));
        header.color = MultiplayerUIStyle.Current.accentColor;
        if (MultiplayerUIStyle.Current.titleFont != null)
            header.font = MultiplayerUIStyle.Current.titleFont;

        RectTransform imageRect = RuntimeUI.Rect("Preview", p, top, new Vector2(0f, -290f), new Vector2(340f, 440f));
        cardImage = imageRect.gameObject.AddComponent<RawImage>();
        cardImage.color = new Color(0f, 0f, 0f, 0f);
        cardImage.raycastTarget = false;

        cardName = RuntimeUI.Text("Name", p, "", 32, top, new Vector2(0f, -545f), new Vector2(380f, 40f));
        cardName.fontStyle = FontStyles.Bold;
        cardInfo = RuntimeUI.Text("Info", p, "", 22, top, new Vector2(0f, -580f), new Vector2(380f, 30f));
        cardInfo.color = new Color(1f, 1f, 1f, 0.6f);
        RuntimeUI.Button("EditOfficer", p, "EDIT OFFICER", new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(380f, 74f), EditOfficerFromMenu);
        officerCard.SetActive(false);
    }

    private void UpdateOfficerCard()
    {
        if (officerCard == null)
            return;
        bool show = !panelOpen && !lookOpen && mainMenu != null && mainMenu.playScreen != null && mainMenu.playScreen.activeInHierarchy;
        if (officerCard.activeSelf != show)
        {
            officerCard.SetActive(show);
            if (show)
            {
                cardShownAt = Time.unscaledTime; // slides in from the right, like the play buttons from the left
                cardName.text = MultiplayerSession.PlayerName.ToUpperInvariant();
                int race = Mathf.Clamp(PlayerPrefs.GetInt("LookRace", 0), 0, Races.Names.Length - 1);
                cardInfo.text = Ranks.Name(Ranks.Current).ToUpperInvariant() + "  -  LEVEL " + Ranks.Level + "  -  " + Races.Names[race].ToUpperInvariant();
                if (cardPreview == null)
                    cardPreview = OfficerPreview.Create(340, 440);
                if (cardPreview != null)
                {
                    cardImage.texture = cardPreview.Texture;
                    cardImage.color = Color.white;
                }
            }
            else
                DropCardPreview();
        }
        if (show)
        {
            AlignOfficerCard();
            float e = EaseOut((Time.unscaledTime - cardShownAt) / CardSlideSeconds);
            RectTransform card = (RectTransform)officerCard.transform;
            card.anchoredPosition += new Vector2(CardSlideDistance * (1f - e), 0f);
            cardGroup.alpha = e;
        }
        MakeRoomForCard(show);
        SlideSaveCard();
    }

    // The YOUR SAVE card (MainMenuStyle) sits bottom right too: slide it left of the officer card
    private RectTransform saveCard;
    private Vector2 saveCardHome;
    private bool saveCardMoved;

    private void MakeRoomForCard(bool show)
    {
        if (show == saveCardMoved)
            return;
        if (saveCard == null)
        {
            GameObject found = GameObject.Find("SaveCard");
            if (found == null)
            {
                saveCardMoved = show; // no save yet, so no card: look again next time
                return;
            }
            saveCard = (RectTransform)found.transform;
            saveCardHome = saveCard.anchoredPosition;
        }
        saveCardMoved = show;
        // Officer card: 420 wide, 70 in from the right edge; save card: 400 wide, centred on its position.
        // After PLAY it slides in from the right just behind the officer card; on BACK it glides home.
        Vector2 target = show ? new Vector2(-70f - 420f - 20f - 200f, saveCardHome.y) : saveCardHome;
        saveFrom = show ? new Vector2(saveCardHome.x + CardSlideDistance + 500f, saveCardHome.y) : saveCard.anchoredPosition;
        saveTo = target;
        saveSlideStart = Time.unscaledTime + (show ? 0.12f : 0f);
        saveSlideFades = show;
        saveSliding = true;
        if (saveGroup == null)
            saveGroup = saveCard.GetComponentInParent<CanvasGroup>();
        SlideSaveCard();
    }

    private CanvasGroup cardGroup, saveGroup;
    private float cardShownAt, saveSlideStart;
    private Vector2 saveFrom, saveTo;
    private bool saveSliding, saveSlideFades;
    private const float CardSlideSeconds = 0.75f, CardSlideDistance = 520f;

    private static float EaseOut(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - Mathf.Pow(1f - t, 3f);
    }

    private void SlideSaveCard()
    {
        if (!saveSliding || saveCard == null)
            return;
        float e = EaseOut((Time.unscaledTime - saveSlideStart) / CardSlideSeconds);
        saveCard.anchoredPosition = Vector2.LerpUnclamped(saveFrom, saveTo, e);
        if (saveGroup != null)
            saveGroup.alpha = saveSlideFades ? e : 1f;
        if (e >= 1f)
            saveSliding = false;
    }

    // The card's bottom sits level with the bottom of the play screen's lowest button (BACK),
    // whatever the screen size
    private Button[] playButtons;
    private readonly Vector3[] corners = new Vector3[4];

    private void AlignOfficerCard()
    {
        if (playButtons == null)
            playButtons = mainMenu.playScreen.GetComponentsInChildren<Button>(true);
        RectTransform lowestButton = null;
        float lowest = float.MaxValue;
        foreach (Button b in playButtons)
        {
            if (b == null || !b.gameObject.activeInHierarchy)
                continue;
            RectTransform r = (RectTransform)b.transform;
            r.GetWorldCorners(corners);
            if (corners[0].y < lowest) { lowest = corners[0].y; lowestButton = r; }
        }
        RectTransform card = (RectTransform)officerCard.transform;
        if (lowestButton == null)
        {
            card.anchoredPosition = new Vector2(-70f, -360f); // fallback: low on the right
            return;
        }
        Canvas buttonCanvas = lowestButton.GetComponentInParent<Canvas>();
        Camera buttonCam = buttonCanvas != null && buttonCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? buttonCanvas.worldCamera : null;
        lowestButton.GetWorldCorners(corners);
        Vector2 screenBottom = RectTransformUtility.WorldToScreenPoint(buttonCam, corners[0]);
        RectTransform cardCanvas = (RectTransform)card.parent;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(cardCanvas, screenBottom, null, out Vector2 local))
            card.anchoredPosition = new Vector2(-70f, local.y - cardCanvas.rect.height * (card.anchorMin.y - cardCanvas.pivot.y));
    }

    // Only one preview at a time: they share a spot far under the menu
    private void DropCardPreview()
    {
        if (cardPreview != null)
        {
            Destroy(cardPreview.gameObject);
            cardPreview = null;
        }
        if (cardImage != null)
        {
            cardImage.texture = null;
            cardImage.color = new Color(0f, 0f, 0f, 0f);
        }
    }

    private void EditOfficerFromMenu()
    {
        lookFromMainMenu = true;
        officerCard.SetActive(false);
        DropCardPreview();
        if (mainMenu != null && mainMenu.playScreen != null)
            mainMenu.playScreen.SetActive(false);
        OpenLook();
    }

    private void CloseLook()
    {
        SaveName();
        lookPanel.SetActive(false);
        lookOpen = false;
        if (lookFromMainMenu)
        {
            lookFromMainMenu = false;
            if (!panelOpen && mainMenu != null && mainMenu.playScreen != null)
                mainMenu.playScreen.SetActive(true);
        }
        if (preview != null)
        {
            Destroy(preview.gameObject);
            preview = null;
        }
        if (previewImage != null)
        {
            previewImage.texture = null;
            previewImage.color = new Color(0f, 0f, 0f, 0f);
        }
    }

    // Layout: like the shops. Tabs (Skin / Shirt / Pants) across the top, the colours as a list with
    // Select buttons on the left (everything's free), and a turning preview of your officer on the right.
    private const int PreviewWidth = 512, PreviewHeight = 640;
    private const float LookRowHeight = 64f, LookRowStep = 72f, LookListWidth = 560f;

    private OfficerPreview preview;
    private RaceStatsCard raceStats;
    private RawImage previewImage;
    private int lookTab = 3; // opens on RACE
    private readonly List<Button> lookTabButtons = new List<Button>();
    private readonly List<GameObject> lookLists = new List<GameObject>();
    private readonly List<(int tab, int index, Button select, TextMeshProUGUI label)> lookRows =
        new List<(int, int, Button, TextMeshProUGUI)>();

    private void BuildLookPanel(Transform root)
    {
        Vector2 center = new Vector2(0.5f, 0.5f);
        lookPanel = RuntimeUI.Panel("LookPanel", root, center, Vector2.zero, new Vector2(1720, 900), RuntimeUI.PanelColor).gameObject;
        Transform p = lookPanel.transform;
        // Darken the whole screen behind the panel, so the menu (logo, version) doesn't show through
        Image backdrop = RuntimeUI.Panel("Backdrop", p, center, Vector2.zero, new Vector2(8000f, 8000f), new Color(0f, 0f, 0f, 0.8f));
        backdrop.transform.SetAsFirstSibling();
        TextMeshProUGUI title = RuntimeUI.Text("Title", p, "YOUR OFFICER", 72, center, new Vector2(0, 385), new Vector2(1100, 90));
        if (MultiplayerUIStyle.Current.titleFont != null)
            title.font = MultiplayerUIStyle.Current.titleFont;
        title.color = MultiplayerUIStyle.Current.accentColor;
        RuntimeUI.Text("Subtitle", p, "How teammates see you in co-op. Your race also sets your stats. Everything here is free.", 28, center, new Vector2(0, 325), new Vector2(1500, 40));

        // Tabs (RACE first)
        string[] tabs = { "RACE", "SKIN", "SHIRT", "PANTS" };
        for (int i = 0; i < tabs.Length; i++)
        {
            int tab = TabIds[i];
            Button b = RuntimeUI.Button("Tab " + tabs[i], p, tabs[i], center, new Vector2((i - 1.5f) * 250f, 250f), new Vector2(230f, 70f), () => ShowLookTab(tab));
            lookTabButtons.Add(b);
        }

        // One list per tab, in the same spot (lists 0-2: human skin, shirt, pants; 3: race;
        // 4 and 5: orc and goblin skins)
        Vector2 listPos = new Vector2(-520f, -60f); // clear of the tabs above (their bottom edge is at 215)
        Vector2 listSize = new Vector2(LookListWidth + 20f, 500f);
        lookLists.Add(BuildLookList(p, 0, OfficerLook.SkinNames, OfficerLook.Skins, listPos, listSize));
        lookLists.Add(BuildLookList(p, 1, OfficerLook.ShirtNames, OfficerLook.Shirts, listPos, listSize));
        lookLists.Add(BuildLookList(p, 2, OfficerLook.PantsNames, OfficerLook.Pants, listPos, listSize));

        Color[] raceChips = new Color[Races.Names.Length];
        string[] raceLabels = new string[Races.Names.Length];
        for (int i = 0; i < raceChips.Length; i++)
        {
            raceChips[i] = Races.Swatch((Races.Race)i);
            raceLabels[i] = "<b>" + Races.Names[i] + "</b>\n<size=50%>" + Races.Blurbs[i] + "</size>";
        }
        lookLists.Add(BuildLookList(p, 3, raceLabels, raceChips, listPos, listSize, standardChip: false));

        // Race stats on the right; pointing at a race in the list compares it with yours
        raceStats = RaceStatsCard.Build(p, new Vector2(610f, -60f), new Vector2(440f, 520f));
        Transform raceContent = lookLists[3].transform.Find("Content");
        for (int i = 0; raceContent != null && i < Races.Names.Length; i++)
        {
            Transform row = raceContent.Find("Row" + i);
            if (row == null) continue;
            RaceRowHover hover = row.gameObject.AddComponent<RaceRowHover>();
            hover.card = raceStats;
            hover.race = (Races.Race)i;
        }
        lookLists.Add(BuildLookList(p, 0, Races.SkinNames(Races.Race.Orc), WithStandard(Races.Race.Orc), listPos, listSize, standardChip: false));
        lookLists.Add(BuildLookList(p, 0, Races.SkinNames(Races.Race.Goblin), WithStandard(Races.Race.Goblin), listPos, listSize, standardChip: false));

        // Preview
        RuntimeUI.Panel("PreviewBack", p, center, new Vector2(100f, -60f), new Vector2(440f, 520f), new Color(0f, 0f, 0f, 0.35f));
        RectTransform previewRect = RuntimeUI.Rect("Preview", p, center, new Vector2(100f, -60f), new Vector2(416f, 520f));
        previewImage = previewRect.gameObject.AddComponent<RawImage>();
        previewImage.raycastTarget = false;
        previewImage.color = new Color(0f, 0f, 0f, 0f);

        // Your name (shown on your officer card and above you in co-op): Steam name or "Player" until you change it
        RuntimeUI.Text("NameLabel", p, "NAME", 30, center, new Vector2(-780, -370), new Vector2(120, 64), TextAlignmentOptions.Left);
        nameField = RuntimeUI.InputField("NameField", p, "Player", center, new Vector2(-490, -370), new Vector2(420, 64), MultiplayerSession.MaxNameLength);
        nameField.onEndEdit.AddListener(_ => SaveName());
        // Saved as you type too: closing the menu or starting a room before the field lost focus
        // used to throw the new name away
        nameField.onValueChanged.AddListener(v => { if (nameField.isFocused) MultiplayerSession.PlayerName = v; });
        RuntimeUI.Button("DoneButton", p, "DONE", center, new Vector2(0, -370), new Vector2(300, 80), CloseLook);
        lookPanel.SetActive(false);
    }

    // Tab buttons in order (RACE, SKIN, SHIRT, PANTS) and the tab each one opens
    private static readonly int[] TabIds = { 3, 0, 1, 2 };

    // A race's skin list with its standard colour filled in (for the swatch)
    private static Color[] WithStandard(Races.Race race)
    {
        Color[] list = (Color[])Races.Skins(race).Clone();
        list[0] = Races.Swatch(race);
        return list;
    }

    // The list shown for a tab: skin depends on your race
    private int ListFor(int tab)
    {
        if (tab != 0)
            return tab;
        Races.Race race = Races.Current;
        return race == Races.Race.Orc ? 4 : race == Races.Race.Goblin ? 5 : 0;
    }

    private GameObject BuildLookList(Transform parent, int tab, string[] names, Color[] colours, Vector2 pos, Vector2 size, bool standardChip = true)
    {
        Vector2 center = new Vector2(0.5f, 0.5f);
        RectTransform view = RuntimeUI.Rect("List" + tab, parent, center, pos, size);
        Image catcher = view.gameObject.AddComponent<Image>();
        catcher.color = new Color(0f, 0f, 0f, 0f); // catches the scroll wheel
        view.gameObject.AddComponent<RectMask2D>();
        ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();

        RectTransform content = RuntimeUI.Rect("Content", view, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(size.x, colours.Length * LookRowStep + 8f));
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        scroll.content = content;
        scroll.viewport = view;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        Vector2 top = new Vector2(0.5f, 1f);
        for (int i = 0; i < colours.Length; i++)
        {
            int index = i;
            float y = -LookRowHeight * 0.5f - 4f - i * LookRowStep;
            Image row = RuntimeUI.Panel("Row" + i, content, top, new Vector2(0f, y), new Vector2(LookListWidth, LookRowHeight), new Color(1f, 1f, 1f, 0.08f));

            Color chip = i == 0 && standardChip ? new Color(0.35f, 0.35f, 0.38f) : colours[i];
            Image swatch = RuntimeUI.Panel("Swatch", row.transform, center, new Vector2(-LookListWidth * 0.5f + 40f, 0f), new Vector2(42f, 42f), chip);
            swatch.raycastTarget = false;
            if (i == 0 && standardChip)
                RuntimeUI.Text("Std", swatch.transform, "STD", 16, center, Vector2.zero, new Vector2(42f, 42f));

            string label = i < names.Length ? names[i] : "Colour " + i;
            RuntimeUI.Text("Name", row.transform, label, 30, center, new Vector2(-40f, 0f), new Vector2(300f, LookRowHeight), TextAlignmentOptions.Left);

            Button select = RuntimeUI.Button("Select", row.transform, "Select", center, new Vector2(LookListWidth * 0.5f - 95f, 0f), new Vector2(170f, 48f), () => PickLook(tab, index));
            TextMeshProUGUI selectText = select.GetComponentInChildren<TextMeshProUGUI>();
            if (selectText != null)
                selectText.fontSize = 26;
            lookRows.Add((tab, index, select, selectText));
        }
        view.gameObject.SetActive(false);
        return view.gameObject;
    }

    private void ShowLookTab(int tab)
    {
        lookTab = tab;
        int list = ListFor(tab);
        for (int i = 0; i < lookLists.Count; i++)
            lookLists[i].SetActive(i == list);
        for (int i = 0; i < lookTabButtons.Count; i++)
        {
            // The open tab is drawn bigger, like the picked swatch used to be
            int id = TabIds[i];
            lookTabButtons[i].transform.localScale = Vector3.one * (id == tab ? 1.08f : 0.95f);
            lookTabButtons[i].interactable = id != tab;
        }
        RefreshLookRows();
    }

    private void PickLook(int row, int index)
    {
        if (row == 3)
        {
            if ((int)Races.Current != index)
            {
                Races.Current = (Races.Race)index;
                OfficerLook.Skin = 0; // each race has its own skin tones
            }
            ShowLookTab(3); // the skin list changes with the race
        }
        else if (row == 0) OfficerLook.Skin = index;
        else if (row == 1) OfficerLook.Shirt = index;
        else OfficerLook.PantsChoice = index;
        RefreshLookRows();
        if (preview != null)
            preview.Refresh();
    }

    private void RefreshLookRows()
    {
        int[] chosen = { OfficerLook.Skin, OfficerLook.Shirt, OfficerLook.PantsChoice, (int)Races.Current };
        foreach (var r in lookRows)
        {
            bool selected = r.index == chosen[r.tab];
            r.select.interactable = !selected;
            if (r.label != null)
                r.label.text = selected ? "Selected" : "Select";
        }
    }

    // Back: return to the Play screen (or the main menu if we came from somewhere else)
    private void ClosePanel()
    {
        HidePanel();
        if (mainMenu == null)
            return;
        if (openedFromPlayScreen && mainMenu.playScreen != null)
            mainMenu.playScreen.SetActive(true);
        else if (mainMenu.mainMenu != null)
            mainMenu.mainMenu.SetActive(true);
        openedFromPlayScreen = false;
    }

    private void HidePanel()
    {
        panelOpen = false;
        if (lookPanel != null)
            CloseLook();
        connectPanel.SetActive(false);
        roomPanel.SetActive(false);
    }

    private async void Host()
    {
        SaveName();
        PlayerPrefs.SetString(RoomNameKey, roomNameField.text.Trim());
        PlayerPrefs.SetInt(PublicKey, hostPublic ? 1 : 0);
        PlayerPrefs.Save();
        await MultiplayerSession.Instance.HostAsync(roomNameField.text, hostPublic);
    }

    private void ToggleVisibility()
    {
        hostPublic = !hostPublic;
        RefreshVisibility();
    }

    private void RefreshVisibility()
    {
        if (visibilityText != null)
            visibilityText.text = hostPublic ? "PUBLIC  <size=70%>anyone can find and join</size>" : "PRIVATE  <size=70%>join with the code only</size>";
    }

    private async void RefreshRooms()
    {
        if (browsing || MultiplayerSession.Instance.IsBusy || MultiplayerSession.IsOnline)
            return;
        browsing = true;
        browseTimer = 15f;
        roomListNote.text = "Looking for rooms...";
        var rooms = await MultiplayerSession.Instance.QueryPublicAsync();
        browsing = false;
        if (roomList == null)
            return;

        foreach (Transform old in roomList)
            Destroy(old.gameObject);
        const float rowStep = 78f;
        Vector2 top = new Vector2(0.5f, 1f), center = new Vector2(0.5f, 0.5f);
        for (int i = 0; i < rooms.Count; i++)
        {
            var info = rooms[i];
            string id = info.Id;
            string name = string.IsNullOrEmpty(info.Name) ? "Patrol" : info.Name;
            Image row = RuntimeUI.Panel("Room" + i, roomList, top, new Vector2(0f, -40f - i * rowStep), new Vector2(600f, 70f), new Color(0.05f, 0.07f, 0.12f, 0.88f));
            RuntimeUI.Panel("Stripe", row.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 70f), MultiplayerUIStyle.Current.accentColor).raycastTarget = false;
            TextMeshProUGUI n = RuntimeUI.Text("Name", row.transform, name, 28, new Vector2(0f, 0.5f), new Vector2(185f, 0f), new Vector2(330f, 40f), TextAlignmentOptions.Left);
            n.fontStyle = FontStyles.Bold;
            n.textWrappingMode = TextWrappingModes.NoWrap;
            n.overflowMode = TextOverflowModes.Ellipsis;
            int players = info.MaxPlayers - info.AvailableSlots;
            TextMeshProUGUI count = RuntimeUI.Text("Players", row.transform, players + "/" + info.MaxPlayers, 24, center, new Vector2(110f, 0f), new Vector2(90f, 40f));
            count.color = new Color(1f, 1f, 1f, 0.6f);
            Button join = RuntimeUI.Button("Join", row.transform, "JOIN", center, new Vector2(225f, 0f), new Vector2(130f, 54f), () => JoinPublic(id, name));
            join.GetComponentInChildren<TextMeshProUGUI>().fontSize = 26;
        }
        roomList.sizeDelta = new Vector2(0f, Mathf.Max(1, rooms.Count) * rowStep + 10f);
        roomListNote.text = rooms.Count == 0 ? "No public rooms right now.\nHost one and make it public!" : "";
    }

    private async void JoinPublic(string id, string name)
    {
        SaveName();
        await MultiplayerSession.Instance.JoinByIdAsync(id, name);
    }

    private async void Join()
    {
        SaveName();
        await MultiplayerSession.Instance.JoinAsync(codeField.text);
    }

    private void StartGame()
    {
        MultiplayerSession.Instance.StartGame();
        startButton.interactable = false;
        roomStatusText.text = "Heading out...";
    }

    private async void Leave()
    {
        await MultiplayerSession.Instance.LeaveAsync();
        SetStatus("You left the room.");
    }

    private void CopyCode()
    {
        string code = MultiplayerSession.Instance.JoinCode;
        if (string.IsNullOrEmpty(code))
            return;
        GUIUtility.systemCopyBuffer = code;
        MultiplayerToast.Show("Room code copied");
    }

    private void SaveName()
    {
        MultiplayerSession.PlayerName = nameField.text;
        nameField.text = MultiplayerSession.PlayerName;
    }

    private void SetStatus(string text)
    {
        if (statusText != null)
            statusText.text = text;
    }

    private void RefreshRoom()
    {
        string code = MultiplayerSession.Instance.JoinCode;
        codeText.text = string.IsNullOrEmpty(code) ? "Room code: ..." : "Room code: <b>" + code + "</b>";
        string roomName = MultiplayerSession.RoomName;
        roomNameText.text = string.IsNullOrEmpty(roomName) ? ""
            : roomName.ToUpperInvariant() + (MultiplayerSession.IsHost ? (MultiplayerSession.RoomIsPublic ? "  <size=70%><color=#8f8>PUBLIC</color></size>" : "  <size=70%><color=#aaa>PRIVATE</color></size>") : "");

        StringBuilder sb = new StringBuilder();
        int count = 0;
        foreach (NetworkPlayer p in NetworkPlayer.All)
        {
            count++;
            sb.Append(p.DisplayName);
            if (p.IsOwner) sb.Append("  (you)");
            if (p.OwnerClientId == 0) sb.Append("  - host");
            sb.Append('\n');
        }
        playersText.text = $"Officers ({count}/{MultiplayerSession.MaxPlayers})\n\n" + sb;

        bool isHost = MultiplayerSession.IsHost;
        startButton.gameObject.SetActive(isHost);
        if (isHost)
            roomStatusText.text = "Share the code with your friends, then start the patrol.";
        else
            roomStatusText.text = "Waiting for the host to start...";
    }

    // ---------------------------------------------------------------- UI

    private void BuildUI()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("MultiplayerMenuCanvas", 40);
        canvas.transform.SetParent(transform, false);
        Transform root = canvas.transform;
        Vector2 center = new Vector2(0.5f, 0.5f);

        // Connect page: host on the left (name, room name, public/private), public rooms on the right,
        // join by code under the host button
        connectPanel = RuntimeUI.Panel("ConnectPanel", root, center, Vector2.zero, new Vector2(1500, 840), RuntimeUI.PanelColor).gameObject;
        Transform c = connectPanel.transform;
        TextMeshProUGUI title = RuntimeUI.Text("Title", c, "ONLINE CO-OP", 72, center, new Vector2(0, 345), new Vector2(1400, 90));
        if (MultiplayerUIStyle.Current.titleFont != null)
            title.font = MultiplayerUIStyle.Current.titleFont;
        title.color = MultiplayerUIStyle.Current.accentColor;
        RuntimeUI.Text("Subtitle", c, "Patrol the city with up to 4 officers", 30, center, new Vector2(0, 282), new Vector2(1400, 45));

        const float L = -370f; // left column centre
        RuntimeUI.Text("RoomLabel", c, "Room name", 30, center, new Vector2(L - 220, 140), new Vector2(220, 64), TextAlignmentOptions.Left);
        roomNameField = RuntimeUI.InputField("RoomNameField", c, "Your name's patrol", center, new Vector2(L + 90, 140), new Vector2(400, 64), MultiplayerSession.MaxRoomNameLength);

        Button visibility = RuntimeUI.Button("Visibility", c, "", center, new Vector2(L, 30), new Vector2(620, 66), ToggleVisibility);
        visibilityText = visibility.GetComponentInChildren<TextMeshProUGUI>();
        visibilityText.fontSize = 30;
        RefreshVisibility();

        hostButton = RuntimeUI.Button("HostButton", c, "HOST A ROOM", center, new Vector2(L, -68), new Vector2(440, 100), Host);

        RuntimeUI.Text("Or", c, "- or join with a code -", 26, center, new Vector2(L, -146), new Vector2(620, 40));
        codeField = RuntimeUI.InputField("CodeField", c, "Room code", center, new Vector2(L - 110, -214), new Vector2(400, 76), 12);
        codeField.onSubmit.AddListener(_ => Join());
        codeField.onValidateInput += (text, index, ch) => char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : '\0';
        joinButton = RuntimeUI.Button("JoinButton", c, "JOIN", center, new Vector2(L + 205, -214), new Vector2(200, 90), Join);

        // Public rooms
        const float R = 380f;
        RuntimeUI.Text("RoomsTitle", c, "PUBLIC ROOMS", 34, center, new Vector2(R - 110, 190), new Vector2(420, 50), TextAlignmentOptions.Left)
            .fontStyle = FontStyles.Bold;
        Button refresh = RuntimeUI.Button("Refresh", c, "REFRESH", center, new Vector2(R + 230, 190), new Vector2(180, 58), () => { browseTimer = 0f; RefreshRooms(); });
        refresh.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;

        var scroll = new GameObject("RoomScroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        var view = (RectTransform)scroll.transform;
        view.SetParent(c, false);
        view.anchorMin = view.anchorMax = center;
        view.anchoredPosition = new Vector2(R, -50);
        view.sizeDelta = new Vector2(640, 400);
        scroll.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.3f);
        roomList = RuntimeUI.Rect("Rooms", view, new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        roomList.anchorMin = new Vector2(0f, 1f);
        roomList.anchorMax = new Vector2(1f, 1f);
        roomList.pivot = new Vector2(0.5f, 1f);
        ScrollRect sr = scroll.GetComponent<ScrollRect>();
        sr.content = roomList;
        sr.viewport = view;
        sr.horizontal = false;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;
        RuntimeUI.AddScrollbar(sr, 8f);
        roomListNote = RuntimeUI.Text("Note", view, "", 26, center, Vector2.zero, new Vector2(600, 120));
        roomListNote.color = new Color(1f, 1f, 1f, 0.5f);

        statusText = RuntimeUI.Text("Status", c, "", 28, center, new Vector2(0, -300), new Vector2(1400, 50));
        statusText.color = new Color(1f, 0.85f, 0.4f);

        RuntimeUI.Button("BackButton", c, "BACK", center, new Vector2(-170, -370), new Vector2(300, 80), ClosePanel);
        RuntimeUI.Button("LookButton", c, "MY OFFICER", center, new Vector2(170, -370), new Vector2(300, 80), OpenLook);

        BuildLookPanel(root);

        // Room page: code, who's in, start / leave
        roomPanel = RuntimeUI.Panel("RoomPanel", root, center, Vector2.zero, new Vector2(900, 800), RuntimeUI.PanelColor).gameObject;
        Transform r = roomPanel.transform;
        roomNameText = RuntimeUI.Text("RoomName", r, "", 34, center, new Vector2(0, 362), new Vector2(840, 50));
        roomNameText.color = MultiplayerUIStyle.Current.accentColor;
        codeText = RuntimeUI.Text("Code", r, "Room code: ...", 56, center, new Vector2(-90, 300), new Vector2(640, 90));
        RuntimeUI.Button("CopyButton", r, "COPY", center, new Vector2(330, 310), new Vector2(190, 85), CopyCode);
        playersText = RuntimeUI.Text("Players", r, "", 36, center, new Vector2(0, 85), new Vector2(780, 320), TextAlignmentOptions.Top);
        roomStatusText = RuntimeUI.Text("RoomStatus", r, "", 28, center, new Vector2(0, -125), new Vector2(840, 50));
        roomStatusText.color = new Color(1f, 0.85f, 0.4f);
        startButton = RuntimeUI.Button("StartButton", r, "START PATROL", center, new Vector2(0, -220), new Vector2(460, 110), StartGame);
        Button leave = RuntimeUI.Button("LeaveButton", r, "LEAVE ROOM", center, new Vector2(0, -330), new Vector2(320, 90), Leave);
        if (SteamInvites.Available)
        {
            // Through Steam: invite friends straight from here (the code still works for everyone else)
            ((RectTransform)leave.transform).anchoredPosition = new Vector2(-185, -330);
            Button invite = RuntimeUI.Button("InviteButton", r, "INVITE STEAM FRIENDS", center, new Vector2(185, -330), new Vector2(340, 90), SteamInvites.OpenInviteDialog);
            invite.GetComponentInChildren<TextMeshProUGUI>().fontSize = 30;
        }

        connectPanel.SetActive(false);
        roomPanel.SetActive(false);
    }
}
