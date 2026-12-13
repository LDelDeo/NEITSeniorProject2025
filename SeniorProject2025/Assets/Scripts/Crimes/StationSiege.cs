using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// The finale: once every district is Cleaned Up and the station is fully upgraded, the whole city
/// turns on the police. Orcs and humans from every gang march on the station, a new wave every
/// minute for ten minutes, each bigger than the last. Hold out until the clock runs out and the city
/// is yours (a big payday, and it counts towards completion). Single player: go down and the
/// station falls; try again a minute later. Online the squad keeps going while anyone is standing.
///
/// Built like the casino heist: every wave is made at the start (hidden) from a seed, so online the
/// host's enemy sync covers all of them, and each machine sends the waves in on the clock.
/// </summary>
public class StationSiege : MonoBehaviour
{
    public const string Key = "StationSiege";
    public const string WonKey = "StationSiegeWon";

    public const float Duration = 600f;      // ten minutes
    private const int Waves = 10;            // the big ones, one a minute
    private const int Reinforcements = 16;   // smaller waves sent in whenever the street runs dry
    private const int ReinforcementSize = 8;
    private const int RunningLow = 2;        // this few left: the next wave is already coming
    private const float FirstWaveDelay = 8f; // a moment to get ready
    private const float StartDistance = 35f; // walk up to the station to begin
    private const float CreditsReward = 10000f;
    private const float XPMultiplier = 5f;

    private static readonly List<StationSiege> active = new List<StationSiege>();
    public static bool AnyActive => active.Count > 0;

    public static bool Won => GameSave.GetInt(WonKey, 0) == 1;

    /// <summary>All four districts Cleaned Up and the station at its top level.</summary>
    public static bool Ready()
    {
        if (Station.Level < Station.MaxLevel)
            return false;
        for (int d = 0; d < Districts.Count; d++)
            if (!Districts.IsCleanedUp(d))
                return false;
        return true;
    }

    // ---------------------------------------------------------------- Building

    private readonly List<List<GameObject>> waves = new List<List<GameObject>>();
    private float clock;
    private int sent;          // waves sent in so far
    private float nextWaveAt = FirstWaveDelay;
    private readonly List<int> inPlay = new List<int>(); // the waves sent in so far
    private int reinforced;
    private float lastReinforcement = -10f;
    private bool over;
    private CrimeCompletion completion;
    private TextMeshProUGUI hud;
    private Canvas canvas;

    public static GameObject Build(int seed, CrimeSpawner spawner)
    {
        if (spawner == null)
            return null;
        Vector3 station = PoliceDispatch.StationPosition();

        // Every gang: orcs from the armed robbery, humans and elves from the street fight and the deal
        var pools = new List<List<GameObject>>();
        void Pool<T>(GameObject prefab) where T : Component
        {
            if (prefab == null) return;
            var list = new List<GameObject>();
            foreach (T e in prefab.GetComponentsInChildren<T>(true))
            {
                // Only the fully set up ones: a few spares in the crime prefabs have no animator
                Animator a = e.GetComponentInChildren<Animator>(true);
                if (a != null && a.runtimeAnimatorController != null) list.Add(e.gameObject);
            }
            if (list.Count > 0) pools.Add(list);
        }
        Pool<MeleeOrcEnemy>(spawner.armedRobberyPrefab);
        Pool<RangedOrcEnemy>(spawner.armedRobberyPrefab);
        Pool<MeleeHumanEnemy>(spawner.streetFightPrefab);
        Pool<RangedHumanEnemy>(spawner.drugDealPrefab);
        Pool<MeleeHumanEnemy>(spawner.vandalismPrefab);
        if (pools.Count == 0)
            return null;

        GameObject root = new GameObject("StationSiege");
        root.transform.position = station;
        StationSiege siege = root.AddComponent<StationSiege>();
        System.Random rng = new System.Random(seed);
        goodSpots.Clear();

        for (int w = 0; w < Waves + Reinforcements; w++)
        {
            GameObject group = new GameObject("Wave" + (w + 1));
            group.transform.SetParent(root.transform, false);
            var list = new List<GameObject>();
            int count = w < Waves ? 5 + w + w / 3 : ReinforcementSize; // 5, 6, 7, 9, 10, 11, 13, 14, 15, 17, then 8s
            for (int i = 0; i < count; i++)
            {
                List<GameObject> pool = pools[(i + w) % pools.Count];
                GameObject source = pool[rng.Next(pool.Count)];
                Vector3 p = Spot(station, Mathf.Min(w, Waves - 1), rng);
                GameObject enemy = Instantiate(source, p, Quaternion.LookRotation(Flat(station - p)), group.transform);
                enemy.name = source.name + " (siege)";
                MeleeHumanEnemy human = enemy.GetComponent<MeleeHumanEnemy>();
                if (human != null) human.crimeScript = null; // belongs to no street fight
                Toughen(enemy, Mathf.Min(w, Waves - 1));
                enemy.SetActive(true);
                list.Add(enemy);
            }
            group.SetActive(false);
            siege.waves.Add(list);
        }
        siege.AddMapMarker(spawner);
        return root;
    }

