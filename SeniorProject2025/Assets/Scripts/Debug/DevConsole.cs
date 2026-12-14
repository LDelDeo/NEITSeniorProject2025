using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hidden testing console. Ctrl + Shift + F10 in the city opens it; it asks for a password first
/// (only its SHA-256 hash is in the build). Type "help" for the commands: money, xp, level, cars,
/// camos, shields, upgrades, station, clean, siege, heal, ammo, dev, crime. Unlocked until the game closes.
/// </summary>
public class DevConsole : MonoBehaviour
{
    // SHA-256 of the password (lowercase hex). To change it, hash the new one and paste it here.
    private const string PasswordHash = "f9817c14b57b05f91b8a746c23cef5a7c25bd19b9a393ccf6c8debdf2065da6c";

    private static bool unlocked;

    private static DevConsole instance;
    private static int closedFrame = -1;

    /// <summary>The console is open (or closed this frame): other shortcuts (career, chat, map, pause) wait.</summary>
    public static bool BlocksKeys => (instance != null && instance.open) || closedFrame == Time.frameCount;

    private Canvas canvas;
    private TMP_InputField input;
    private TextMeshProUGUI log;
    private readonly List<string> lines = new List<string>();
    private bool open;
    private CursorLockMode oldLock;
    private bool oldVisible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name == MultiplayerSession.GameScene && FindFirstObjectByType<DevConsole>() == null)
            new GameObject("DevConsole").AddComponent<DevConsole>();
    }

    private void Awake() => instance = this;

    private void Update()
    {
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (ctrl && shift && Input.GetKeyDown(KeyCode.F10))
        {
            if (open) Close(); else Open();
            return;
        }
        if (open && Input.GetKeyDown(KeyCode.Escape))
            Close();
    }

    // ---------------------------------------------------------------- Window

    private void Open()
    {
        if (canvas == null)
            Build();
        open = true;
        canvas.gameObject.SetActive(true);
        oldLock = Cursor.lockState;
        oldVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SetPlayer(false);
        if (lines.Count == 0)
            Print(unlocked ? "Console ready. Type help." : "Password:");
        input.contentType = unlocked ? TMP_InputField.ContentType.Standard : TMP_InputField.ContentType.Password;
        input.text = "";
        input.ActivateInputField();
    }

    private void Close()
    {
        open = false;
        closedFrame = Time.frameCount;
        if (canvas != null) canvas.gameObject.SetActive(false);
        Cursor.lockState = oldLock;
        Cursor.visible = oldVisible;
        SetPlayer(true);
    }

    private static void SetPlayer(bool on)
    {
        if (LocalPlayer.Controller != null) LocalPlayer.Controller.enabled = on;
        if (LocalPlayer.Shooting != null) LocalPlayer.Shooting.enabled = on;
    }

    private void OnDestroy()
    {
        if (open) SetPlayer(true);
    }

    private void Build()
    {
        RuntimeUI.EnsureEventSystem();
        canvas = RuntimeUI.CreateOverlayCanvas("DevConsoleCanvas", 400);
        canvas.transform.SetParent(transform, false);
        var panel = RuntimeUI.Panel("Panel", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -260f), new Vector2(1100f, 480f), new Color(0.02f, 0.03f, 0.06f, 0.94f));
        RuntimeUI.Panel("Stripe", panel.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 480f), new Color(1f, 0.84f, 0.3f)).raycastTarget = false;
        TextMeshProUGUI head = RuntimeUI.Text("Head", panel.transform, "DEV CONSOLE", 26, new Vector2(0f, 1f), new Vector2(160f, -26f), new Vector2(280f, 34f), TextAlignmentOptions.Left);
        head.color = new Color(1f, 0.84f, 0.3f);
        head.fontStyle = FontStyles.Bold;
        log = RuntimeUI.Text("Log", panel.transform, "", 20, new Vector2(0.5f, 1f), new Vector2(0f, -230f), new Vector2(1040f, 360f), TextAlignmentOptions.BottomLeft);
        log.richText = true;
        log.raycastTarget = false;
        input = RuntimeUI.InputField("Input", panel.transform, "type a command (help)", new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(1040f, 48f), 120);
        input.onSubmit.AddListener(Submit);
        canvas.gameObject.SetActive(false);
    }

    private void Print(string s)
    {
        lines.Add(s);
        while (lines.Count > 14) lines.RemoveAt(0);
        log.text = string.Join("\n", lines);
    }

    private void Submit(string text)
    {
        input.text = "";
        input.ActivateInputField();
        text = text.Trim();
        if (text.Length == 0)
            return;
        if (!unlocked)
        {
            if (Hash(text) == PasswordHash)
            {
                unlocked = true;
                input.contentType = TMP_InputField.ContentType.Standard;
                Print("<color=#7f7>Unlocked.</color> Type help.");
            }
            else
                Print("<color=#f77>Wrong password.</color>");
            return;
        }
        Print("> " + text);
        try { Run(text.ToLowerInvariant().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries)); }
        catch (System.Exception e) { Print("<color=#f77>" + e.Message + "</color>"); }
    }

    private static string Hash(string s)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] b = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
            var sb = new StringBuilder();
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }
    }

    // ---------------------------------------------------------------- Commands

    private static readonly string[] Cars = { "Law Cruiser", "DelDeau X1", "Hanna-R7", "Morgane GT3", "Colette V9" };
    private static readonly string[] Camos =
    {
        "Default", "Sky Blue", "Matte Lime", "Peony Pink", "Gloss Red", "Magic Purple",
        "Deep Space", "Alien", "Mustafar", "Galaxy", "Dark Vortex",
    };

    private int Num(string[] a, int i, int fallback) => a.Length > i && int.TryParse(a[i], out int n) ? n : fallback;

    private void Run(string[] a)
    {
        PlayerData data = LocalPlayer.Data;
        PlayerStats stats = LocalPlayer.Stats;
        switch (a[0])
        {
            case "help":
                Print("money [n]  xp [n]  level [n]  cars  camos  shields  upgrades  station [1-5]");
                Print("clean (all districts cleaned up)  siege (start the Final Stand)  heal  ammo  dev ([DEV] name tag)  crime [name] (start any crime)  clear  close");
                break;
            case "money":
                data.AddCredits(Num(a, 1, 10000));
                Print("Credits now $" + data.credits.ToString("N0"));
                break;
            case "xp":
                data.AddXP(Num(a, 1, 1000));
                Print("Level " + data.level + ", XP " + data.xp);
                break;
            case "level":
                data.level = Mathf.Clamp(Num(a, 1, data.level + 1), 1, 99);
                data.xp = 0;
                data.CheckLevelUp();
                data.UpdateUI();
                Print("Level " + data.level);
                break;
            case "cars":
                foreach (string c in Cars) GameSave.SetInt("Car_Purchased_" + c, 1);
                GameSave.Save();
                Print("All cars owned (pick them at the garage).");
                break;
            case "camos":
                foreach (string c in Camos) GameSave.SetInt("Camo_Purchased_" + c, 1);
                GameSave.Save();
                Print("All weapon camos owned.");
                break;
            case "shields":
                for (int i = 1; i < ShieldColors.Count; i++) GameSave.SetInt(ShieldColors.PurchasedPrefix + ShieldColors.Names[i], 1);
                GameSave.Save();
                Print("All shield colours owned.");
                break;
            case "upgrades":
                GameSave.SetInt("GunLevel", UpgradeLevels.MaxDamageLevel);
                GameSave.SetInt("BatonLevel", UpgradeLevels.MaxDamageLevel);
                GameSave.SetInt("HealthLevel", UpgradeLevels.MaxHealthLevel);
                GameSave.SetInt("AmmoLevel", UpgradeLevels.MaxAmmoLevel);
                GameSave.Save();
                if (LocalPlayer.Shooting != null) LocalPlayer.Shooting.ReloadUpgrades();
                if (stats != null) { stats.ReloadUpgrades(); stats.health = stats.maxHealth; }
                Print("Skill tree maxed.");
                break;
            case "station":
                GameSave.SetInt("StationLevel", Mathf.Clamp(Num(a, 1, Station.MaxLevel), 1, Station.MaxLevel));
                GameSave.Save();
                Print("Station level " + Station.Level + " (" + Station.Names[Station.Level] + ")");
                break;
            case "clean":
                Districts.DebugCleanAll();
                Print("Every district open and cleaned up.");
                break;
            case "siege":
                Print(StationSiege.DebugStart() ? "Final Stand started." : "Couldn't start it (already running, or no crime spawner).");
                break;
            case "crime":
                CrimeSpawner spawner = FindFirstObjectByType<CrimeSpawner>();
                if (spawner == null) Print("No crime spawner in this scene.");
                else if (a.Length < 2) Print("crime [name]: " + CrimeSpawner.DebugCrimeNames());
                else Print(spawner.DebugSpawn(a[1]));
                break;
            case "dev":
                DevTag.On = !DevTag.On;
                Print(DevTag.On ? "[DEV] tag on: it flashes blue and red in front of your name and chat for everyone in the room." : "[DEV] tag off.");
                break;
            case "heal":
                if (stats != null) stats.health = stats.maxHealth;
                Print("Healed.");
                break;
            case "ammo":
                if (stats != null && LocalPlayer.Shooting != null) stats.bullets = LocalPlayer.Shooting.GetMaxBullets();
                Print("Magazine full.");
                break;
            case "clear":
                lines.Clear();
                log.text = "";
                break;
            case "close":
            case "exit":
                Close();
                break;
            default:
                Print("Unknown command. Type help.");
                break;
        }
    }
}
