using System;
using System.Text;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hosting, joining and leaving online co-op rooms.
///
/// Uses the Unity Multiplayer Services "Sessions" API: one call creates a Lobby + Relay allocation,
/// gives back a short room code and starts Netcode for GameObjects as host. Joining by code starts
/// Netcode as a client. Relay means nobody has to port-forward.
///
/// The host loads MainScene through Netcode's scene manager, so everyone in the room follows.
/// Lives on its own DontDestroyOnLoad object, created the first time something asks for it.
/// </summary>
public class MultiplayerSession : MonoBehaviour
{
    public const int MaxPlayers = 4;
    public const int MaxNameLength = 16;
    public const string GameScene = "MainScene";
    public const string MenuScene = "MainMenu";

    // Made by "Clocked In > Multiplayer > Set Up Multiplayer" in the editor
    private const string NetworkManagerResource = "Multiplayer/NetworkManager";
    private const string NameKey = "OnlinePlayerName";

    private static MultiplayerSession instance;

    public static MultiplayerSession Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject go = new GameObject("MultiplayerSession");
                instance = go.AddComponent<MultiplayerSession>();
                DontDestroyOnLoad(go);
            }
            return instance;
        }
    }

    /// <summary>True while this game is connected to (or hosting) an online room.</summary>
    public static bool IsOnline
    {
        get
        {
            NetworkManager nm = NetworkManager.Singleton;
            return nm != null && nm.IsListening;
        }
    }

    public static bool IsHost => IsOnline && NetworkManager.Singleton.IsServer;

    /// <summary>0 for the host, 1-3 for the others. Used to spread players out at spawn and to colour them.</summary>
    public static int LocalSlot => IsOnline ? (int)(NetworkManager.Singleton.LocalClientId % MaxPlayers) : 0;

    public static string PlayerName
    {
        get
        {
            string saved = CleanName(GameSave.GetString(NameKey, ""));
            if (!string.IsNullOrEmpty(saved))
                return saved;
            // Not picked yet: your Steam name when the game runs through Steam, else "Player"
            string steam = CleanName(SteamInvites.PersonaName);
            return string.IsNullOrEmpty(steam) ? "Player" : steam;
        }
        set
        {
            GameSave.SetString(NameKey, CleanName(value));
            GameSave.Save();
        }
    }

    public ISession Session { get; private set; }
    public string JoinCode => Session?.Code;
    public bool IsBusy { get; private set; }

    /// <summary>Shown on the menu after being sent back to it (host left, connection lost...).</summary>
    public static string LastDisconnectReason;

    /// <summary>Set when the host tells us it's closing the room (so we can say so instead of "connection lost").</summary>
    public static bool HostEndedGame;

    /// <summary>Status text for the menu ("Connecting...", errors).</summary>
    public event Action<string> StatusChanged;

    private bool leavingOnPurpose;
    // Netcode can report "stopped" a frame or two after Shutdown(); don't treat that as a dropped connection
    private float ignoreStopUntil;
    private const float LeaveGraceSeconds = 2f;
    private NetworkManager hookedManager;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    // ---------------------------------------------------------------- Host / Join / Leave

    public const int MaxRoomNameLength = 24;

    /// <summary>Host with the default name, private (join by code only).</summary>
    public Task<bool> HostAsync() => HostAsync(null, false);

    /// <summary>Host a room. Public rooms show in everyone's PUBLIC ROOMS list; private ones are
    /// code-only. Either way the room code works.</summary>
    public async Task<bool> HostAsync(string roomName, bool isPublic)
    {
        if (IsBusy || IsOnline)
            return false;

        IsBusy = true;
        try
        {
            SetStatus("Creating room...");
            if (!await PrepareAsync())
                return false;

            roomName = CleanRoomName(roomName);
            SessionOptions options = new SessionOptions
            {
                Name = roomName,
                MaxPlayers = MaxPlayers,
                IsPrivate = !isPublic
            }.WithRelayNetwork();
            RoomName = roomName;
            RoomIsPublic = isPublic;

            Session = await MultiplayerService.Instance.CreateSessionAsync(options);
            SetStatus("");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SetStatus("Couldn't create a room: " + FriendlyError(e));
            await CleanUpAfterFailure();
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> JoinAsync(string code)
    {
        if (IsBusy || IsOnline)
            return false;

        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
        {
            SetStatus("Type the room code first.");
            return false;
        }

        IsBusy = true;
        try
        {
            SetStatus("Joining room " + code + "...");
            if (!await PrepareAsync())
                return false;

            Session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            RoomName = null;
            RoomIsPublic = false;
            SetStatus("Joined! Waiting for the host to start...");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SetStatus("Couldn't join: " + FriendlyError(e));
            await CleanUpAfterFailure();
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Name and visibility of the room you're in (as host; joiners see the name they picked).</summary>
    public static string RoomName { get; private set; }
    public static bool RoomIsPublic { get; private set; }

    public static string CleanRoomName(string raw)
    {
        string name = (raw ?? "").Trim();
        if (name.Length == 0)
            name = PlayerName + "'s patrol";
        if (name.Length > MaxRoomNameLength)
            name = name.Substring(0, MaxRoomNameLength);
        return name;
    }

    /// <summary>Public rooms with space, newest first. Empty if the services can't be reached.</summary>
    public async Task<System.Collections.Generic.IList<ISessionInfo>> QueryPublicAsync()
    {
        if (IsBusy || IsOnline)
            return new System.Collections.Generic.List<ISessionInfo>();
        try
        {
            if (!await PrepareAsync())
                return new System.Collections.Generic.List<ISessionInfo>();
            QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions());
            var list = new System.Collections.Generic.List<ISessionInfo>();
            if (results != null && results.Sessions != null)
                foreach (ISessionInfo info in results.Sessions)
                    if (info != null && !info.IsLocked && !info.HasPassword && info.AvailableSlots > 0)
                        list.Add(info);
            list.Sort((a, b) => b.Created.CompareTo(a.Created));
            return list;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SetStatus("Couldn't load public rooms: " + FriendlyError(e));
            return new System.Collections.Generic.List<ISessionInfo>();
        }
    }

    /// <summary>Join a room from the PUBLIC ROOMS list.</summary>
    public async Task<bool> JoinByIdAsync(string sessionId, string roomName)
    {
        if (IsBusy || IsOnline || string.IsNullOrEmpty(sessionId))
            return false;

        IsBusy = true;
        try
        {
            SetStatus("Joining " + roomName + "...");
            if (!await PrepareAsync())
                return false;

            Session = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId);
            RoomName = roomName;
            RoomIsPublic = true;
            SetStatus("Joined! Waiting for the host to start...");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SetStatus("Couldn't join: " + FriendlyError(e));
            await CleanUpAfterFailure();
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Host only: take everyone in the room into the city.</summary>
    public void StartGame()
    {
        if (!IsHost)
            return;

        NetworkManager.Singleton.SceneManager.LoadScene(GameScene, LoadSceneMode.Single);
    }

    /// <summary>Leave the room (if in one) and go back to the main menu.</summary>
    public async void LeaveToMenu()
    {
        await LeaveAsync();
        LoadMenu();
    }

    public async Task LeaveAsync()
    {
        // Host: tell everyone it's on purpose, and give the message a moment to go out
        if (IsHost && NetworkPlayer.Local != null && NetworkPlayer.Local.IsSpawned && NetworkManager.Singleton.ConnectedClientsIds.Count > 1)
        {
            NetworkPlayer.Local.HostLeavingRpc();
            await Task.Delay(300);
        }
        GameSave.Save(); // co-op progress is safe before anything is torn down

        leavingOnPurpose = true;
        ignoreStopUntil = Time.unscaledTime + LeaveGraceSeconds;
        ISession session = Session;
        Session = null;

        try
        {
            if (session != null)
                await session.LeaveAsync();
        }
        catch (Exception e)
        {
            Debug.LogWarning("Leaving the session failed (already gone?): " + e.Message);
        }

        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening)
            nm.Shutdown();

        ignoreStopUntil = Time.unscaledTime + LeaveGraceSeconds;
        leavingOnPurpose = false;
    }

    // ---------------------------------------------------------------- Scene rules while online

    /// <summary>
    /// Any other scene would pull you out of the shared city. Casino, shops and upgrades open on top of
    /// the city instead (see OnlineOverlay); anything else is blocked while online.
    /// Returns true if the load was blocked.
    /// </summary>
    public static bool BlockSceneLoadIfOnline(string sceneName)
    {
        if (!IsOnline || sceneName == GameScene || sceneName == MenuScene)
            return false;

        MultiplayerToast.Show("Not available in online co-op yet");
        return true;
    }

    // ---------------------------------------------------------------- Internals

    private async Task<bool> PrepareAsync()
    {
        if (!EnsureNetworkManager())
        {
            SetStatus("Multiplayer isn't set up in this build. Run Clocked In > Multiplayer > Set Up Multiplayer in the editor.");
            return false;
        }

        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            // Every launch signs in as its own anonymous player. Otherwise two copies of the game on
            // the same PC (editor + build, or Multiplayer Play Mode) share an ID and can't join each other.
            InitializationOptions options = new InitializationOptions();
            options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 12));
            await UnityServices.InitializeAsync(options);
        }

        while (UnityServices.State == ServicesInitializationState.Initializing)
            await Task.Yield();

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();

        // The city starts everyone on foot; a saved "in car" state would put you in your car on load
        GameSave.SetInt("IsInCar", 0);
        return true;
    }

    private bool EnsureNetworkManager()
    {
        if (NetworkManager.Singleton == null)
        {
            GameObject prefab = Resources.Load<GameObject>(NetworkManagerResource);
            if (prefab == null)
                return false;

            GameObject nmObject = Instantiate(prefab);
            nmObject.name = "NetworkManager";
            DontDestroyOnLoad(nmObject);
        }

        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
            return false;

        if (hookedManager != nm)
        {
            if (hookedManager != null)
                hookedManager.OnClientStopped -= OnClientStopped;
            nm.OnClientStopped += OnClientStopped;
            hookedManager = nm;
        }
        return true;
    }

    // Runs when our own connection ends: we left, the host left, or the connection dropped
    private void OnClientStopped(bool wasHost)
    {
        Session = null;
        CrimeNet.Reset(); // shared crime ids belong to that session
        OnlineOverlay.Reset();
        GameSave.Save(); // keep co-op progress, whatever happened

        bool hostEnded = HostEndedGame;
        HostEndedGame = false;
        if (leavingOnPurpose || Time.unscaledTime < ignoreStopUntil)
            return;

        string serverReason = NetworkManager.Singleton != null ? NetworkManager.Singleton.DisconnectReason : null;
        string reason = !string.IsNullOrEmpty(serverReason) ? serverReason
            : hostEnded ? "The host ended the game. Your co-op progress was saved."
            : wasHost ? "The room was closed."
            : "Lost connection to the room (the host may have left). Your co-op progress was saved.";

        if (SceneManager.GetActiveScene().name != MenuScene)
        {
            LastDisconnectReason = reason;
            LoadMenu();
        }
        else
        {
            SetStatus(reason);
        }
    }

    /// <summary>Host: remove a player from the room. They can rejoin with the code.</summary>
    public void Kick(ulong clientId, string playerName)
    {
        if (!IsHost || clientId == NetworkManager.ServerClientId)
            return;
        NetworkManager.Singleton.DisconnectClient(clientId, "You were removed from the room by the host.");
        MultiplayerToast.Show(playerName + " was removed from the room");
    }

    private async Task CleanUpAfterFailure()
    {
        try
        {
            await LeaveAsync();
        }
        catch (Exception e)
        {
            Debug.LogWarning(e.Message);
        }
    }

    private static void LoadMenu()
    {
        Time.timeScale = 1f;
        LoadingScreenManager.Load(MenuScene);
    }

    private void SetStatus(string text)
    {
        StatusChanged?.Invoke(text);
    }

    private static string FriendlyError(Exception e)
    {
        string message = e.Message ?? "";
        string lower = message.ToLowerInvariant();

        if (lower.Contains("not found") || lower.Contains("invalid") && lower.Contains("code"))
            return "no room with that code.";
        if (lower.Contains("full"))
            return "that room is full.";
        if (lower.Contains("project") || lower.Contains("cloud"))
            return "this project isn't linked to Unity Cloud (see the setup steps).";
        if (lower.Contains("network") || lower.Contains("timeout") || lower.Contains("connect"))
            return "check your internet connection.";

        return message.Length > 120 ? message.Substring(0, 120) + "..." : message;
    }

    /// <summary>Keeps names short and plain so they always fit the nameplate and the network string.</summary>
    public static string CleanName(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return "";

        StringBuilder sb = new StringBuilder(MaxNameLength);
        foreach (char c in raw.Trim())
        {
            if (sb.Length >= MaxNameLength)
                break;
            if (c >= 32 && c < 127)
                sb.Append(c);
        }
        return sb.ToString().Trim();
    }
}
