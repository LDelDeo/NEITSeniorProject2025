using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Co-op text chat. Press T (or Enter) to type, Enter to send, Escape to cancel. Messages show in
/// the bottom-left corner in the sender's colour and fade after a while. While typing, your keys
/// don't move or control your officer.
/// </summary>
public class ChatBox : MonoBehaviour
{
    private const int MaxLines = 7;
    private const float LineSeconds = 12f;
    private const float FadeSeconds = 1f;
    private const int MaxChars = 100;

    private static ChatBox instance;
    private static int closedFrame = -1;

    /// <summary>True while the chat box is open.</summary>
    public static bool IsTyping => instance != null && instance.typing;

    /// <summary>Other key shortcuts should ignore keys now (typing, or the key that just closed the chat).</summary>
    public static bool BlocksKeys => IsTyping || closedFrame == Time.frameCount || DevConsole.BlocksKeys;

    private Canvas canvas;
    private TMP_InputField field;
    private RectTransform linesRoot;
    private CanvasGroup linesGroup;   // hides lines without deactivating them (TMP needs an active parent)
    private bool typing;
    private int openedFrame;
    private bool openedWithT;

    private class Line { public TextMeshProUGUI text; public float time; public string devTemplate; public bool devRed; }
    private readonly List<Line> lines = new List<Line>();

    public static void Ensure()
    {
        if (instance != null)
            return;
        var go = new GameObject("ChatBox");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ChatBox>();
    }

    void Awake()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("ChatCanvas", 880);
        canvas.transform.SetParent(transform, false);
        RuntimeUI.EnsureEventSystem();

        Vector2 bottomLeft = new Vector2(0f, 0f);
        linesRoot = RuntimeUI.Rect("Lines", canvas.transform, bottomLeft, new Vector2(340f, 350f), new Vector2(640f, 300f));
        linesRoot.pivot = new Vector2(0.5f, 0f);
        linesGroup = linesRoot.gameObject.AddComponent<CanvasGroup>();
        linesGroup.interactable = false;
        linesGroup.blocksRaycasts = false;

