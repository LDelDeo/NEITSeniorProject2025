using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Two-player co-op test, for builds started from the command line (does nothing otherwise):
///   ClockedIn.exe -coopTest host -coopDir C:\some\folder
///   ClockedIn.exe -coopTest join -coopDir C:\some\folder
/// The host makes a room and writes its code to code.txt; the joiner reads it and joins. Both play a
/// short scripted session (meet up, crimes, a cleared crime, screens, a shop overlay, chat) and write
/// screenshots plus a log of notes and errors to their own subfolder, then quit.
/// </summary>
public class CoopAutoTest : MonoBehaviour
{
    private string role, dir, outDir;
    private readonly StringBuilder log = new StringBuilder();
    private readonly Dictionary<string, int> errors = new Dictionary<string, int>();
    private string step = "start";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        string role = null, dir = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-coopTest") role = args[i + 1];
            if (args[i] == "-coopDir") dir = args[i + 1];
        }
        if (role == null || dir == null)
            return;
        var go = new GameObject("CoopAutoTest");
        DontDestroyOnLoad(go);
        var t = go.AddComponent<CoopAutoTest>();
        t.role = role;
        t.dir = dir;
    }

    private void Awake() => Application.logMessageReceived += OnLog;
    private void OnDestroy() => Application.logMessageReceived -= OnLog;

    private void OnLog(string msg, string stack, LogType type)
    {
        if (type == LogType.Log) return;
        if (msg.Contains("SteamAPI_Init")) return;
        string key = type + ": " + msg;
        errors[key] = errors.TryGetValue(key, out int n) ? n + 1 : 1;
        if (n == 0) log.AppendLine($"[{step}] {key}\n{stack}");
    }

    private void Note(string s)
    {
        log.AppendLine($"[{Time.realtimeSinceStartup:0}s {step}] NOTE {s}");
        Flush();
    }

    private void Flush()
    {
        var sb = new StringBuilder("Distinct errors/warnings: " + errors.Count + "\n");
        foreach (var kv in errors) sb.AppendLine($"  x{kv.Value}  {kv.Key}");
        sb.AppendLine().Append(log);
        File.WriteAllText(Path.Combine(outDir, "log.txt"), sb.ToString());
    }

    private static IEnumerator Wait(float s)
    {
        float t = 0f;
        while (t < s) { t += Time.unscaledDeltaTime; yield return null; }
    }

    private IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
    }

    private string CrimeList()
    {
        var names = new List<string>();
        foreach (var f in CrimesHud.Found) if (f.crime != null) names.Add(f.name + "@" + Vector3Int.RoundToInt(f.crime.transform.position));
        names.Sort();
        return names.Count + " [" + string.Join(", ", names) + "]";
    }

    private string Players()
    {
        var sb = new StringBuilder();
        foreach (NetworkPlayer p in NetworkPlayer.All)
            if (p != null) sb.Append($"{(p.IsOwner ? "me" : "other")}@{Vector3Int.RoundToInt(p.transform.position)} ");
        return NetworkPlayer.All.Count + " players: " + sb;
    }

    private IEnumerator Start()
    {
        outDir = Path.Combine(dir, role);
        Directory.CreateDirectory(outDir);
        string codeFile = Path.Combine(dir, "code.txt");
        bool host = role == "host";
        Note("role " + role + ", screen " + Screen.width + "x" + Screen.height);

        // Main menu
        float t = 0f;
        while (MultiplayerSession.Instance == null && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
        yield return Wait(4f);
        step = "lobby";
        MultiplayerSession session = MultiplayerSession.Instance;
        if (session == null) { Note("no MultiplayerSession"); yield return Quit(); yield break; }

        if (host)
        {
            if (File.Exists(codeFile)) File.Delete(codeFile);
            var task = session.HostAsync("Test patrol", false);
            while (!task.IsCompleted) yield return null;
            Note("host: " + task.Result + ", code " + session.JoinCode);
            if (!task.Result) { yield return Quit(); yield break; }
            File.WriteAllText(codeFile, session.JoinCode);
            t = 0f;
            while (NetworkManager.Singleton.ConnectedClientsIds.Count < 2 && t < 180f) { t += Time.unscaledDeltaTime; yield return null; }
            Note($"host: {NetworkManager.Singleton.ConnectedClientsIds.Count} connected after {t:0}s");
            yield return Shot("01_lobby");
            yield return Wait(2f);
            session.StartGame();
        }
        else
        {
            t = 0f;
            while (!File.Exists(codeFile) && t < 180f) { t += Time.unscaledDeltaTime; yield return null; }
            if (!File.Exists(codeFile)) { Note("join: no code"); yield return Quit(); yield break; }
            string code = File.ReadAllText(codeFile).Trim();
            var task = session.JoinAsync(code);
            while (!task.IsCompleted) yield return null;
            Note("join " + code + ": " + task.Result);
            if (!task.Result) { yield return Quit(); yield break; }
            yield return Wait(2f);
            yield return Shot("01_lobby");
        }

        // Into the city together
        step = "load city";
        t = 0f;
        while (SceneManager.GetActiveScene().name != MultiplayerSession.GameScene && t < 120f) { t += Time.unscaledDeltaTime; yield return null; }
        yield return Wait(12f);
        Note($"in city: {Players()}");
        Note($"crimes: {CrimeList()}");
        var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
        int agents = 0, onMesh = 0;
        foreach (var a in FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None)) { agents++; if (a.isOnNavMesh) onMesh++; }
        Note($"navmesh: {tri.vertices.Length} vertices, {onMesh}/{agents} agents on it");
        yield return Shot("02_city_start");

        // Meet up: the joiner walks over to the host
        step = "meet";
        NetworkPlayer other = null;
        foreach (NetworkPlayer p in NetworkPlayer.All) if (p != null && !p.IsOwner) other = p;
        if (!host && other != null && LocalPlayer.Transform != null)
        {
            Vector3 to = other.transform.position + other.transform.forward * 4f + Vector3.up * 0.5f;
            LocalPlayer.Transform.position = to;
            LocalPlayer.Transform.LookAt(new Vector3(other.transform.position.x, LocalPlayer.Transform.position.y, other.transform.position.z));
            Physics.SyncTransforms();
        }
        yield return Wait(4f);
        foreach (NetworkPlayer p in NetworkPlayer.All) if (p != null && !p.IsOwner) other = p;
        if (host && other != null && LocalPlayer.Transform != null)
        {
            LocalPlayer.Transform.LookAt(new Vector3(other.transform.position.x, LocalPlayer.Transform.position.y, other.transform.position.z));
        }
        yield return Wait(2f);
        Note($"met up: {Players()}");
        yield return Shot("03_meet");

        // Crimes stay the same on both sides for a while
        step = "crimes";
        for (int i = 0; i < 3; i++)
        {
            yield return Wait(10f);
            Note($"crimes {i}: {CrimeList()}");
        }
        yield return Shot("04_crimes_hud");

        // The joiner clears the nearest crime, the way the game does when it's done
        step = "clear";
        if (!host)
        {
            CrimeCompletion completion = FindFirstObjectByType<CrimeCompletion>();
            GameObject target = null; int tier = 1; string name = "";
            foreach (var f in CrimesHud.Found) if (f.crime != null && f.tier <= 2) { target = f.crime; tier = f.tier; name = f.name; break; }
            if (completion != null && target != null)
            {
                LocalPlayer.Transform.position = target.transform.position + Vector3.right * 3f + Vector3.up;
                Physics.SyncTransforms();
                yield return Wait(2f);
                int credits = LocalPlayer.Data != null ? LocalPlayer.Data.credits : -1;
                completion.CrimeStopped(tier == 1 ? completion.tierOneXP : completion.tierTwoXP, tier == 1 ? completion.tierOneCredits : completion.tierTwoCredits, false, tier, target);
                yield return Wait(1.5f);
                yield return Shot("05_cleared_card");
                Note($"join cleared {name} (tier {tier}): credits {credits} -> {(LocalPlayer.Data != null ? LocalPlayer.Data.credits : -1)}");
                Note("target has CrimeInstance: " + (target != null && target.GetComponent<CrimeInstance>() != null) + ", scene " + (target != null ? target.scene.name : "-"));
                if (target != null) Destroy(target); // the crime goes away, the way each crime script ends it
                foreach (CrimeStoppedCard card in FindObjectsByType<CrimeStoppedCard>(FindObjectsSortMode.None)) card.SendMessage("Close", SendMessageOptions.DontRequireReceiver);
            }
            else Note("join: nothing to clear");
        }
        yield return Wait(6f);
        Note($"after clear: {CrimeList()}");
        yield return Shot("06_after_clear");

        // Chat
        step = "chat";
        if (host) ChatBox.Ensure();
        yield return Wait(1f);
        yield return Shot("07_chat");

        // Screens
        step = "screens";
        if (LocalPlayer.Map != null) { LocalPlayer.Map.isMapOpen = true; yield return Wait(1.5f); yield return Shot("08_map"); LocalPlayer.Map.isMapOpen = false; yield return Wait(0.5f); }
        StationScreen.Open(); yield return Wait(1.5f); yield return Shot("09_station"); StationScreen.Close(); yield return Wait(0.5f);
        OfficersScreen.Open(); yield return Wait(1.5f); yield return Shot("10_officers"); OfficersScreen.Close(); yield return Wait(0.5f);
        PauseMenu pause = FindFirstObjectByType<PauseMenu>();
        if (pause != null) { pause.SendMessage("Pause", SendMessageOptions.DontRequireReceiver); yield return Wait(1f); yield return Shot("11_pause"); pause.Resume(); yield return Wait(0.5f); }

        // A shop on top of the shared city (the joiner only), while the host keeps playing
        step = "overlay";
        if (!host)
        {
            OnlineOverlay.Open("CarShop");
            t = 0f;
            while (!SceneManager.GetSceneByName("CarShop").isLoaded && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(3f);
            yield return Shot("12_carshop_online");
            OnlineOverlay.TryClose();
            t = 0f;
            while (OnlineOverlay.IsOpen && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(2f);
            Note($"back from shop: {Players()}");
            for (int k = 0; k < 4; k++) { yield return Wait(2f); Note($"after shop +{2 * k + 2}s: {Players()}"); }
        }
        else { for (int k = 0; k < 10; k++) { yield return Wait(2f); Note($"while joiner shops: {Players()}"); } }
        yield return Shot("13_after_overlay");

        // The host drives; the joiner watches
        step = "car";
        EnterCarScript car = LocalPlayer.Car;
        if (host && car != null)
        {
            car.SendMessage("EnterCar", SendMessageOptions.DontRequireReceiver);
            yield return Wait(3f);
        }
        else yield return Wait(3f);
        foreach (NetworkPlayer p in NetworkPlayer.All) if (p != null && !p.IsOwner) other = p;
        if (!host && other != null && LocalPlayer.Transform != null)
            LocalPlayer.Transform.LookAt(new Vector3(other.transform.position.x, LocalPlayer.Transform.position.y, other.transform.position.z));
        yield return Wait(2f);
        yield return Shot("14_car");
        if (host && car != null && car.isInCar) car.ExitCar();

        // A minute of play, then wrap up
        step = "idle";
        float fpsSum = 0f; int frames = 0;
        t = 0f;
        while (t < 30f) { t += Time.unscaledDeltaTime; fpsSum += 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime); frames++; yield return null; }
        Note($"avg fps over 30s: {fpsSum / Mathf.Max(1, frames):0}");
        Note($"end: {Players()} crimes {CrimeList()}");
        yield return Shot("15_end");

        // Host leaves last so the joiner sees a clean ending
        step = "leave";
        if (host)
        {
            t = 0f;
            while (NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClientsIds.Count > 1 && t < 60f) { t += Time.unscaledDeltaTime; yield return null; }
        }
        var leave = session.LeaveAsync();
        while (!leave.IsCompleted) yield return null;
        yield return Wait(2f);
        Note("left");
        yield return Quit();
    }

    private IEnumerator Quit()
    {
        Flush();
        yield return Wait(1f);
        Application.Quit();
    }
}
