using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Online co-op (Phase 5): the room panel. Hold P in the city to see it (Tab is the map), and it's also shown while
/// the pause menu is open. It shows the room code (so friends can join a game already running) and
/// every player's level, name, health and money. While paused, the host also gets a Kick button
/// next to each player.
/// </summary>
public class CoopRoster : MonoBehaviour
{
    private const float RefreshInterval = 0.5f;
    private const float RowHeight = 44f;
    private const float PanelWidth = 680f;
    private const float RightMargin = 30f; // on the right edge, clear of the pause menu in the middle

    private static CoopRoster instance;

    private Canvas canvas;
    private RectTransform panel;
    private TextMeshProUGUI codeText;
    private RectTransform rowsRoot;
    private readonly List<GameObject> rows = new List<GameObject>();
    private float nextRefresh;
    private bool lastShowKick;
    private int lastCount = -1;
    private bool lastPaused;
    private PauseMenu pauseMenu;

    /// <summary>Creates the panel once you're in an online game.</summary>
    public static void Ensure()
    {
        if (instance != null)
            return;
        var go = new GameObject("CoopRoster");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<CoopRoster>();
    }

    void Awake()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("CoopRosterCanvas", 900);
        canvas.transform.SetParent(transform, false);
        RuntimeUI.EnsureEventSystem();

        Image bg = RuntimeUI.Panel("Panel", canvas.transform, new Vector2(1f, 0.85f), Vector2.zero,
            new Vector2(PanelWidth, 120f), RuntimeUI.PanelColor);
        panel = bg.rectTransform;
        panel.pivot = new Vector2(1f, 1f);
        panel.anchoredPosition = new Vector2(-RightMargin, 0f);

        codeText = RuntimeUI.Text("Code", panel, "", 30, new Vector2(0.5f, 1f), new Vector2(0f, -30f),
            new Vector2(PanelWidth - 40f, 40f));
        rowsRoot = RuntimeUI.Rect("Rows", panel, new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(PanelWidth - 40f, 10f));
        rowsRoot.pivot = new Vector2(0.5f, 1f);

        canvas.enabled = false;
    }

    void Update()
    {
        if (!MultiplayerSession.IsOnline)
        {
            instance = null;
            Destroy(gameObject);
            return;
        }

        bool inCity = SceneManager.GetActiveScene().name == MultiplayerSession.GameScene;
        if (pauseMenu == null && inCity)
            pauseMenu = FindFirstObjectByType<PauseMenu>();
        bool paused = pauseMenu != null && pauseMenu.IsPaused;
        bool held = Keyboard.current != null && Keyboard.current.pKey.isPressed && !ChatBox.BlocksKeys;
        bool show = inCity && !OnlineOverlay.IsOpen && (paused || held);

        if (canvas.enabled != show)
        {
            canvas.enabled = show;
            nextRefresh = 0f;
        }
        if (!show)
            return;

        bool showKick = paused && MultiplayerSession.IsHost;
        if (Time.unscaledTime >= nextRefresh || showKick != lastShowKick || paused != lastPaused || NetworkPlayer.All.Count != lastCount)
        {
            lastPaused = paused;
            nextRefresh = Time.unscaledTime + RefreshInterval;
            lastShowKick = showKick;
            lastCount = NetworkPlayer.All.Count;
            Rebuild(showKick, paused);
        }
    }

    private void Rebuild(bool showKick, bool showButtons)
    {
        string code = MultiplayerSession.Instance.JoinCode;
        codeText.text = string.IsNullOrEmpty(code) ? "Online co-op" : "Room code: <b>" + code + "</b>";

        foreach (GameObject row in rows)
            Destroy(row);
        rows.Clear();

        var players = new List<NetworkPlayer>(NetworkPlayer.All);
        players.RemoveAll(p => p == null);
        players.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));

        float y = 0f;
        foreach (NetworkPlayer p in players)
        {
            RectTransform row = RuntimeUI.Rect("Row", rowsRoot, new Vector2(0.5f, 1f), new Vector2(0f, -y - RowHeight * 0.5f),
                new Vector2(PanelWidth - 40f, RowHeight));
            rows.Add(row.gameObject);

            string status = p.IsDead.Value ? "  <color=#ff6666>down</color>"
                : p.InShop.Value ? "  <color=#aaaaaa>(in a shop)</color>" : "";
            string host = p.OwnerClientId == NetworkManager.ServerClientId ? " <size=70%>(host)</size>" : "";
            string you = p.IsOwner ? " <size=70%>(you)</size>" : "";
            TextMeshProUGUI left = RuntimeUI.Text("Name", row, "Lv " + p.Level.Value + "  " + p.DisplayName + host + you + status,
                26, new Vector2(0f, 0.5f), new Vector2(170f, 0f), new Vector2(340f, RowHeight), TextAlignmentOptions.Left);
            left.color = p.SlotColor;

            // Buttons on the right while paused: FLIP (coin-flip bet), and KICK for the host
            bool showFlip = showButtons && !p.IsOwner;
            float buttonsWidth = (showFlip ? 90f : 0f) + (showKick && !p.IsOwner ? 90f : 0f);
            RuntimeUI.Text("Stats", row, p.Health.Value + " HP   $" + p.Credits.Value.ToString("N0"),
                24, new Vector2(1f, 0.5f), new Vector2(-110f - buttonsWidth, 0f), new Vector2(220f, RowHeight), TextAlignmentOptions.Right);

            float bx = -45f;
            if (showKick && !p.IsOwner)
            {
                ulong id = p.OwnerClientId;
                string name = p.DisplayName;
                RuntimeUI.Button("Kick", row, "Kick", new Vector2(1f, 0.5f), new Vector2(bx, 0f), new Vector2(80f, RowHeight - 8f),
                    () => MultiplayerSession.Instance.Kick(id, name));
                bx -= 90f;
            }
            if (showFlip)
            {
                NetworkPlayer target = p;
                RuntimeUI.Button("Flip", row, "Flip", new Vector2(1f, 0.5f), new Vector2(bx, 0f), new Vector2(80f, RowHeight - 8f),
                    () => CoinFlip.OpenPicker(target));
            }
            y += RowHeight;
        }

        panel.sizeDelta = new Vector2(PanelWidth, 80f + y);
    }
}
