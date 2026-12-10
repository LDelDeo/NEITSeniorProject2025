#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor-only auto-play check (Tools > Clocked In > Auto Test, or BatchTasks.AutoTest from the
/// command line): starts the game from the menu, walks through the screens (HUD, pause, map,
/// station, officers, progress, every shop and casino game, a casino heist) and saves a screenshot
/// of each to Logs/AutoTest, with every error and exception logged to Logs/AutoTest/log.txt. Then
/// it stops play mode and, if started from the command line, quits the editor.
/// </summary>
public class AutoTest : MonoBehaviour
{
    public const string FlagFile = "Library/autotest.flag";
    private const string OutDir = "Logs/AutoTest"; // Unity empties Temp when it quits

    private readonly Dictionary<string, int> errorCounts = new Dictionary<string, int>();
    private readonly StringBuilder log = new StringBuilder();
    private bool quitAfter;
    private string step = "start";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (!File.Exists(FlagFile))
            return;
        string flag = File.ReadAllText(FlagFile);
        File.Delete(FlagFile);
        var go = new GameObject("AutoTest");
        DontDestroyOnLoad(go);
        go.AddComponent<AutoTest>().quitAfter = flag.Contains("quit");
    }

    private void Awake()
    {
        if (Directory.Exists(OutDir)) Directory.Delete(OutDir, true);
        Directory.CreateDirectory(OutDir);
        Application.logMessageReceived += OnLog;
    }

    private void OnDestroy() => Application.logMessageReceived -= OnLog;

    private void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Log)
            return;
        string key = type + ": " + message;
        if (errorCounts.TryGetValue(key, out int n)) { errorCounts[key] = n + 1; return; }
        errorCounts[key] = 1;
        log.AppendLine($"[{step}] {key}\n{stack}");
    }

    private void Note(string s)
    {
        log.AppendLine($"[{step}] NOTE {s}");
        Debug.Log("[AutoTest] " + s);
    }

    private IEnumerator Start()
    {
        yield return Wait(4f);
        yield return Shot("01_menu");
        Note("menu flyover running: " + (FindFirstObjectByType<MenuFlyover>() != null) + ", camera at " + (Camera.main != null ? Camera.main.transform.position.ToString() : "no main camera"));
        yield return Wait(8f);
        yield return Shot("01b_menu_flyover");
        yield return Wait(20f);
        yield return Shot("01c_menu_flyover");
        // Around the rest of the lap, to catch the camera running into buildings
        for (int i = 0; i < 4; i++)
        {
            yield return Wait(25f);
            yield return Shot("01" + (char)('d' + i) + "_menu_flyover");
        }

        step = "load city";
        LoadingScreenManager.Load(MultiplayerSession.GameScene);
        float t = 0f;
        while (SceneManager.GetActiveScene().name != MultiplayerSession.GameScene && t < 90f) { t += Time.unscaledDeltaTime; yield return null; }
        yield return Wait(12f);
        step = "city";
        if (LocalPlayer.Transform != null) { Note($"player starts at {LocalPlayer.Transform.position}"); BelowCityCheck("player at start", LocalPlayer.Transform.position); }
        yield return Shot("02_city_hud");

        // Look around a bit
        Transform me = LocalPlayer.Transform;
        if (me != null)
            for (int i = 0; i < 3; i++)
            {
                me.Rotate(0f, 120f, 0f);
                yield return Wait(1.5f);
                yield return Shot("03_look_" + i);
            }

        // The same street at four times of day, for judging the lighting
        LightingManager lighting = FindFirstObjectByType<LightingManager>();
        if (me != null && lighting != null)
        {
            float was = lighting.TimeOfDay;
            Camera mc = Camera.main;
            var mcd = mc != null ? mc.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() : null;
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Light sunLight = RenderSettings.sun;
            Note("shadows: camera " + (mc != null ? mc.name : "none") + " renderShadows=" + (mcd != null ? mcd.renderShadows.ToString() : "no data")
                 + ", pipeline " + (urp != null ? urp.name + " dist " + urp.shadowDistance + " cascades " + urp.shadowCascadeCount : "none")
                 + ", sun " + (sunLight != null ? sunLight.name + " " + sunLight.shadows + " strength " + sunLight.shadowStrength + " enabled " + sunLight.isActiveAndEnabled : "none")
                 + ", quality " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " shadows " + QualitySettings.shadows);
            me.Rotate(0f, 240f, 0f);
            float[] times = { 0.3f, 0.5f, 0.72f, 0.92f };
            string[] names = { "morning", "noon", "dusk", "night" };
            for (int i = 0; i < times.Length; i++)
            {
                lighting.TimeOfDay = times[i];
                yield return Wait(1.5f);
                yield return Shot("30_" + i + "_" + names[i]);
                Note(names[i] + ": sun " + (sunLight != null ? sunLight.color + " x" + sunLight.intensity + " dir " + sunLight.transform.forward : "-") + ", ambient sky " + RenderSettings.ambientSkyColor + " eq " + RenderSettings.ambientEquatorColor + " ground " + RenderSettings.ambientGroundColor + " mode " + RenderSettings.ambientMode);
            }
            lighting.TimeOfDay = was;
            me.Rotate(0f, 120f, 0f);
            yield return Wait(0.5f);
        }

        step = "pause";
        PauseMenu pause = FindFirstObjectByType<PauseMenu>();
        if (pause != null)
        {
            pause.SendMessage("Pause", SendMessageOptions.DontRequireReceiver);
            yield return Wait(1f);
            yield return Shot("04_pause");
            pause.Resume();
            yield return Wait(0.5f);
        }
        else Note("no PauseMenu");

        step = "map";
        PlayerMap map = LocalPlayer.Map;
        if (map != null)
        {
            map.isMapOpen = true;
            yield return Wait(1.5f);
            yield return Shot("05_map");
            map.isMapOpen = false;
            yield return Wait(0.5f);
        }
        else Note("no PlayerMap");

        step = "station";
        StationScreen.Open();
        yield return Wait(1f);
        yield return Shot("06_station");
        StationScreen.Close();
        yield return Wait(0.5f);

        step = "officers";
        OfficersScreen.Open();
        yield return Wait(1f);
        yield return Shot("07_officers");
        OfficersScreen.Close();
        yield return Wait(0.5f);

        step = "progress";
        // Opened from the pause menu, the way the CAREER button does it
        if (pause != null) pause.SendMessage("Pause", SendMessageOptions.DontRequireReceiver);
        yield return Wait(0.3f);
        ProgressScreen.Open();
        yield return Wait(1f);
        yield return Shot("08_progress");
        ProgressScreen.Close();
        if (pause != null) pause.Resume();
        yield return Wait(0.5f);

        string[] overlays = { "CamoShop", "CarShop", "UpgradeStoreScene", "BlackJackScene", "RouletteScene", "SlotMachineScene", "RideTheBusScene" };
        for (int i = 0; i < overlays.Length; i++)
        {
            step = overlays[i];
            OnlineOverlay.Open(overlays[i]);
            t = 0f;
            while (OnlineOverlay.IsOpen && !SceneManager.GetSceneByName(overlays[i]).isLoaded && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(3f);
            yield return Shot($"{10 + i}_{overlays[i]}");
            OnlineOverlay.TryClose();
            t = 0f;
            while (OnlineOverlay.IsOpen && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(1f);
        }
        step = "back in city";
        yield return Shot("19_city_after_shops");

        step = "heist";
        CrimeSpawner spawner = CrimeSpawner.Instance;
        GameObject heist = spawner != null ? CasinoHeist.Build(12345, spawner) : null;
        if (heist != null)
        {
            yield return Wait(2.5f);
            yield return WorldShot("20_heist_orcs", heist.transform);
            Destroy(heist);
        }
        else Note("couldn't build a heist");

        step = "idle";
        yield return Wait(20f); // let the city run: crimes, traffic, NPCs
        yield return Shot("21_city_later");

        step = "car";
        EnterCarScript car = LocalPlayer.Car;
        if (car != null)
        {
            car.SendMessage("EnterCar", SendMessageOptions.DontRequireReceiver);
            yield return Wait(2f);
            yield return Shot("22_in_car");
            if (car.isInCar) car.ExitCar();
            yield return Wait(1f);
        }
        else Note("no car");

        step = "world check";
        WorldCheck();
        Finish();
    }

    // Things standing wrong after the city has run a while: cars on their side or roof, cars or
    // people with no ground under them (fell through), walkers off the NavMesh
    private void WorldCheck()
    {
        int cars = 0, tipped = 0, falling = 0;
        foreach (NPCCarRoute car in NPCCarRoute.All)
        {
            if (car == null || !car.isActiveAndEnabled) continue;
            cars++;
            if (car.transform.up.y < 0.6f) { tipped++; Note($"car {car.name} tipped over at {car.transform.position} (up {car.transform.up})"); }
            if (!HasGround(car.transform.position)) { falling++; Note($"car {car.name} has no ground under it at {car.transform.position}"); }
        }
        int agents = 0, offMesh = 0;
        foreach (UnityEngine.AI.NavMeshAgent a in FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None))
        {
            if (!a.isActiveAndEnabled) continue;
            agents++;
            if (!a.isOnNavMesh) { offMesh++; if (offMesh <= 8) Note($"walker {a.name} off the NavMesh at {a.transform.position}"); }
            if (!HasGround(a.transform.position)) Note($"walker {a.name} has no ground under it at {a.transform.position}");
        }
        Transform me = LocalPlayer.Transform;
        if (me != null && !HasGround(me.position)) Note($"player has no ground under them at {me.position}");
        if (me != null) BelowCityCheck("player", me.position);
        Note($"traffic {cars} cars, {tipped} tipped, {falling} falling; walkers {agents}, {offMesh} off the NavMesh");
    }

    // Under the city's terrain (fell through it, or spawned below it)
    private void BelowCityCheck(string who, Vector3 p)
    {
        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null) return;
        float ground = terrain.SampleHeight(p) + terrain.transform.position.y;
        string standing = Physics.Raycast(p + Vector3.up, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore) ? hit.collider.name : "nothing";
        if (p.y < ground - 1.5f) Note($"{who} is {ground - p.y:0.0} m under the terrain at {p}, standing on {standing}");
    }

    private static bool HasGround(Vector3 p)
    {
        foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 2f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
            if (h.rigidbody == null) return true;
        return false;
    }

    private void Finish()
    {
        step = "end";
        var sb = new StringBuilder();
        sb.AppendLine("Distinct errors: " + errorCounts.Count);
        foreach (var kv in errorCounts) sb.AppendLine($"  x{kv.Value}  {kv.Key}");
        sb.AppendLine();
        sb.Append(log);
        File.WriteAllText(Path.Combine(OutDir, "log.txt"), sb.ToString());
        UnityEditor.EditorApplication.isPlaying = false;
        if (quitAfter)
            UnityEditor.EditorApplication.delayCall += () => UnityEditor.EditorApplication.Exit(0);
    }

    private static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    private IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
    }

    // A camera of our own looking at the first wave of a crime, rendered off screen
    private IEnumerator WorldShot(string name, Transform crime)
    {
        var points = new List<Vector3>();
        foreach (MonoBehaviour m in crime.GetComponentsInChildren<MonoBehaviour>())
            if ((m is MeleeOrcEnemy || m is RangedOrcEnemy) && m.gameObject.activeInHierarchy) points.Add(m.transform.position + Vector3.up);
        if (points.Count == 0) { Note("nothing visible in " + crime.name); yield break; }
        Vector3 c = Vector3.zero;
        foreach (Vector3 p in points) c += p;
        c /= points.Count;

        // Stand the player where the picture is taken from, so things that turn to face the player
        // (casino machine names) face this camera too
        Transform me = LocalPlayer.Transform;
        Vector3 back = me != null ? me.position : Vector3.zero;
        if (me != null)
        {
            me.position = c + new Vector3(0f, 2f, -12f);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
        }

        var go = new GameObject("AutoTestCam");
        Camera cam = go.AddComponent<Camera>();
        cam.fieldOfView = 60f;
        go.transform.position = c + new Vector3(0f, 3f, -12f);
        go.transform.LookAt(c + Vector3.up);
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt;
        yield return new WaitForEndOfFrame();
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
        cam.targetTexture = null;
        Destroy(rt);
        Destroy(go);
        if (me != null)
        {
            me.position = back;
            Physics.SyncTransforms();
        }
    }
}
#endif