    // Siege gangs are tougher than the street crimes: more health (more every wave), harder hits,
    // quicker attacks and faster on their feet. Set before their Start, which fills health from maxHealth.
    private static void Toughen(GameObject enemy, int wave)
    {
        float healthScale = 1.6f + wave * 0.1f; // x1.6 on wave 1 up to x2.5 on the last
        foreach (MonoBehaviour b in enemy.GetComponents<MonoBehaviour>())
        {
            if (!(b is MeleeOrcEnemy || b is RangedOrcEnemy || b is MeleeHumanEnemy || b is RangedHumanEnemy))
                continue;
            Scale(b, "maxHealth", healthScale);
            Scale(b, "attackDamage", 1.3f);
            Scale(b, "attackCooldown", 0.75f);
        }
        NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.speed *= 1.4f;
            agent.acceleration *= 1.5f;
            agent.angularSpeed *= 1.3f;
        }
        Animator anim = enemy.GetComponentInChildren<Animator>(true);
        if (anim != null)
            anim.speed = 1.15f; // feet keep up with the faster walk, swings come quicker
    }

    private static void Scale(MonoBehaviour b, string field, float by)
    {
        System.Reflection.FieldInfo f = b.GetType().GetField(field,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (f != null && f.FieldType == typeof(float))
            f.SetValue(b, (float)f.GetValue(b) * by);
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward;
    }

    // From every side of the station, on the street (NavMesh, open sky), further out later on
    // (open street only: not under a roof, not inside a wall, and with a walkable way to the station)
    private static readonly List<Vector3> goodSpots = new List<Vector3>();
    private static readonly NavMeshPath path = new NavMeshPath();

    private static Vector3 Spot(Vector3 station, int wave, System.Random rng)
    {
        NavMesh.SamplePosition(station, out NavMeshHit stationHit, 15f, NavMesh.AllAreas);
        for (int tries = 0; tries < 40; tries++)
        {
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float dist = Mathf.Min(45f + wave * 3f + (float)rng.NextDouble() * 35f, 90f);
            Vector3 p = station + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 6f, NavMesh.AllAreas))
                continue;
            p = hit.position;
            if (Physics.Raycast(p + Vector3.up * 2.2f, Vector3.up, 60f, ~0, QueryTriggerInteraction.Ignore))
                continue; // a roof overhead
            if (Physics.CheckCapsule(p + Vector3.up * 0.6f, p + Vector3.up * 1.8f, 0.45f, ~0, QueryTriggerInteraction.Ignore))
                continue; // inside a wall, a prop or a parked car
            if (stationHit.hit && (!NavMesh.CalculatePath(p, stationHit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete))
                continue; // shut in (a courtyard, a building's inside): can't walk to the station
            goodSpots.Add(p);
            return p;
        }
        // Nothing found this time: reuse a spot that passed before (never an indoor one)
        return goodSpots.Count > 0 ? goodSpots[rng.Next(goodSpots.Count)] : (stationHit.hit ? stationHit.position : station);
    }

    private void AddMapMarker(CrimeSpawner spawner)
    {
        ColorLoop loop = spawner.armedRobberyPrefab != null ? spawner.armedRobberyPrefab.GetComponentInChildren<ColorLoop>(true) : null;
        MapLabel label = MapLabel.Create(transform, "FINAL STAND", loop, 1.4f);
        if (label != null)
        {
            label.transform.position += Vector3.up * 2f;
            TextMeshPro tmp = label.GetComponent<TextMeshPro>();
            if (tmp != null) tmp.sortingOrder = 50;
        }
    }

    // ---------------------------------------------------------------- Running

    private void Awake() => active.Add(this);

    private void OnDestroy()
    {
        active.Remove(this);
        if (canvas != null)
            Destroy(canvas.gameObject);
    }

    private void Start()
    {
        completion = FindFirstObjectByType<CrimeCompletion>();
        BuildHud();
        MultiplayerToast.Show("FINAL STAND! Every gang in the city is coming for the station. Hold out for 10 minutes!");
    }

    private static bool Alive(GameObject e) => e != null && !e.CompareTag("Untagged");

    private void Update()
    {
        if (over)
            return;
        clock += Time.deltaTime;

        // A big wave each minute (the first after a short breath)
        if (sent < Waves && clock >= nextWaveAt)
        {
            Send(sent++);
            nextWaveAt = FirstWaveDelay + sent * (Duration - FirstWaveDelay) / Waves;
        }

        int alive = 0;
        foreach (int w in inPlay)
            foreach (GameObject e in waves[w])
                if (Alive(e)) alive++;

        // Endless: the street never runs dry. Down to the last couple, reinforcements are on the way
        if (sent > 0 && alive <= RunningLow && clock - lastReinforcement > 4f && clock < Duration - 5f)
        {
            lastReinforcement = clock;
            if (reinforced < Reinforcements)
                Send(Waves + reinforced++);
            else if (sent < Waves)
            {
                Send(sent++); // out of reinforcements: bring the next big wave forward
                nextWaveAt = FirstWaveDelay + sent * (Duration - FirstWaveDelay) / Waves;
            }
        }
        UpdateMarkers();

        float left = Mathf.Max(0f, Duration - clock);
        if (hud != null)
            hud.text = "FINAL STAND   <b>" + Mathf.FloorToInt(left / 60f) + ":" + Mathf.FloorToInt(left % 60f).ToString("00") + "</b>\n<size=70%>WAVE "
                       + Mathf.Max(1, sent) + " OF " + Waves + "   |   " + alive + " HOSTILE" + (alive == 1 ? "" : "S") + "</size>";

        if (clock >= Duration)
        {
            Win();
            return;
        }

        // Single player: you went down, and the station fell
        PlayerStats stats = LocalPlayer.Stats;
        if (!MultiplayerSession.IsOnline && stats != null && stats.isRespawning)
            Lose();
    }

    private void Send(int w)
    {
        if (w < 0 || w >= waves.Count || waves[w].Count == 0)
            return;
        if (inPlay.Contains(w))
            return;
        inPlay.Add(w);
        waves[w][0].transform.parent.gameObject.SetActive(true);
        if (!CrimeNet.IsClient) // the host (or single player) sends them at you; the sync covers teammates
            foreach (GameObject e in waves[w])
                if (Alive(e))
                    e.SendMessage("BecomeHostile", SendMessageOptions.DontRequireReceiver);
        MarkWave(w);
        if (w >= Waves)
            MultiplayerToast.Show("Reinforcements incoming!");
        else if (w > 0)
            MultiplayerToast.Show(w + 1 == Waves ? "FINAL WAVE! Hold the line!" : "Wave " + (w + 1) + " of " + Waves + " incoming!");
    }

    // ---------------------------------------------------------------- Markers

    // A spinning red diamond over every gang member in the siege, so you can tell them from the
    // people walking around (bigger the further away they are). Gone the moment they go down.
    private readonly List<GameObject> marked = new List<GameObject>();
    private readonly List<Transform> markers = new List<Transform>();
    private static Material markerMat;

    private void MarkWave(int w)
    {
        if (markerMat == null)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");
            if (unlit == null) return;
            markerMat = new Material(unlit);
            Color red = new Color(1f, 0.1f, 0.05f);
            markerMat.color = red;
            if (markerMat.HasProperty("_BaseColor")) markerMat.SetColor("_BaseColor", red);
        }
        foreach (GameObject e in waves[w])
        {
            if (!Alive(e))
                continue;
            GameObject m = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m.name = "SiegeMarker";
            Destroy(m.GetComponent<Collider>());
            Renderer r = m.GetComponent<Renderer>();
            r.sharedMaterial = markerMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            m.transform.SetParent(transform, false);
            marked.Add(e);
            markers.Add(m.transform);
        }
    }

    private void UpdateMarkers()
    {
        Transform me = LocalPlayer.IsInCar && LocalPlayer.Car != null && LocalPlayer.Car.car != null ? LocalPlayer.Car.car.transform : LocalPlayer.Transform;
        float bob = Mathf.Sin(Time.time * 4f) * 0.15f;
        Quaternion spin = Quaternion.Euler(0f, Time.time * 180f, 0f) * Quaternion.Euler(45f, 0f, 45f);
        for (int i = markers.Count - 1; i >= 0; i--)
        {
            GameObject e = marked[i];
            if (!Alive(e) || markers[i] == null)
            {
                if (markers[i] != null) Destroy(markers[i].gameObject);
                marked.RemoveAt(i);
                markers.RemoveAt(i);
                continue;
            }
            Vector3 p = e.transform.position;
            float d = me != null ? Vector3.Distance(me.position, p) : 30f;
            float size = 0.45f * Mathf.Clamp(d / 20f, 1f, 4f);
            markers[i].position = p + Vector3.up * (2.6f + size + bob);
            markers[i].rotation = spin;
            markers[i].localScale = Vector3.one * size;
        }
    }

    private void Win()
    {
        over = true;
        GameSave.SetInt(WonKey, 1);
        GameSave.Save();
        MultiplayerToast.Show("YOU HELD THE STATION! The gangs are broken. The city is yours.");
        if (completion != null)
            completion.CrimeStopped(Mathf.RoundToInt(completion.tierThreeXP * XPMultiplier), Mathf.RoundToInt(CreditsReward), false, 4, gameObject);
        Destroy(gameObject);
    }

    private void Lose()
    {
        over = true;
        Watcher.Retry();
        MultiplayerToast.Show("The station fell. Regroup and head back to the station to try again.");
        Destroy(gameObject);
    }

    private void BuildHud()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("FinalStandCanvas", 55);
        hud = RuntimeUI.Text("FinalStand", canvas.transform, "", 40, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(900f, 110f));
        hud.richText = true;
        hud.color = new Color(1f, 0.45f, 0.35f);
        hud.fontStyle = FontStyles.Bold;
        hud.raycastTarget = false;
    }

    /// <summary>Testing (dev console): start the Final Stand now, wherever you are.</summary>
    public static bool DebugStart()
    {
        CrimeSpawner spawner = CrimeSpawner.Instance;
        if (CrimeNet.IsClient || AnyActive || spawner == null)
            return false;
        int seed = Random.Range(1, int.MaxValue);
        GameObject siege = Build(seed, spawner);
        if (siege == null)
            return false;
        CrimeNet.HostSpawned(siege, Key, seed);
        return true;
    }

    // ---------------------------------------------------------------- Starting it (host / single player)

    /// <summary>Watches for the finale to be ready and starts it when you walk up to the station.</summary>
    private class Watcher : MonoBehaviour
    {
        private static float retryAt;
        private bool told;
        private float checkTimer;

        public static void Retry() => retryAt = Time.time + 60f;

        private void Update()
        {
            if ((checkTimer -= Time.deltaTime) > 0f)
                return;
            checkTimer = 1f;
            if (CrimeNet.IsClient || AnyActive || Won || Time.time < retryAt || !Ready())
                return;
            CrimeSpawner spawner = CrimeSpawner.Instance;
            Transform me = LocalPlayer.Transform;
            if (spawner == null || me == null)
                return;

            Vector3 station = PoliceDispatch.StationPosition();
            if (!told)
            {
                told = true;
                MultiplayerToast.Show("Every district is clean... and every gang is furious. Head to the police station for the FINAL STAND.");
            }
            if ((me.position - station).sqrMagnitude > StartDistance * StartDistance)
                return;

            int seed = Random.Range(1, int.MaxValue);
            GameObject siege = Build(seed, spawner);
            if (siege != null)
                CrimeNet.HostSpawned(siege, Key, seed);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name == MultiplayerSession.GameScene && FindFirstObjectByType<Watcher>() == null)
            new GameObject("StationSiegeWatcher").AddComponent<Watcher>();
    }
}
