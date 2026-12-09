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
    // A narrow column on the right: each player is a small card (name, then stats, then buttons)
    private const float LineHeight = 32f;
    private const float ButtonHeight = 38f;
    private const float CardGap = 10f;
    private const float PanelWidth = 380f;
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

        codeText = RuntimeUI.Text("Code", panel, "", 26, new Vector2(0.5f, 1f), new Vector2(0f, -30f),
            new Vector2(PanelWidth - 30f, 40f));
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
        float width = PanelWidth - 30f;
        foreach (NetworkPlayer p in players)
        {
            bool showFlip = showButtons && !p.IsOwner;
            bool kick = showKick && !p.IsOwner;
            float cardHeight = LineHeight * 2f + (showFlip || kick ? ButtonHeight + 6f : 0f) + 8f;

            Image card = RuntimeUI.Panel("Card", rowsRoot, new Vector2(0.5f, 1f), new Vector2(0f, -y - cardHeight * 0.5f),
                new Vector2(width, cardHeight), new Color(1f, 1f, 1f, 0.06f));
            RectTransform row = card.rectTransform;
            rows.Add(row.gameObject);
            Vector2 topLeft = new Vector2(0f, 1f);

            string status = p.IsDead.Value ? "  <color=#ff6666>down</color>"
                : p.InShop.Value ? "  <color=#aaaaaa>(shop)</color>" : "";
            string host = p.OwnerClientId == NetworkManager.ServerClientId ? " <size=70%>(host)</size>" : "";
            string you = p.IsOwner ? " <size=70%>(you)</size>" : "";
            TextMeshProUGUI name = RuntimeUI.Text("Name", row, p.DisplayName + host + you + status,
                24, topLeft, new Vector2(width * 0.5f, -4f - LineHeight * 0.5f), new Vector2(width - 20f, LineHeight), TextAlignmentOptions.Left);
            name.color = p.SlotColor;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;

            TextMeshProUGUI stats = RuntimeUI.Text("Stats", row, "Lv " + p.Level.Value + "   " + p.Health.Value + " HP   $" + p.Credits.Value.ToString("N0"),
                20, topLeft, new Vector2(width * 0.5f, -4f - LineHeight * 1.5f), new Vector2(width - 20f, LineHeight), TextAlignmentOptions.Left);
            stats.color = new Color(1f, 1f, 1f, 0.8f);

            // Buttons under the stats while paused: Flip (coin-flip bet), and Kick for the host
            float by = -4f - LineHeight * 2f - ButtonHeight * 0.5f - 2f;
            float bx = 10f + 60f;
            if (showFlip)
            {
                NetworkPlayer target = p;
                Button flip = RuntimeUI.Button("Flip", row, "Flip", topLeft, new Vector2(bx, by), new Vector2(120f, ButtonHeight),
                    () => CoinFlip.OpenPicker(target));
                flip.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
                bx += 130f;
            }
            if (kick)
            {
                ulong id = p.OwnerClientId;
                string pname = p.DisplayName;
                Button k = RuntimeUI.Button("Kick", row, "Kick", topLeft, new Vector2(bx, by), new Vector2(120f, ButtonHeight),
                    () => MultiplayerSession.Instance.Kick(id, pname));
                k.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
            }
            y += cardHeight + CardGap;
        }

        panel.sizeDelta = new Vector2(PanelWidth, 70f + y);
    }
}
