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
/// It shows a button in the bottom-right corner while the normal main menu is showing.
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
    private Button openButton;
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
    private float rosterTimer;
    private MultiplayerSession session;

    void Start()
    {
        mainMenu = FindFirstObjectByType<Menu>();
        RuntimeUI.EnsureEventSystem();
        BuildUI();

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
            ClosePanel();
        }
    }

    void OnDestroy()
    {
        if (session != null)
            session.StatusChanged -= SetStatus;
    }

    void Update()
    {
        // Only offer the button on the main menu page, not on options/credits/play screens
        bool mainPageShowing = mainMenu == null || mainMenu.mainMenu == null || mainMenu.mainMenu.activeInHierarchy;
        openButton.gameObject.SetActive(!panelOpen && mainPageShowing);

        if (!panelOpen)
            return;

        bool inRoom = MultiplayerSession.IsOnline;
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

    private void OpenPanel()
    {
        panelOpen = true;
        if (mainMenu != null && mainMenu.mainMenu != null)
            mainMenu.mainMenu.SetActive(false);
        nameField.text = MultiplayerSession.PlayerName;
        SetStatus("");
    }

    private void ClosePanel()
    {
        panelOpen = false;
        connectPanel.SetActive(false);
        roomPanel.SetActive(false);
        if (mainMenu != null && mainMenu.mainMenu != null)
            mainMenu.mainMenu.SetActive(true);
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

        // Sized to match the main menu buttons (their canvas is 800x600, this one is 1920x1080)
        openButton = RuntimeUI.Button("OnlineCoopButton", root, "ONLINE CO-OP", new Vector2(1f, 0f), new Vector2(-250, 90), new Vector2(420, 110), OpenPanel);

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

        RuntimeUI.Button("BackButton", c, "BACK", center, new Vector2(0, -310), new Vector2(300, 90), ClosePanel);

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