        field = RuntimeUI.InputField("ChatInput", canvas.transform, "Say something... (Enter to send)", bottomLeft,
            new Vector2(340f, 310f), new Vector2(640f, 54f), MaxChars);
        field.gameObject.SetActive(false);
    }

    void Update()
    {
        // Back on the main menu (or loading): no chat at all, and old lines are gone
        bool inGame = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == MultiplayerSession.GameScene;
        if (canvas.gameObject.activeSelf != inGame)
        {
            if (!inGame)
            {
                if (typing)
                    Close();
                foreach (Line l in lines)
                    if (l.text != null)
                        Destroy(l.text.gameObject);
                lines.Clear();
            }
            canvas.gameObject.SetActive(inGame);
        }
        if (!inGame)
            return;

        // Offline there's no typing, but police department announcements still show and fade
        bool online = MultiplayerSession.IsOnline;
        if (!online && typing)
            Close();

        Keyboard kb = Keyboard.current;
        if (online && kb != null)
        {
            if (!typing)
            {
                bool open = kb.tKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
                if (open && CanOpen())
                {
                    openedWithT = kb.tKey.wasPressedThisFrame;
                    Open();
                }
            }
            else if (Time.frameCount != openedFrame)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                    Close();
                else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
                {
                    Send(field.text);
                    Close();
                }
            }
        }

        // Settings > Gameplay > Text Chat off: no chat lines either
        bool show = GameSettings.On(GameSettings.Chat);
        // ...and none over the full-screen screens (map, station, officers, career, pause, results card)
        if (!typing && (StationScreen.IsOpen || OfficersScreen.IsOpen || ProgressScreen.IsOpen || SettingsScreen.IsOpen
            || PauseMenu.IsPausedNow || CrimeStoppedCard.AnyOpen || (LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen)))
            show = false;
        linesGroup.alpha = show ? 1f : 0f;

        FadeLines();
    }

    // The T that opened the chat can land in the box a frame later: take it back out
    void LateUpdate()
    {
        if (typing && openedWithT && Time.frameCount - openedFrame <= 3 && (field.text == "t" || field.text == "T"))
        {
            field.text = "";
            openedWithT = false;
        }
    }

    private static bool CanOpen()
    {
        return GameSettings.On(GameSettings.Chat) && LocalPlayer.Transform != null && !PauseMenu.IsPausedNow && !OnlineOverlay.IsOpen && !DevConsole.BlocksKeys;
    }

    private void Open()
    {
        typing = true;
        openedFrame = Time.frameCount;
        field.gameObject.SetActive(true);
        field.text = "";
        field.Select();
        field.ActivateInputField();
    }

    private void Close()
    {
        typing = false;
        closedFrame = Time.frameCount;
        field.DeactivateInputField();
        field.gameObject.SetActive(false);
    }

    private static void Send(string message)
    {
        message = Clean(message);
        if (message.Length == 0 || NetworkPlayer.Local == null)
            return;
        NetworkPlayer.Local.ChatRpc(new Unity.Collections.FixedString128Bytes(message));
    }

    // One line, no formatting tricks, and short enough to send (128 bytes)
    private static string Clean(string message)
    {
        if (string.IsNullOrEmpty(message))
            return "";
        message = message.Replace('\n', ' ').Replace('\r', ' ').Trim();
        message = message.Replace("<", "‹").Replace(">", "›"); // look-alikes, so no rich-text tags
        if (message.Length > MaxChars)
            message = message.Substring(0, MaxChars);
        while (message.Length > 0 && Encoding.UTF8.GetByteCount(message) > 125)
            message = message.Substring(0, message.Length - 1);
        return message;
    }

    // ---------------------------------------------------------------- Showing messages

    public static void OnMessage(NetworkPlayer from, string message)
    {
        Ensure();
        message = Clean(message);
        if (message.Length == 0)
            return;
        string name = from != null ? from.DisplayName : "?";
        string color = from != null ? ColorUtility.ToHtmlStringRGB(from.SlotColor) : "FFFFFF";
        string line = "<color=#" + color + "><b>" + Clean(name) + "</b></color>: " + message;
        if (from != null && from.IsDev.Value)
        {
            // The [DEV] tag flashes: keep the line with a gap for it, filled in as it changes colour
            string template = "{DEV} " + line.Replace("{DEV}", "");
            instance.AddLine(template.Replace("{DEV}", DevTag.Now));
            Line added = instance.lines[instance.lines.Count - 1];
            added.devTemplate = template;
            added.devRed = DevTag.RedNow;
        }
        else
            instance.AddLine(line);
    }

    private static readonly string DeptColor = "4FA3FF";

    /// <summary>A line from the police department (crime feed): shown only here, not sent.</summary>
    public static void Announce(string message)
    {
        Ensure();
        message = message.Replace("<", "‹").Replace(">", "›");
        instance.AddLine("<color=#" + DeptColor + "><b>POLICE DEPT</b></color>: <color=#D8DEE8>" + message + "</color>");
    }

    /// <summary>Tells the whole squad online (everyone sees it once), or just you offline.</summary>
    public static void AnnounceToAll(string message)
    {
        if (MultiplayerSession.IsOnline && NetworkPlayer.Local != null && NetworkPlayer.Local.IsSpawned)
        {
            if (Encoding.UTF8.GetByteCount(message) > 125)
                message = message.Substring(0, Mathf.Min(message.Length, 100));
            NetworkPlayer.Local.AnnounceRpc(new Unity.Collections.FixedString128Bytes(message));
        }
        else
            Announce(message);
    }

    private void AddLine(string text)
    {
        if (lines.Count >= MaxLines)
        {
            Destroy(lines[0].text.gameObject);
            lines.RemoveAt(0);
        }
        TextMeshProUGUI t = RuntimeUI.Text("Line", linesRoot, text, 26, new Vector2(0.5f, 0f), Vector2.zero,
            new Vector2(640f, 36f), TextAlignmentOptions.Left);
        t.textWrappingMode = TextWrappingModes.Normal;
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 200);
        t.raycastTarget = false;
        lines.Add(new Line { text = t, time = Time.unscaledTime });
        Layout();
    }

    // Newest at the bottom
    private void Layout()
    {
        float y = 0f;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            TextMeshProUGUI t = lines[i].text;
            float h = Mathf.Max(32f, t.preferredHeight);
            t.rectTransform.sizeDelta = new Vector2(640f, h);
            t.rectTransform.anchoredPosition = new Vector2(0f, y + h * 0.5f);
            y += h + 2f;
        }
    }

    private void FadeLines()
    {
        float now = Time.unscaledTime;
        foreach (Line line in lines)
        {
            float age = now - line.time;
            float alpha = typing ? 1f : Mathf.Clamp01((LineSeconds - age) / FadeSeconds);
            if (line.devTemplate != null && line.devRed != DevTag.RedNow && alpha > 0f)
            {
                line.devRed = DevTag.RedNow;
                line.text.text = line.devTemplate.Replace("{DEV}", DevTag.Text(line.devRed));
            }
            if (!Mathf.Approximately(line.text.alpha, alpha))
                line.text.alpha = alpha;
        }
    }
}
