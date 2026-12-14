#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    private bool fresh; // a brand-new career instead of the full screen tour
    private bool loadingShots; // just capture the loading screen backgrounds
    private bool crosshairShots; // just capture the crosshair in each state
    private bool menuShots; // the main menu officer card, then the crosshair
    private bool sfxTest; // play each sound effect and measure what reaches the listener
    private bool lookTest; // photograph each enemy and NPC model in the city, close up
    private bool mapTest; // the minimap and big map with officers on duty
    private bool perfTest; // frame time and where it goes, standing in the city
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
        AutoTest at = go.AddComponent<AutoTest>();
        at.quitAfter = flag.Contains("quit");
        at.fresh = flag.Contains("fresh");
        at.loadingShots = flag.Contains("loadshots");
        at.crosshairShots = flag.Contains("xhair");
        at.menuShots = flag.Contains("menushots");
        at.sfxTest = flag.Contains("sfxtest");
        at.lookTest = flag.Contains("looktest");
        at.mapTest = flag.Contains("maptest");
        at.perfTest = flag.Contains("perftest");
        if (at.menuShots) at.crosshairShots = true;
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

    // Why sounds go missing in the city: voices in use, and a plain sound with and without the rest muted
    private IEnumerator SfxDiag()
    {
        var all = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        int playing = all.Count(a => a.isPlaying);
        var cfg = AudioSettings.GetConfiguration();
        Note($"diag: sources {all.Length}, playing {playing}, real voices {cfg.numRealVoices}, virtual {cfg.numVirtualVoices}, dsp {cfg.dspBufferSize}, speaker {cfg.speakerMode}");
        foreach (AudioListener l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
        {
            var filters = l.GetComponents<Behaviour>().Where(b => b is AudioLowPassFilter || b is AudioHighPassFilter || b is AudioReverbFilter || b is AudioEchoFilter || b is AudioDistortionFilter || b is AudioChorusFilter).Select(b => b.GetType().Name + (b.enabled ? "(on)" : "(off)"));
            Note($"diag: listener on {l.name} enabled {l.isActiveAndEnabled} filters [{string.Join(",", filters)}]");
        }
        AudioClip clip = MultiplayerUIStyle.Current.resultsCash;
        var buf = new float[1024];
        for (int pass = 0; pass < 2; pass++)
        {
            var muted = new List<AudioSource>();
            if (pass == 1)
                foreach (AudioSource a in all) if (a != null && a.isPlaying && !a.mute) { a.mute = true; muted.Add(a); }
            yield return Wait(0.5f);
            var go = new GameObject("DiagSound");
            AudioSource s = go.AddComponent<AudioSource>();
            s.spatialBlend = 0f; s.priority = 0; s.clip = clip; s.Play();
            float peak = 0f;
            for (float t = 0f; t < 0.6f; t += Time.unscaledDeltaTime)
            {
                AudioListener.GetOutputData(buf, 0);
                foreach (float v in buf) peak = Mathf.Max(peak, Mathf.Abs(v));
                yield return null;
            }
            Note($"diag: plain sound, {(pass == 1 ? muted.Count + " others muted" : "others playing")}: peak {peak:0.000}, isPlaying {s.isPlaying}, isVirtual {s.isVirtual}");
            Destroy(go);
            foreach (AudioSource a in muted) if (a != null) a.mute = false;
        }
    }

    // Each sound effect in turn: how loud the listener's output gets in the half second after it
    private IEnumerator SfxTest()
    {
        step = "sfx";
        var tests = new (string name, System.Action play)[]
        {
            ("silence", () => { }),
            ("Arrest (Handcuff Click + Arrest Chime)", () => Juice.Arrest(true)),
            ("CrimeCleared (Crime Cleared)", () => Juice.CrimeCleared(false)),
            ("CrimeCleared wrong (Crime Error)", () => Juice.CrimeCleared(true)),
            ("BatonHit", () => Juice.BatonHit(false)),
            ("BatonMiss (BatonMissWhoosh)", () => Juice.BatonMiss()),
            ("TutorialPop", () => Juice.TutorialPop()),
            ("TutorialDone", () => Juice.TutorialDone()),
            ("EventAlert (Event Alert)", () => Juice.EventAlert()),
            ("Purchase", () => Juice.Purchase()),
            ("UiHover", () => UiSounds.Hover()),
        };
        var buf = new float[1024];
        foreach (var (name, play) in tests)
        {
            yield return Wait(0.6f);
            try { play(); } catch (System.Exception e) { Note($"sfx {name}: threw {e.Message}"); continue; }
            float peak = 0f;
            for (float t = 0f; t < 0.6f; t += Time.unscaledDeltaTime)
            {
                AudioListener.GetOutputData(buf, 0);
                foreach (float v in buf) peak = Mathf.Max(peak, Mathf.Abs(v));
                yield return null;
            }
            Note($"sfx {name}: output peak {peak:0.000} (listener volume {AudioListener.volume:0.00})");
        }
    }

    private IEnumerator Start()
    {
        if (lookTest || mapTest || perfTest)
        {
            yield return Wait(3f);
            step = "load city";
            LoadingScreenManager.Load(MultiplayerSession.GameScene);
            float lt = 0f;
            while (SceneManager.GetActiveScene().name != MultiplayerSession.GameScene && lt < 90f) { lt += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(12f);
            if (perfTest) { yield return PerfTest(); yield return SiegeCheck(); } else if (mapTest) yield return MapTest(); else yield return LookTest();
            Finish();
            yield break;
        }

        if (sfxTest)
        {
            yield return Wait(3f);
            yield return SfxTest();
            step = "load city";
            LoadingScreenManager.Load(MultiplayerSession.GameScene);
            float st = 0f;
            while (SceneManager.GetActiveScene().name != MultiplayerSession.GameScene && st < 90f) { st += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(14f);
            Note("city: listeners " + FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length + ", enabled " + FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled) + ", paused " + AudioListener.pause + ", timeScale " + Time.timeScale + ", juice " + (GameObject.Find("Juice") != null));
            yield return SfxDiag();
            yield return SfxTest();
            Finish();
            yield break;
        }

        if (loadingShots || crosshairShots)
        {
            yield return Wait(3f);
            if (menuShots) yield return MenuShots();
            step = "load city";
            LoadingScreenManager.Load(MultiplayerSession.GameScene);
            yield return Wait(1.2f);
            yield return Shot("00_loading_screen");
            float lt = 0f;
            while (SceneManager.GetActiveScene().name != MultiplayerSession.GameScene && lt < 90f) { lt += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(12f);
            if (crosshairShots) yield return CrosshairShots(); else
            yield return LoadingShots();
            Finish();
            yield break;
        }

        if (fresh)
        {
            // New Game from the menu (no tutorial): wipes the save, straight into the city
            yield return Wait(3f);
            step = "load city";
            GameSave.DeleteAll();
            FirstShift.ForgetSave();
            LoadingScreenManager.Load(MultiplayerSession.GameScene);
            float ft = 0f;
            while (SceneManager.GetActiveScene().name != MultiplayerSession.GameScene && ft < 90f) { ft += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(12f);
            yield return FreshRun();
            step = "world check";
            WorldCheck();
            Finish();
            yield break;
        }

        yield return Wait(4f);
        yield return Shot("01_menu");
        NoteCompletion("01_menu");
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
                Note(names[i] + ": " + NightLife.Summary);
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
        NoteCompletion("08_progress");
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
            CrimeModifier twist = heist.AddComponent<CrimeModifier>(); // check the Armored twist
            twist.kind = CrimeModifier.Kind.Armored; twist.tier = 4;
            yield return Wait(2.5f);
            int roofed = 0, orcs = 0; float hp = 0f;
            foreach (MeleeOrcEnemy o in heist.GetComponentsInChildren<MeleeOrcEnemy>())
            {
                orcs++;
                if (Physics.Raycast(o.transform.position + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) roofed++;
                var f = typeof(MeleeOrcEnemy).GetField("health", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (f != null) hp = Mathf.Max(hp, (float)f.GetValue(o));
            }
            Note("heist: " + orcs + " melee orcs, " + roofed + " under a roof, armored hp " + hp + ", tag" + CrimeModifier.HudTag(heist) + ", pay x" + CrimeModifier.PayMultiplier(heist));
            yield return Shot("20b_heist_hud");
            yield return WorldShot("20_heist_orcs", heist.transform);
            Destroy(heist);
        }
        else Note("couldn't build a heist");

        step = "bank";
        yield return null; // the heist is gone (one tier 4 at a time)
        GameObject bank = spawner != null ? CasinoHeist.Build(4242, spawner, true) : null;
        if (bank != null)
        {
            yield return Wait(2.5f);
            int roofed = 0, orcs = 0;
            Bounds? walls = CasinoHeist.BankBuilding();
            int inside = 0;
            foreach (Transform w in bank.transform)
                foreach (Transform o in w)
                {
                    orcs++;
                    if (Physics.Raycast(o.position + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) roofed++;
                    if (walls.HasValue && walls.Value.Contains(new Vector3(o.position.x, walls.Value.center.y, o.position.z))) inside++;
                }
            Note("bank robbery: " + orcs + " orcs, " + roofed + " under a roof, " + inside + " inside the bank, title " + bank.GetComponent<CasinoHeist>().Title);
            yield return Shot("20c_bank_hud");
            yield return WorldShot("20d_bank_orcs", bank.transform);
            Destroy(bank);
            yield return null;
        }
        else Note("couldn't build a bank robbery");

        step = "console crimes";
        if (spawner != null)
            foreach (string c in new[] { "parking", "graffiti", "vandalism", "fight", "drugs", "pursuit", "robbery", "bomb", "bank", "nonsense" })
                Note("crime " + c + ": " + spawner.DebugSpawn(c));
        yield return Wait(2f);
        yield return Shot("20e_console_crimes_hud");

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
            int pinkMats = 0; string pinkNames = "";
            foreach (Renderer r in car.GetComponentsInChildren<Renderer>())
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.black;
                    Color.RGBToHSV(c, out float h, out float s, out float v);
                    if (!m.shader.isSupported || (s > 0.35f && v > 0.3f && (h > 0.75f || h < 0.02f) && c.b > c.g + 0.15f)) { pinkMats++; pinkNames += " " + r.name + "/" + m.name + (m.mainTexture != null ? "(tex " + m.mainTexture.name + ")" : ""); }
                }
            Note("car pink materials: " + pinkMats + pinkNames);
            CarBodies bodies = FindFirstObjectByType<CarBodies>();
            if (bodies != null && Camera.main != null)
            {
                // From the side, low, so the wheels show
                Transform ct = bodies.transform;
                var sideGo = new GameObject("WheelCam");
                Camera side = sideGo.AddComponent<Camera>();
                side.depth = 100f;
                side.cullingMask = Camera.main.cullingMask;
                side.fieldOfView = 45f;
                sideGo.transform.position = ct.position + ct.right * 6f + ct.forward * 1.5f + Vector3.up * 1.2f;
                sideGo.transform.LookAt(ct.position + Vector3.up * 0.6f);
                yield return Wait(0.3f);
                yield return Shot("22b_car_wheels");
                Destroy(sideGo);
            }
            if (car.isInCar) car.ExitCar();
            yield return Wait(1f);
        }
        else Note("no car");

        step = "showcase";
        yield return Showcase();

        step = "world check";
        WorldCheck();
        Finish();
    }


    // ---------------------------------------------------------------- Fresh save
    // A brand-new career, played by a stand-in rookie for 15 game minutes (at 3x speed): every crime
    // that shows up gets "answered" after the time it would take to get there (walking, then driving
    // from level 2) plus time to deal with it, then paid the normal way. Logs a timeline.
    private IEnumerator FreshRun()
    {
        step = "fresh";
        PlayerData data = LocalPlayer.Data;
        CrimeCompletion completion = FindFirstObjectByType<CrimeCompletion>();
        Transform me = LocalPlayer.Transform;
        if (data == null || completion == null || me == null) { Note("fresh: no player/completion"); yield break; }
        Note($"fresh: level {data.level}, xp {data.xp}/{data.xpToNextLevel}, credits {data.credits}, first shift step {GameSave.GetInt("FirstShiftStep", 0)}");
        yield return Shot("50_fresh_start");

        // The first-shift briefing, step by step, done the way a player would
        int Brief() => GameSave.GetInt("FirstShiftStep", 0);
        Note($"briefing: step {Brief()} at start (FirstShift object: {FindFirstObjectByType<FirstShift>() != null})");
        yield return Shot("51_brief_move");
        for (int i = 0; i < 8; i++) { me.position += me.forward * 2f; Physics.SyncTransforms(); yield return Wait(0.2f); }
        yield return Wait(1.5f);
        Note($"briefing: walked 16 m -> step {Brief()}");
        yield return Shot("51b_brief_gear");
        if (LocalPlayer.Shooting != null)
        {
            LocalPlayer.Shooting.SendMessage("SwitchWeapon", FPShooting.WeaponType.Gun);
            yield return Wait(1f);
            LocalPlayer.Shooting.SendMessage("SwitchWeapon", FPShooting.WeaponType.Melee);
        }
        yield return Wait(4.5f);
        Note($"briefing: tried both weapons -> step {Brief()}");
        yield return Shot("52_brief_map");
        if (LocalPlayer.Map != null) { LocalPlayer.Map.isMapOpen = true; yield return Wait(1.5f); yield return Shot("52b_map_heat"); LocalPlayer.Map.isMapOpen = false; }
        yield return Wait(1.5f);
        Note($"briefing: opened the map -> step {Brief()}");
        yield return Shot("53_brief_gotocrime");
        GameObject firstCrime = null;
        for (float w = 0f; w < 60f && firstCrime == null; w += 0.5f)
        {
            foreach (var f in CrimesHud.Found) if (f.crime != null) { firstCrime = f.crime; break; }
            if (firstCrime == null) yield return Wait(0.5f);
        }
        if (firstCrime != null)
        {
            me.position = firstCrime.transform.position + Vector3.right * 8f + Vector3.up; Physics.SyncTransforms();
            yield return Wait(1.5f);
            Note($"briefing: walked up to the {firstCrime.name} -> step {Brief()}");
            yield return Shot("54_brief_stopcrime");
            completion.CrimeStopped(completion.tierOneXP, completion.tierOneCredits, false, 1, firstCrime);
            yield return Wait(2f);
            yield return Shot("55_brief_results");
            foreach (CrimeStoppedCard card in FindObjectsByType<CrimeStoppedCard>(FindObjectsSortMode.None)) card.SendMessage("Close", SendMessageOptions.DontRequireReceiver);
            Destroy(firstCrime);
            yield return Wait(1.5f);
            Note($"briefing: stopped it -> step {Brief()}");
        }
        else Note("briefing: no crime showed up in 60 s");
        yield return Shot("56_brief_drive");
        EnterCarScript briefCar = LocalPlayer.Car;
        if (briefCar != null)
        {
            briefCar.SendMessage("EnterCar", SendMessageOptions.DontRequireReceiver);
            yield return Wait(2f);
            if (briefCar.isInCar) briefCar.ExitCar();
            yield return Wait(1.5f);
            Note($"briefing: got in a car -> step {Brief()}");
        }

        // Backup: the scripted street fight
        yield return Wait(1f);
        GameObject fight = GameObject.FindWithTag("crimeThree");
        Note($"briefing: street fight sent: {fight != null}" + (fight != null ? $", {Mathf.RoundToInt(Vector3.Distance(me.position, fight.transform.position))} m away" : ""));
        yield return Shot("56b_brief_backup");
        if (fight != null)
        {
            me.position = fight.transform.position + Vector3.right * 6f + Vector3.up; Physics.SyncTransforms();
            yield return Wait(1.5f);
            yield return Shot("56c_brief_fight");
            completion.CrimeStopped(completion.tierTwoXP, completion.tierTwoCredits, false, 2, fight);
            yield return Wait(1.5f);
            foreach (CrimeStoppedCard card in FindObjectsByType<CrimeStoppedCard>(FindObjectsSortMode.None)) card.SendMessage("Close", SendMessageOptions.DontRequireReceiver);
            Destroy(fight);
            yield return Wait(1.5f);
        }
        Note($"briefing: fight over -> step {Brief()}, level {data.level}");

        // Chase: the scripted reckless driver
        yield return Wait(1f);
        PursuitCrime chase = PursuitCrime.Active.Count > 0 ? PursuitCrime.Active[0] : null;
        Note($"briefing: reckless driver sent: {chase != null}" + (chase != null ? $", {Mathf.RoundToInt(Vector3.Distance(me.position, chase.transform.position))} m away" : ""));
        yield return Shot("56d_brief_chase");
        if (chase != null)
        {
            me.position = chase.transform.position - chase.transform.forward * 12f + Vector3.up; Physics.SyncTransforms();
            me.LookAt(new Vector3(chase.transform.position.x, me.position.y, chase.transform.position.z));
            yield return Wait(2.5f);
            Note($"briefing: next to the getaway car, state {chase.Current}");
            yield return Shot("56e_brief_chase_close");
            Destroy(chase.gameObject);
            yield return Wait(1.5f);
        }
        Note($"briefing: chase over -> step {Brief()}");
        yield return Shot("57a_brief_heat");
        if (LocalPlayer.Map != null) { LocalPlayer.Map.isMapOpen = true; yield return Wait(3f); LocalPlayer.Map.isMapOpen = false; }
        yield return Wait(1.5f);
        Note($"briefing: looked at the Heat map -> step {Brief()}");
        yield return Shot("57_brief_station");
        StationScreen.Open();
        yield return Wait(1.5f);
        StationScreen.Close();
        yield return Wait(1.5f);
        Note($"briefing: opened the station screen -> step {Brief()}");
        yield return Shot("57b_brief_officers");
        OfficersScreen.Open();
        yield return Wait(1.5f);
        OfficersScreen.Close();
        yield return Wait(1.5f);
        Note($"briefing: opened the officers screen -> step {Brief()}");
        yield return Shot("58_brief_done");
        yield return Wait(11f);
        Note($"briefing: 11 s later -> step {Brief()}, card still up: {FindFirstObjectByType<FirstShift>() != null}");

        Time.timeScale = 3f;
        float start = Time.time, gameLength = 12f * 60f, nextHudShot = 45f, lastCardShot = -10f; int hudShots = 0;
        var due = new Dictionary<GameObject, float>();
        var seen = new HashSet<GameObject>();
        float idle = 0f, earliestCrime = -1f;
        int lastLevel = data.level, cleared = 0, shots = 0;
        string Clock() { int s = Mathf.RoundToInt(Time.time - start); return s / 60 + ":" + (s % 60).ToString("00"); }

        while (Time.time - start < gameLength)
        {
            if (Time.time - start > nextHudShot && hudShots < 10)
            {
                nextHudShot += 70f; hudShots++;
                Note($"{Clock()} HUD shot 60_fresh_hud_{hudShots:00}: level {data.level}, credits {data.credits}, crimes on board {CrimesHud.Found.Count}");
                yield return Shot("60_fresh_hud_" + hudShots.ToString("00"));
            }
            foreach (CrimeStoppedCard card in FindObjectsByType<CrimeStoppedCard>(FindObjectsSortMode.None))
                if (Time.unscaledTime - lastCardShot > 2f) card.SendMessage("Close", SendMessageOptions.DontRequireReceiver);

            var found = CrimesHud.Found;
            if (found.Count == 0) idle += Time.deltaTime;
            foreach (var (crime, name, tier) in found)
            {
                if (crime == null || seen.Contains(crime)) continue;
                seen.Add(crime);
                if (earliestCrime < 0f) earliestCrime = Time.time - start;
                float dist = Vector3.Distance(me.position, crime.transform.position);
                float speed = data.level >= 2 ? 14f : 6f; // on foot until the briefing hands you a car
                float handle = tier == 1 ? 20f : tier == 2 ? 35f : 60f;
                due[crime] = Time.time + dist / speed + handle;
                Note($"{Clock()} {name} (tier {tier}){CrimeModifier.HudTag(crime).Replace("<size=70%>", " ").Replace("</size>", "")} reported {Mathf.RoundToInt(dist)} m away, ~{Mathf.RoundToInt(dist / speed + handle)} s to clear");
            }

            foreach (var pair in new List<KeyValuePair<GameObject, float>>(due))
            {
                GameObject crime = pair.Key;
                if (crime == null) { due.Remove(crime); continue; }
                if (Time.time < pair.Value) continue;
                due.Remove(crime);
                int tier = 1; string name = crime.name;
                foreach (var f in found) if (f.crime == crime) { tier = f.tier; name = f.name; }
                me.position = crime.transform.position + Vector3.right * 3f + Vector3.up; Physics.SyncTransforms();
                int xp = tier == 1 ? completion.tierOneXP : tier == 2 ? completion.tierTwoXP : completion.tierThreeXP;
                int credits = tier == 1 ? completion.tierOneCredits : tier == 2 ? completion.tierTwoCredits : completion.tierThreeCredits;
                int xpBefore = data.xp, credBefore = data.credits;
                completion.CrimeStopped(xp, credits, false, tier, crime);
                cleared++;
                yield return null;
                Note($"{Clock()} cleared {name}: +{data.credits - credBefore} credits, xp now {data.xp}/{data.xpToNextLevel}, level {data.level}");
                if (shots < 2) { shots++; yield return Wait(1.6f); yield return Shot("53_fresh_results_" + shots); lastCardShot = Time.unscaledTime; }
                Destroy(crime);
                if (data.level != lastLevel) { Note($"{Clock()} LEVEL {data.level} ({Ranks.Name(Ranks.For(data.level))}), first shift step {GameSave.GetInt("FirstShiftStep", 0)}"); lastLevel = data.level; }
            }
            yield return null;
        }
        Time.timeScale = 1f;
        foreach (CrimeStoppedCard card in FindObjectsByType<CrimeStoppedCard>(FindObjectsSortMode.None)) card.SendMessage("Close", SendMessageOptions.DontRequireReceiver);
        yield return Wait(1.5f);
        Note($"fresh after 15 game min: level {data.level}, xp {data.xp}/{data.xpToNextLevel}, credits {data.credits}, crimes cleared {cleared}, first crime at {Mathf.RoundToInt(earliestCrime)} s, {Mathf.RoundToInt(idle)} s with nothing on the board, first shift step {GameSave.GetInt("FirstShiftStep", 0)}");
        yield return Shot("54_fresh_end");

        // Every screen a new player reaches, at the level they got to
        PauseMenu fp = FindFirstObjectByType<PauseMenu>();
        if (fp != null) { fp.SendMessage("Pause", SendMessageOptions.DontRequireReceiver); yield return Wait(1f); yield return Shot("70_fresh_pause"); fp.Resume(); yield return Wait(0.5f); }
        if (LocalPlayer.Map != null) { LocalPlayer.Map.isMapOpen = true; yield return Wait(1.5f); yield return Shot("71_fresh_map"); LocalPlayer.Map.isMapOpen = false; yield return Wait(0.5f); }
        StationScreen.Open(); yield return Wait(1f); yield return Shot("72_fresh_station"); StationScreen.Close(); yield return Wait(0.5f);
        OfficersScreen.Open(); yield return Wait(1f); yield return Shot("73_fresh_officers"); OfficersScreen.Close(); yield return Wait(0.5f);
        if (fp != null) fp.SendMessage("Pause", SendMessageOptions.DontRequireReceiver);
        yield return Wait(0.3f);
        ProgressScreen.Open(); yield return Wait(1f); yield return Shot("74_fresh_progress"); NoteCompletion("74_fresh_progress"); ProgressScreen.Close();
        if (fp != null) fp.Resume();
        yield return Wait(0.5f);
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

    // Nice-looking pictures of the city with the game's own lighting and post-processing, no HUD:
    // clear weather, a few spots at golden hour, morning and night. Saved as 40_*.png
    private IEnumerator Showcase()
    {
        LightingManager lighting = FindFirstObjectByType<LightingManager>();
        Weather weather = FindFirstObjectByType<Weather>();
        if (lighting == null) { Note("showcase: no lighting"); yield break; }
        if (weather != null) weather.SendMessage("Clear", SendMessageOptions.DontRequireReceiver);
        float was = lighting.TimeOfDay;
        lighting.TimeOfDay = 0.66f;
        yield return Wait(9f); // clouds clear over ~8 s

        var go = new GameObject("ShowcaseCam");
        Camera cam = go.AddComponent<Camera>();
        cam.fieldOfView = 55f;
        cam.farClipPlane = 1200f;
        var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.renderShadows = true;
        // Drawn to the screen over the player camera (a render texture would skip the fog), with the
        // HUD hidden
        cam.depth = 100f;
        if (Camera.main != null) cam.cullingMask = Camera.main.cullingMask; // not the map-only labels and tints
        var hidden = new List<Canvas>();
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.enabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.enabled = false; hidden.Add(c); }
        Transform me = LocalPlayer.Transform;
        Vector3 back = me != null ? me.position : Vector3.zero;

        // (name, time of day, camera spot, height above ground, look at, height above ground)
        var spots = new (string, float, Vector3, float, Vector3, float)[]
        {
            ("golden_ramp_down", 0.70f, new Vector3(-0.5f, 0f, -270f), 2.2f, new Vector3(-0.5f, 0f, -130f), 1.5f),
            ("golden_ramp", 0.70f, new Vector3(-0.5f, 0f, -120f), 2.2f, new Vector3(-0.5f, 0f, -270f), 4f),
            ("golden_aerial", 0.68f, new Vector3(-60f, 0f, -110f), 55f, new Vector3(-60f, 0f, -300f), 0f),
            ("morning_uptown", 0.33f, new Vector3(70f, 0f, -170f), 5f, new Vector3(-40f, 0f, -250f), 8f),
            ("noon_industrial", 0.5f, new Vector3(300f, 0f, 0f), 30f, new Vector3(380f, 0f, 140f), 0f),
            ("night_ramp", 0.95f, new Vector3(-0.5f, 0f, -120f), 2.2f, new Vector3(-0.5f, 0f, -270f), 4f),
            ("night_aerial", 0.97f, new Vector3(-60f, 0f, -110f), 55f, new Vector3(-60f, 0f, -300f), 0f),
        };
        foreach (var s in spots)
        {
            lighting.TimeOfDay = s.Item2;
            Vector3 from = s.Item3, at = s.Item5;
            from.y = ShowcaseGround(from) + s.Item4;
            at.y = ShowcaseGround(at) + s.Item6;
            go.transform.position = from;
            go.transform.LookAt(at);
            // Street lights only switch on near the player, so stand the player just behind the camera
            if (me != null) { Vector3 stand = from - go.transform.forward * 6f; stand.y = ShowcaseGround(stand) + 1f; me.position = stand; Physics.SyncTransforms(); }
            yield return Wait(2f); // lighting settles, street lights switch
            yield return Shot("40_" + s.Item1);
        }
        foreach (Canvas c in hidden) if (c != null) c.enabled = true;
        if (me != null) { me.position = back; Physics.SyncTransforms(); }
        Destroy(go);
        lighting.TimeOfDay = was;
    }


    // ---------------------------------------------------------------- Loading screen shots
    // Ten clean shots of the city (no HUD, clear sky) saved as the loading screen backgrounds in
    // Assets/Resources/LoadingScreens (1920x1080 JPG)
    private IEnumerator LoadingShots()
    {
        step = "loading shots";
        LightingManager lighting = FindFirstObjectByType<LightingManager>();
        Weather weather = FindFirstObjectByType<Weather>();
        if (lighting == null) { Note("loading shots: no lighting"); yield break; }
        if (weather != null) weather.SendMessage("Clear", SendMessageOptions.DontRequireReceiver);
        lighting.TimeOfDay = 0.66f;
        yield return Wait(9f);

        var go = new GameObject("LoadingShotCam");
        Camera cam = go.AddComponent<Camera>();
        cam.fieldOfView = 55f;
        cam.farClipPlane = 1200f;
        var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.renderShadows = true;
        cam.depth = 100f;
        if (Camera.main != null) cam.cullingMask = Camera.main.cullingMask;
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.enabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) c.enabled = false;
        CrimeSpawner spawner = CrimeSpawner.Instance;
        if (spawner != null) spawner.enabled = false; // a quiet city for the pictures
        Transform me = LocalPlayer.Transform;

        Vector3 casino = CasinoHeist.CasinoPosition() ?? new Vector3(-150f, 0f, -330f);
        var spots = new (string, float, Vector3, float, Vector3, float)[]
        {
            ("01_golden_ramp", 0.70f, new Vector3(-0.5f, 0f, -120f), 2.2f, new Vector3(-0.5f, 0f, -270f), 4f),
            ("02_golden_aerial", 0.68f, new Vector3(-60f, 0f, -110f), 55f, new Vector3(-60f, 0f, -300f), 0f),
            ("03_morning_uptown", 0.33f, new Vector3(70f, 0f, -170f), 5f, new Vector3(-40f, 0f, -250f), 8f),
            ("04_noon_industrial", 0.5f, new Vector3(300f, 0f, 0f), 30f, new Vector3(380f, 0f, 140f), 0f),
            ("05_night_ramp", 0.95f, new Vector3(-0.5f, 0f, -120f), 2.2f, new Vector3(-0.5f, 0f, -270f), 4f),
            ("06_night_aerial", 0.97f, new Vector3(-60f, 0f, -110f), 55f, new Vector3(-60f, 0f, -300f), 0f),
            ("07_golden_ramp_down", 0.71f, new Vector3(-0.5f, 0f, -270f), 2.2f, new Vector3(-0.5f, 0f, -130f), 1.5f),
            ("08_morning_suburbs", 0.30f, new Vector3(70f, 0f, 70f), 35f, new Vector3(0f, 0f, -30f), 0f),
            ("09_uptown_night", 0.93f, new Vector3(70f, 0f, -170f), 5f, new Vector3(-40f, 0f, -250f), 8f),
            ("10_industrial_sunset", 0.73f, new Vector3(260f, 0f, -60f), 25f, new Vector3(380f, 0f, 60f), 0f),
        }.ToList();

        // New angles: each district from a high corner and from a lower pass, at different times of day,
        // placed from the district's own trigger zones so they land on the right part of the city
        string[] tags = { "suburbsTrigger", "hoodTrigger", "richTrigger", "industrialTrigger" };
        string[] names = { "suburbs", "hood", "uptown", "industrial" };
        float[] highTime = { 0.27f, 0.69f, 0.31f, 0.52f };
        float[] lowTime = { 0.72f, 0.92f, 0.95f, 0.36f };
        Vector3[] corner = { new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, -1f), new Vector3(-1f, 0f, -1f) };
        float[] lowHeight = { 18f, 18f, 18f, 34f };
        var zones = new List<(Vector3 mid, Vector3 ext)>();
        int n = 11;
        for (int d = 0; d < tags.Length; d++)
        {
            Bounds? zone = null;
            GameObject[] found;
            try { found = GameObject.FindGameObjectsWithTag(tags[d]); } catch { continue; }
            foreach (GameObject t in found)
                foreach (Collider c in t.GetComponentsInChildren<Collider>(true))
                    if (zone == null) zone = c.bounds; else { Bounds b = zone.Value; b.Encapsulate(c.bounds); zone = b; }
            if (zone == null) continue;
            Vector3 mid = zone.Value.center, ext = zone.Value.extents;
            Vector3 high = mid + Vector3.Scale(d == 2 ? new Vector3(-1f, 0f, -1f) : corner[d], ext) * 0.95f; // uptown: away from the hill
            spots.Add(((n++).ToString("00") + "_" + names[d] + "_high", highTime[d], high, 60f, mid, 0f));
            Vector3 low = mid - Vector3.Scale(corner[d], ext) * 0.55f;
            Vector3 lowAt = mid + Vector3.Scale(corner[d], ext) * 0.2f;
            if (d == 3) n++; // industrial from low down is all rooftops and walls: skipped
            else spots.Add(((n++).ToString("00") + "_" + names[d] + "_low", lowTime[d], low, lowHeight[d], lowAt, 2f));
            zones.Add((mid, ext));
        }
        // Two more at night/dusk: the uptown towers lit up from their far side, and the suburbs at dusk
        if (zones.Count > 2) { var u = zones[2]; spots.Add(((n++).ToString("00") + "_uptown_night_high", 0.94f, u.mid + new Vector3(u.ext.x, 0f, u.ext.z) * 0.9f, 45f, u.mid, 0f)); }
        if (zones.Count > 0) { var s0 = zones[0]; spots.Add(((n++).ToString("00") + "_suburbs_dusk", 0.76f, s0.mid + new Vector3(-s0.ext.x, 0f, s0.ext.z) * 0.8f, 30f, s0.mid, 0f)); }
        string dir = "Assets/Resources/LoadingScreens";
        Directory.CreateDirectory(dir);
        foreach (var s in spots)
        {
            lighting.TimeOfDay = s.Item2;
            Vector3 from = s.Item3, at = s.Item5;
            from.y = ShowcaseGround(from) + s.Item4;
            at.y = ShowcaseGround(at) + s.Item6;
            go.transform.position = from;
            go.transform.LookAt(at);
            if (me != null) { Vector3 stand = from - go.transform.forward * 6f; stand.y = ShowcaseGround(stand) + 1f; me.position = stand; Physics.SyncTransforms(); }
            // No crimes (their beams), toasts or HUD that showed up since
            foreach (var f in CrimesHud.Found) if (f.crime != null) Destroy(f.crime);
            yield return Wait(2.5f);
            foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.enabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) c.enabled = false;
            yield return new WaitForEndOfFrame();
            Texture2D big = ScreenCapture.CaptureScreenshotAsTexture(2);
            var rt = RenderTexture.GetTemporary(1920, 1080, 0);
            Graphics.Blit(big, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var outTex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            outTex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            outTex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(dir, "load_" + s.Item1 + ".jpg"), outTex.EncodeToJPG(88));
            File.WriteAllBytes(Path.Combine(OutDir, "load_" + s.Item1 + ".jpg"), outTex.EncodeToJPG(70));
            Destroy(big); Destroy(outTex);
        }
        Destroy(go);
        Note("loading shots: saved " + spots.Count + " to " + dir);
    }

    private void NoteCompletion(string where)
    {
        var sb = new StringBuilder("completion at " + where + ": " + Completion.Percent() + "% =");
        foreach (var p in Completion.Parts()) sb.Append(" " + p.name + " " + p.have + "/" + p.of + ";");
        Note(sb.ToString());
    }

    private static float ShowcaseGround(Vector3 p)
    {
        float best = float.MinValue;
        foreach (RaycastHit h in Physics.RaycastAll(new Vector3(p.x, 300f, p.z), Vector3.down, 400f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider is TerrainCollider || h.collider.bounds.size.y < 1f)
                best = Mathf.Max(best, h.point.y);
        return best == float.MinValue ? 0f : best;
    }

    private static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    // The main menu's officer card, the customiser it opens, and back
    private IEnumerator MenuShots()
    {
        step = "menu shots";
        yield return Wait(1f);
        UpdatePopup popup = FindFirstObjectByType<UpdatePopup>();
        if (popup != null)
        {
            yield return Shot("89_update_popup");
            var showNotes = typeof(UpdatePopup).GetMethod("ShowNotes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            showNotes.Invoke(popup, new object[] { true });
            yield return Wait(0.5f);
            yield return Shot("89b_patch_notes");
            UnityEngine.UI.ScrollRect sr = popup.GetComponentInChildren<UnityEngine.UI.ScrollRect>();
            if (sr != null) { sr.verticalNormalizedPosition = 0.5f; yield return Wait(0.3f); yield return Shot("89c_patch_notes_mid"); }
            Destroy(popup.gameObject);
            yield return Wait(0.5f);
        }
        else Note("no update popup on the menu");
        Menu menu = FindFirstObjectByType<Menu>();
        if (menu != null)
            menu.PlayGame(); // the card is on the play screen
        yield return Wait(2f);
        yield return Shot("90_menu_officer_card");
        UnityEngine.UI.Button Find(string name)
        {
            foreach (UnityEngine.UI.Button b in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None))
                if (b.name == name && b.gameObject.activeInHierarchy) return b;
            return null;
        }
        UnityEngine.UI.Button edit = Find("EditOfficer");
        Note("menu: EDIT OFFICER button " + (edit != null ? "found" : "missing"));
        if (edit == null) yield break;
        edit.onClick.Invoke();
        yield return Wait(2f);
        yield return Shot("91_menu_edit_officer");
        UnityEngine.UI.Button done = Find("DoneButton");
        if (done != null) done.onClick.Invoke();
        yield return Wait(2f);
        yield return Shot("92_menu_back");
        Note("menu: back on the main menu, card showing " + (Find("EditOfficer") != null));
    }

    // The crosshair in each state: full shots plus a zoomed crop of the centre
    private IEnumerator CrosshairShots()
    {
        step = "crosshair";
        FPShooting gun = FindFirstObjectByType<FPShooting>();
        if (gun == null) { Note("crosshair: no FPShooting"); yield break; }
        CrimeSpawner spawner = CrimeSpawner.Instance;
        if (spawner != null) spawner.enabled = false;

        FindFirstObjectByType<PlayerStats>().bullets = 12;
        gun.SendMessage("SwitchWeapon", FPShooting.WeaponType.Gun);
        yield return Wait(1.5f);
        yield return Shot("80_xhair_pistol");
        yield return Crop("80_xhair_pistol");

        int before = FindFirstObjectByType<PlayerStats>().bullets;
        gun.SendMessage("Shoot");
        yield return Wait(0.03f);
        yield return Crop("81_xhair_pistol_fired");
        Note("crosshair: shot fired " + (FindFirstObjectByType<PlayerStats>().bullets < before));
        gun.SendMessage("Shoot");
        yield return Wait(0.03f);
        gun.SendMessage("Shoot");
        yield return Wait(0.03f);
        yield return Crop("82_xhair_pistol_3shots");
        yield return Wait(0.8f);

        FindFirstObjectByType<PlayerStats>().bullets = 2;
        yield return Wait(0.5f);
        yield return Crop("83_xhair_pistol_lowammo");
        gun.SendMessage("Reload");
        yield return Wait(0.4f);
        yield return Crop("84_xhair_pistol_reload");
        yield return Wait(3f);

        gun.SendMessage("SwitchWeapon", FPShooting.WeaponType.Melee);
        yield return Wait(1.5f);
        yield return Shot("85_xhair_baton");
        yield return Crop("85_xhair_baton");
        gun.SendMessage("MeleeAttack");
        yield return Wait(0.05f);
        yield return Crop("86_xhair_baton_swing");
        yield return Wait(1f);

        // On a target: stand right in front of a pedestrian
        GameObject npc = null; float best = float.MaxValue;
        Transform me = LocalPlayer.Transform;
        foreach (GameObject g in GameObject.FindGameObjectsWithTag("Npc"))
        {
            float d = (g.transform.position - me.position).sqrMagnitude;
            if (d < best) { best = d; npc = g; }
        }
        if (npc != null)
        {
            foreach (MonoBehaviour m in npc.GetComponents<MonoBehaviour>()) if (m is NPCWaypoints) m.enabled = false;
            var agent = npc.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            Vector3 front = npc.transform.position + npc.transform.forward * 1.4f;
            me.position = new Vector3(front.x, npc.transform.position.y + 0.1f, front.z);
            me.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(npc.transform.position - me.position, Vector3.up));
            Physics.SyncTransforms();
            yield return Wait(0.5f);
            Camera eye = Camera.main;
            if (eye != null)
            {
                Vector3 chest = npc.transform.position + Vector3.up * 1.1f;
                Vector3 flat = Vector3.ProjectOnPlane(chest - eye.transform.position, Vector3.up);
                me.rotation = Quaternion.LookRotation(flat);
                Note("crosshair: pedestrian " + flat.magnitude.ToString("0.0") + " m away, eye height diff " + (chest.y - eye.transform.position.y).ToString("0.00"));
            }
            yield return Wait(0.5f);
            yield return Shot("87_xhair_baton_target");
            yield return Crop("87_xhair_baton_target");
            gun.SendMessage("SwitchWeapon", FPShooting.WeaponType.Gun);
            yield return Wait(1.2f);
            yield return Crop("88_xhair_pistol_target");
        }
        else Note("crosshair: no pedestrian for the on-target shots");
    }

    private IEnumerator Crop(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D full = ScreenCapture.CaptureScreenshotAsTexture();
        const int size = 160, zoom = 3;
        int x0 = full.width / 2 - size / 2, y0 = full.height / 2 - size / 2;
        var crop = new Texture2D(size * zoom, size * zoom, TextureFormat.RGB24, false);
        for (int y = 0; y < size * zoom; y++)
            for (int x = 0; x < size * zoom; x++)
                crop.SetPixel(x, y, full.GetPixel(x0 + x / zoom, y0 + y / zoom));
        crop.Apply();
        File.WriteAllBytes(Path.Combine(OutDir, name + "_zoom.png"), crop.EncodeToPNG());
        Destroy(full);
        Destroy(crop);
    }

    private IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
    }

    // Each enemy and city NPC model, spawned beside the player with its AI off and its crime look on,
    // photographed front and side
    private IEnumerator LookTest()
    {
        string[] prefabs =
        {
            "Assets/Prefabs/NPCs/Goblins/GoblinGraffitiEnemy.prefab",
            "Assets/Prefabs/NPCs/HumansElves/MeleeHumanEnemy.prefab",
            "Assets/Prefabs/NPCs/HumansElves/RangedHumanEnemy.prefab",
            "Assets/Prefabs/NPCs/Orcs/MeleeOrcEnemy.prefab",
            "Assets/Prefabs/NPCs/Orcs/RangedOrcEnemy.prefab",
            "Assets/Prefabs/NPCs/CityNPCs/Elves/WalkingElfNPC.prefab",
            "Assets/Prefabs/NPCs/CityNPCs/Orcs/IdleOrcNPC1.prefab",
            "Assets/Prefabs/NPCs/CityNPCs/Orcs/WalkingOrcNPC.prefab",
            "Assets/Prefabs/NPCs/Merchant/OrcMerchant.prefab",
            "Assets/Prefabs/NPCs/Merchant/OrcMerchant 1.prefab",
        };
        Transform me = LocalPlayer.Transform;
        if (me == null) { Note("looktest: no player"); yield break; }
        var holder = new GameObject("LookTestHolder");
        holder.SetActive(false);
        var lamp = new GameObject("LookTestLight").AddComponent<Light>();
        lamp.type = LightType.Directional;
        lamp.intensity = 1.2f;
        for (int i = 0; i < prefabs.Length; i++)
        {
            step = "look " + i;
            GameObject src = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabs[i]);
            if (src == null) { Note("looktest: missing " + prefabs[i]); continue; }
            Vector3 at = me.position + me.forward * 6f;
            GameObject go = Instantiate(src, at, Quaternion.LookRotation(-me.forward), holder.transform);
            bool melee = false, enemy = false;
            foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                bool isEnemy = mb is MeleeHumanEnemy || mb is MeleeOrcEnemy || mb is RangedHumanEnemy || mb is RangedOrcEnemy || mb is GoblinGraffitiEnemy;
                if (isEnemy) { enemy = true; melee |= mb is MeleeHumanEnemy; }
                if (isEnemy || mb.GetType().Name.Contains("NPC") || mb.GetType().Name.Contains("Waypoint")) mb.enabled = false;
            }
            foreach (UnityEngine.AI.NavMeshAgent a in go.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) a.enabled = false;
            foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            go.transform.SetParent(null, true);
            go.SetActive(true);
            if (enemy) EnemyLook.Apply(go, melee);
            yield return Wait(1.5f);
            int eyes = 0;
            foreach (Transform t in go.GetComponentsInChildren<Transform>()) if (t.name.StartsWith("Eye")) eyes++;
            Note($"looktest {src.name}: eyes added {eyes}");
            Bounds b = new Bounds(go.transform.position + Vector3.up, Vector3.one);
            bool any = false;
            foreach (SkinnedMeshRenderer r in go.GetComponentsInChildren<SkinnedMeshRenderer>()) { if (!any) b = r.bounds; else b.Encapsulate(r.bounds); any = true; }
            Animator an = go.GetComponentInChildren<Animator>();
            Transform headBone = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headBone == null) foreach (Transform t in go.GetComponentsInChildren<Transform>()) if (t.name.EndsWith("Head") && !t.name.Contains("Ctrl")) { headBone = t; break; }
            for (int side = 0; side < 3; side++)
            {
                if (side == 2 && headBone == null) break;
                Vector3 dir = side == 1 ? go.transform.right : go.transform.forward;
                Vector3 chest = side == 2 ? headBone.position + Vector3.up * 0.08f : b.center;
                float away = side == 2 ? 0.9f : b.size.y * 1.45f;
                lamp.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * 0.6f);
                var camGo = new GameObject("LookTestCam");
                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 40f;
                cam.nearClipPlane = 0.05f;
                camGo.transform.position = chest + dir * away + Vector3.up * 0.1f;
                camGo.transform.LookAt(chest);
                var rt = new RenderTexture(600, 900, 24);
                cam.targetTexture = rt;
                yield return null; // end-of-frame never comes in batch mode
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(OutDir, $"look_{i:00}_{src.name}_{(side == 0 ? "front" : side == 1 ? "side" : "face")}.png"), tex.EncodeToPNG());
                Destroy(tex);
                cam.targetTexture = null;
                Destroy(rt);
                Destroy(camGo);
            }
            Destroy(go);
            yield return null;
        }
        Destroy(lamp.gameObject);
        Destroy(holder);
    }

    // The minimap and the big map with two officers on duty (map names over their icons, officer badges)
    // Averages and worst frames over a while in the city, split by engine stage and by script
    // The Final Stand: built at the station, the first wave sent in, the HUD up
    private IEnumerator SiegeCheck()
    {
        step = "siege";
        CrimeSpawner spawner = CrimeSpawner.Instance;
        GameObject siege = spawner != null ? StationSiege.Build(777, spawner) : null;
        if (siege == null) { Note("siege: couldn't build"); yield break; }
        Vector3 station = PoliceDispatch.StationPosition();
        int total = 0, roofed = 0; float near = float.MaxValue, far = 0f;
        var sizes = new System.Text.StringBuilder();
        foreach (Transform wave in siege.transform)
        {
            if (!wave.name.StartsWith("Wave")) continue;
            sizes.Append(wave.childCount).Append(' ');
            foreach (Transform e in wave)
            {
                total++;
                float d = Vector3.Distance(e.position, station);
                near = Mathf.Min(near, d); far = Mathf.Max(far, d);
                if (Physics.Raycast(e.position + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) roofed++;
            }
        }
        Note("siege: " + total + " enemies, waves " + sizes + ", " + roofed + " under a roof, " + near.ToString("0") + "-" + far.ToString("0") + " m from the station at " + station);
        yield return Wait(11f);
        int awake = 0;
        foreach (Transform wave in siege.transform)
            if (wave.gameObject.activeSelf) awake += wave.childCount;
        Note("siege after 11 s: " + awake + " sent in, active " + StationSiege.AnyActive);
        Destroy(siege);
        yield return null;
    }

    private IEnumerator PerfTest()
    {
        string[] markers =
        {
            "PlayerLoop", "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
            "FixedUpdate.ScriptRunBehaviourFixedUpdate", "FixedUpdate.PhysicsFixedUpdate", "PostLateUpdate.FinishFrameRendering",
            "Inl_RenderCameraStack", "RenderPipelineManager.DoRenderLoop_Internal()", "GC.Collect", "GC.Alloc",
            "Director.ProcessFrame", "PreLateUpdate.DirectorUpdateAnimationBegin", "Animators.Update", "MeshSkinning.Update",
            "Gfx.WaitForPresentOnGfxThread", "Shadows.RenderShadowMaps", "NavMeshManager", "AI.NavMeshManager",
        };
        var recs = new List<Unity.Profiling.ProfilerRecorder>();
        foreach (string m in markers)
            recs.Add(Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, m, 600));
        var gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 600);
        // Per script: time Update of each MonoBehaviour type is impossible without deep profiling, so
        // count the live objects of the busiest kinds instead
        var frames = new List<float>();
        var sums = new double[markers.Length];
        var maxes = new double[markers.Length];
        double gcSum = 0, gcMax = 0;
        int n = 0;
        for (float t = 0f; t < 25f; t += Time.unscaledDeltaTime)
        {
            yield return null;
            frames.Add(Time.unscaledDeltaTime * 1000f);
            for (int i = 0; i < recs.Count; i++)
            {
                if (!recs[i].Valid) continue;
                double v = recs[i].LastValue / 1e6;
                sums[i] += v;
                maxes[i] = System.Math.Max(maxes[i], v);
            }
            if (gc.Valid) { gcSum += gc.LastValue; gcMax = System.Math.Max(gcMax, gc.LastValue); }
            n++;
        }
        frames.Sort();
        Note($"perftest: {n} frames, median {frames[frames.Count / 2]:F2} ms, 95% {frames[(int)(frames.Count * 0.95f)]:F2} ms, worst {frames[frames.Count - 1]:F2} ms");
        for (int i = 0; i < markers.Length; i++)
            Note($"perftest {markers[i]}: {(recs[i].Valid ? $"avg {sums[i] / n:F2} ms, max {maxes[i]:F2} ms" : "n/a")}");
        Note($"perftest GC alloc per frame: avg {gcSum / n / 1024:F1} KB, max {gcMax / 1024:F1} KB");
        var counts = new Dictionary<string, int>();
        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null || !mb.isActiveAndEnabled) continue;
            string k = mb.GetType().Name;
            counts[k] = counts.TryGetValue(k, out int c) ? c + 1 : 1;
        }
        var list = new List<KeyValuePair<string, int>>(counts);
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        for (int i = 0; i < Mathf.Min(25, list.Count); i++)
            Note($"perftest scripts: {list[i].Key} x{list[i].Value}");
        Note($"perftest renderers {FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length}, skinned {FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None).Length}, animators {FindObjectsByType<Animator>(FindObjectsSortMode.None).Length}, lights {FindObjectsByType<Light>(FindObjectsSortMode.None).Length}, rigidbodies {FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Length}, audio {FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length}, particles {FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length}");
        // Physics again with the pedestrians switched off, then also the traffic, to see who costs what
        int physIdx = System.Array.IndexOf(markers, "FixedUpdate.PhysicsFixedUpdate");
        var peds = new List<GameObject>();
        foreach (NPCRagdoll r in FindObjectsByType<NPCRagdoll>(FindObjectsSortMode.None)) { peds.Add(r.gameObject); r.gameObject.SetActive(false); }
        yield return PhysicsPhase(recs[physIdx], "no pedestrians");
        var cars = new List<GameObject>();
        foreach (NPCCarRoute c in FindObjectsByType<NPCCarRoute>(FindObjectsSortMode.None)) { cars.Add(c.gameObject); c.gameObject.SetActive(false); }
        yield return PhysicsPhase(recs[physIdx], "no pedestrians or traffic");
        foreach (GameObject g in peds) if (g != null) g.SetActive(true);
        foreach (GameObject g in cars) if (g != null) g.SetActive(true);
        foreach (var r in recs) r.Dispose();
        gc.Dispose();
    }

    private IEnumerator PhysicsPhase(Unity.Profiling.ProfilerRecorder rec, string label)
    {
        yield return Wait(1f);
        double sum = 0, max = 0; int n = 0;
        for (float t = 0f; t < 8f; t += Time.unscaledDeltaTime)
        {
            yield return null;
            if (!rec.Valid) continue;
            double v = rec.LastValue / 1e6; sum += v; max = System.Math.Max(max, v); n++;
        }
        Note($"perftest physics, {label}: avg {(n > 0 ? sum / n : 0):F2} ms, max {max:F2} ms, rigidbodies {FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Length}");
    }

    private IEnumerator MapTest()
    {
        GameSave.SetInt("PoliceBotHired1", 1);
        GameSave.SetInt("PoliceBotDuty1", 1);
        GameSave.SetInt("PoliceBotHired2", 1);
        GameSave.SetInt("PoliceBotDuty2", 1);
        yield return Wait(6f);
        if (LocalPlayer.Transform != null) // a teammate's ping nearby: its icon on both maps, not drawn over the big map
        {
            Pings.Receive(1, LocalPlayer.Transform.position + new Vector3(18f, 0f, 14f), "LOOK HERE", 0, "Tester");
            Pings.Receive(2, LocalPlayer.Transform.position + new Vector3(-20f, 0f, -8f), "ENEMY", 1, "Tester2");
            yield return Wait(0.5f);
            yield return Shot("map_ping_screen");
        }
        Camera mini = null, big = null;
        foreach (Camera c in FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.GetComponent<MinimapFollow>() != null) mini = c;
        Note("maptest: minimap camera " + (mini != null) + (mini != null && mini.targetTexture != null ? " rt " + mini.targetTexture.width : ""));
        if (mini != null) yield return CamShot("map_minimap", mini);
        // and over the police station, to see its name over its badge
        foreach (TMPro.TextMeshPro t in FindObjectsByType<TMPro.TextMeshPro>(FindObjectsSortMode.None))
            if (mini != null && t.text != null && t.text.ToUpperInvariant().Contains("STATION"))
            {
                Vector3 keep = mini.transform.position;
                Vector3 sc = t.GetComponent<Renderer>().bounds.center;
                Note("maptest: station label pivot " + t.transform.position + " text middle " + sc);
                mini.transform.position = new Vector3(sc.x, keep.y, sc.z);
                yield return CamShot("map_minimap_station", mini);
                Vector3 o = sc + new Vector3(25f, 0f, -25f);
                mini.transform.position = new Vector3(o.x, keep.y, o.z);
                yield return CamShot("map_minimap_station2", mini);
                mini.transform.position = keep;
                break;
            }
        if (LocalPlayer.Map != null)
        {
            LocalPlayer.Map.isMapOpen = true;
            yield return Wait(1.5f);
            foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c.name == "MapCamera") big = c;
            Note("maptest: map camera " + (big != null));
            if (big != null) yield return CamShot("map_big", big);
            yield return Shot("map_big_screen");
            LocalPlayer.Map.isMapOpen = false;
        }
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t.name.StartsWith("OfficerMarker")) Note("maptest: " + t.name + " at " + t.GetChild(0).position + " label '" + t.GetComponentInChildren<TMPro.TextMeshPro>().text.Replace("\n", " | ") + "'");
    }

    private IEnumerator CamShot(string name, Camera cam)
    {
        RenderTexture keep = cam.targetTexture;
        var rt = new RenderTexture(1024, 1024, 24);
        cam.targetTexture = rt;
        bool was = cam.enabled;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        RenderTexture.active = null;
        cam.targetTexture = keep;
        cam.enabled = was;
        File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
        Destroy(rt);
        yield return null;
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
