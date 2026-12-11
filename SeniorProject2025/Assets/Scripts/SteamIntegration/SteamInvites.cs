using UnityEngine;
using UnityEngine.SceneManagement;
#if !DISABLESTEAMWORKS
using Steamworks;
#endif

/// <summary>
/// Steam friend invites for online co-op. Only when the game runs through Steam; otherwise
/// nothing changes and room codes work as before (they're still what Steam sends under the hood).
///
/// While you're in a room, your Steam status carries its code, so friends can pick "Join Game" in
/// their friends list, and INVITE STEAM FRIENDS in the room panel opens Steam's invite window.
/// Accepting an invite (with the game open, or launching it from the invite) opens the co-op
/// screen and joins the room.
/// </summary>
public class SteamInvites : MonoBehaviour
{
    private const string ConnectPrefix = "+join_code";

    /// <summary>A room code from an accepted Steam invite, waiting for the co-op screen.</summary>
    public static string PendingCode { get; private set; }

    private static SteamInvites instance;
    private string presenceCode;

#if !DISABLESTEAMWORKS
    private Callback<GameRichPresenceJoinRequested_t> joinRequested;
#endif

    /// <summary>True when Steam is running and the game is connected to it.</summary>
    public static bool Available
    {
        get
        {
#if !DISABLESTEAMWORKS
            try { return SteamManager.Initialized; }
            catch { return false; }
#else
            return false;
#endif
        }
    }

    /// <summary>Your Steam name, or "" when the game isn't running through Steam.</summary>
    public static string PersonaName
    {
        get
        {
#if !DISABLESTEAMWORKS
            try { return Available ? SteamFriends.GetPersonaName() ?? "" : ""; }
            catch { return ""; }
#else
            return "";
#endif
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        // Launched by accepting an invite: Steam passes the connect string on the command line
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == ConnectPrefix)
                SetPending(args[i + 1]);

        if (!Available)
            return;
        GameObject go = new GameObject("SteamInvites");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<SteamInvites>();
    }

#if !DISABLESTEAMWORKS
    private void OnEnable()
    {
        joinRequested = Callback<GameRichPresenceJoinRequested_t>.Create(OnJoinRequested);
    }

    private void OnDisable()
    {
        joinRequested?.Dispose();
        joinRequested = null;
    }

    // Accepted an invite (or picked Join Game) while the game is running
    private void OnJoinRequested(GameRichPresenceJoinRequested_t e)
    {
        string connect = e.m_rgchConnect ?? "";
        int at = connect.IndexOf(ConnectPrefix, System.StringComparison.Ordinal);
        if (at < 0)
            return;
        SetPending(connect.Substring(at + ConnectPrefix.Length).Trim());
    }
#endif

    private static void SetPending(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
            return;
        if (MultiplayerSession.IsOnline)
        {
            MultiplayerToast.Show("Leave your current room to join a friend's");
            return;
        }
        PendingCode = code;
        if (SceneManager.GetActiveScene().name != MultiplayerSession.MenuScene)
            MultiplayerToast.Show("Steam invite accepted: go to the main menu to join (Play > Co-op)");
    }

    /// <summary>The co-op screen takes the code to join it (once).</summary>
    public static bool TakePendingCode(out string code)
    {
        code = PendingCode;
        PendingCode = null;
        return !string.IsNullOrEmpty(code);
    }

    /// <summary>Opens Steam's invite window for the room you're in.</summary>
    public static void OpenInviteDialog()
    {
#if !DISABLESTEAMWORKS
        string code = MultiplayerSession.Instance != null ? MultiplayerSession.Instance.JoinCode : null;
        if (!Available || string.IsNullOrEmpty(code))
            return;
        SteamFriends.ActivateGameOverlayInviteDialogConnectString(ConnectPrefix + " " + code);
#endif
    }

    // Keeps your Steam status in step with the room you're in
    private void Update()
    {
#if !DISABLESTEAMWORKS
        if (!Available)
            return;
        string code = MultiplayerSession.IsOnline && MultiplayerSession.Instance != null ? MultiplayerSession.Instance.JoinCode : null;
        if (code == presenceCode)
            return;
        presenceCode = code;
        if (string.IsNullOrEmpty(code))
            SteamFriends.ClearRichPresence();
        else
        {
            SteamFriends.SetRichPresence("connect", ConnectPrefix + " " + code);
            SteamFriends.SetRichPresence("status", "On patrol in co-op");
        }
#endif
    }
}
