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
    private readonly List<(Image swatch, int row, int index)> swatches = new List<(Image, int, int)>();
    private RectTransform coopButton;
    private RectTransform newGameRect;
    private RectTransform continueRect;
    private bool openedFromPlayScreen;

    // Play screen layout (its canvas is 800 x 450): three buttons 76 apart, clear of the Back button
    private const float FirstButtonY = 27f;
    private const float ButtonSpacing = 76f;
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

    // The Play screen's animation slides New Game and Continue in from the side (x only),
    // so the CO-OP button copies Continue's x every frame to slide in with them
    void LateUpdate()
    {
        if (coopButton == null || continueRect == null)
            return;

        bool continueShown = continueRect.gameObject.activeSelf;
        float y = FirstButtonY;
        if (newGameRect != null)
        {
            newGameRect.anchoredPosition = new Vector2(newGameRect.anchoredPosition.x, y);
            y -= ButtonSpacing;
        }
        if (continueShown)
        {
            continueRect.anchoredPosition = new Vector2(continueRect.anchoredPosition.x, y);
            y -= ButtonSpacing;
        }
        float x = continueShown ? continueRect.anchoredPosition.x
            : newGameRect != null ? newGameRect.anchoredPosition.x : coopButton.anchoredPosition.x;
        coopButton.anchoredPosition = new Vector2(x, y);
    }

    void OnDestroy()
    {
        if (session != null)
            session.StatusChanged -= SetStatus;
    }

    void Update()
    {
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
        SetStatus("");
    }

    // ---------------------------------------------------------------- Character customiser

    private void OpenLook()
    {
        connectPanel.SetActive(false);
        lookPanel.SetActive(true);
        lookOpen = true;
        RefreshSwatches();
    }

    private void CloseLook()
    {
        lookPanel.SetActive(false);
        lookOpen = false;
    }

    private void BuildLookPanel(Transform root)
    {
        Vector2 center = new Vector2(0.5f, 0.5f);
        lookPanel = RuntimeUI.Panel("LookPanel", root, center, Vector2.zero, new Vector2(1000, 780), RuntimeUI.PanelColor).gameObject;
        Transform p = lookPanel.transform;
        TextMeshProUGUI title = RuntimeUI.Text("Title", p, "YOUR OFFICER", 72, center, new Vector2(0, 305), new Vector2(940, 90));
        if (MultiplayerUIStyle.Current.titleFont != null)
            title.font = MultiplayerUIStyle.Current.titleFont;
        title.color = MultiplayerUIStyle.Current.accentColor;
        RuntimeUI.Text("Subtitle", p, "How teammates see you in co-op", 30, center, new Vector2(0, 240), new Vector2(940, 45));

        AddSwatchRow(p, "Skin", 0, OfficerLook.Skins, 140);
        AddSwatchRow(p, "Shirt", 1, OfficerLook.Shirts, 20);
        AddSwatchRow(p, "Pants", 2, OfficerLook.Pants, -100);

        RuntimeUI.Text("Hint", p, "First swatch = the standard uniform", 24, center, new Vector2(0, -190), new Vector2(940, 40));
        RuntimeUI.Button("DoneButton", p, "DONE", center, new Vector2(0, -300), new Vector2(300, 90), CloseLook);
        lookPanel.SetActive(false);
    }

    private void AddSwatchRow(Transform parent, string label, int row, Color[] colours, float y)
    {
        Vector2 center = new Vector2(0.5f, 0.5f);
        RuntimeUI.Text(label + "Label", parent, label, 36, center, new Vector2(-400, y), new Vector2(160, 70), TextAlignmentOptions.Left);
        const float size = 58f, gap = 66f;
        float x0 = -290f;
        for (int i = 0; i < colours.Length; i++)
        {
            int index = i;
            Color c = i == 0 ? new Color(0.35f, 0.35f, 0.38f) : colours[i];
            Image img = RuntimeUI.Panel(label + i, parent, center, new Vector2(x0 + i * gap, y), new Vector2(size, size), c);
            Button b = img.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => PickLook(row, index));
            if (i == 0)
                RuntimeUI.Text("Std", img.transform, "STD", 20, center, Vector2.zero, new Vector2(size, size));
            swatches.Add((img, row, i));
        }
    }

    private void PickLook(int row, int index)
    {
        if (row == 0) OfficerLook.Skin = index;
        else if (row == 1) OfficerLook.Shirt = index;
        else OfficerLook.PantsChoice = index;
        RefreshSwatches();
    }

    // The chosen swatch in each row is drawn bigger
    private void RefreshSwatches()
    {
        int[] chosen = { OfficerLook.Skin, OfficerLook.Shirt, OfficerLook.PantsChoice };
        foreach (var s in swatches)
            if (s.swatch != null)
                s.swatch.rectTransform.localScale = Vector3.one * (s.index == chosen[s.row] ? 1.3f : 1f);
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
        await MultiplayerSession.Instance.HostAsync();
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

        // Connect page: name, host, join
        connectPanel = RuntimeUI.Panel("ConnectPanel", root, center, Vector2.zero, new Vector2(900, 780), RuntimeUI.PanelColor).gameObject;
        Transform c = connectPanel.transform;
        TextMeshProUGUI title = RuntimeUI.Text("Title", c, "ONLINE CO-OP", 72, center, new Vector2(0, 305), new Vector2(840, 90));
        if (MultiplayerUIStyle.Current.titleFont != null)
            title.font = MultiplayerUIStyle.Current.titleFont;
        title.color = MultiplayerUIStyle.Current.accentColor;
        RuntimeUI.Text("Subtitle", c, "Patrol the city with up to 4 officers", 30, center, new Vector2(0, 240), new Vector2(840, 45));

        RuntimeUI.Text("NameLabel", c, "Your name", 34, center, new Vector2(-280, 155), new Vector2(240, 70), TextAlignmentOptions.Left);
        nameField = RuntimeUI.InputField("NameField", c, "Officer", center, new Vector2(110, 155), new Vector2(520, 72), MultiplayerSession.MaxNameLength);

        hostButton = RuntimeUI.Button("HostButton", c, "HOST A ROOM", center, new Vector2(0, 50), new Vector2(440, 110), Host);

        RuntimeUI.Text("Or", c, "- or join a friend -", 28, center, new Vector2(0, -42), new Vector2(840, 40));
        codeField = RuntimeUI.InputField("CodeField", c, "Room code", center, new Vector2(-120, -125), new Vector2(440, 80), 12);
        codeField.onSubmit.AddListener(_ => Join());
        codeField.onValidateInput += (text, index, ch) => char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : '\0';
        joinButton = RuntimeUI.Button("JoinButton", c, "JOIN", center, new Vector2(235, -125), new Vector2(220, 100), Join);

        statusText = RuntimeUI.Text("Status", c, "", 28, center, new Vector2(0, -215), new Vector2(840, 70));
        statusText.color = new Color(1f, 0.85f, 0.4f);

        RuntimeUI.Button("BackButton", c, "BACK", center, new Vector2(-170, -310), new Vector2(300, 90), ClosePanel);
        RuntimeUI.Button("LookButton", c, "MY OFFICER", center, new Vector2(170, -310), new Vector2(300, 90), OpenLook);

        BuildLookPanel(root);

        // Room page: code, who's in, start / leave
        roomPanel = RuntimeUI.Panel("RoomPanel", root, center, Vector2.zero, new Vector2(900, 800), RuntimeUI.PanelColor).gameObject;
        Transform r = roomPanel.transform;
        codeText = RuntimeUI.Text("Code", r, "Room code: ...", 56, center, new Vector2(-90, 310), new Vector2(640, 90));
        RuntimeUI.Button("CopyButton", r, "COPY", center, new Vector2(330, 310), new Vector2(190, 85), CopyCode);
        playersText = RuntimeUI.Text("Players", r, "", 36, center, new Vector2(0, 85), new Vector2(780, 320), TextAlignmentOptions.Top);
        roomStatusText = RuntimeUI.Text("RoomStatus", r, "", 28, center, new Vector2(0, -125), new Vector2(840, 50));
        roomStatusText.color = new Color(1f, 0.85f, 0.4f);
        startButton = RuntimeUI.Button("StartButton", r, "START PATROL", center, new Vector2(0, -220), new Vector2(460, 110), StartGame);
        RuntimeUI.Button("LeaveButton", r, "LEAVE ROOM", center, new Vector2(0, -330), new Vector2(320, 90), Leave);

        connectPanel.SetActive(false);
        roomPanel.SetActive(false);
    }
}
