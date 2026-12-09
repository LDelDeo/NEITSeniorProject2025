using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Police officers you hire in the upgrade store (up to 3). While they're on Tier 1 duty, an
/// officer drives out from the station to each Tier 1 crime (illegal parking, graffiti), deals with
/// it, and you get half the usual pay. They leave a crime alone if you're already there.
///
/// Online only the host's officers work (they clear the crime for the whole team), so teammates'
/// hires take effect when they play single player or host.
/// </summary>
public static class PoliceBots
{
    public const int MaxOfficers = 3;
    private const string HiredKey = "PoliceBots";
    private const string DutyKey = "PoliceBotsDuty";
    public const float PayShare = 0.5f;

    public static int Hired => Mathf.Clamp(GameSave.GetInt(HiredKey, 0), 0, MaxOfficers);
    public static bool OnDuty => GameSave.GetInt(DutyKey, 1) == 1;

    public static int HireCost(int alreadyHired) => alreadyHired == 0 ? 1500 : alreadyHired == 1 ? 3000 : 5000;

    public static bool TryHire(PlayerData data)
    {
        int n = Hired;
        if (n >= MaxOfficers || data == null || data.credits < HireCost(n))
            return false;
        data.credits -= HireCost(n);
        GameSave.SetInt(HiredKey, n + 1);
        GameSave.SetInt("Credits", data.credits);
        GameSave.Save();
        return true;
    }

    public static void SetDuty(bool on)
    {
        GameSave.SetInt(DutyKey, on ? 1 : 0);
        GameSave.Save();
    }

    public static void ForgetSave()
    {
        GameSave.DeleteKey(HiredKey);
        GameSave.DeleteKey(DutyKey);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name == MultiplayerSession.GameScene && Object.FindFirstObjectByType<PoliceDispatch>() == null)
            new GameObject("PoliceDispatch").AddComponent<PoliceDispatch>();

        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (UpgradeManager m in root.GetComponentsInChildren<UpgradeManager>(true))
                if (m.GetComponent<PoliceBotsPanel>() == null)
                    m.gameObject.AddComponent<PoliceBotsPanel>();
    }
}

/// <summary>In the city (host or single player): sends free officers to Tier 1 crimes.</summary>
public class PoliceDispatch : MonoBehaviour
{
    private static readonly string[] Tier1Tags = { "crimeOne", "crimeTwo" };
    private const float Speed = 14f;
    private const float WorkSeconds = 8f;
    private const float PlayerHandlingDistance = 25f;

    private readonly List<PoliceBotCar> busy = new List<PoliceBotCar>();
    private float checkTimer;

    private void Update()
    {
        if ((checkTimer -= Time.deltaTime) > 0f)
            return;
        checkTimer = 2f;
        busy.RemoveAll(b => b == null);

        if (CrimeNet.IsClient || !PoliceBots.OnDuty || busy.Count >= PoliceBots.Hired || CrimeSpawner.Instance == null)
            return;

        foreach (string tag in Tier1Tags)
        {
            foreach (GameObject crime in GameObject.FindGameObjectsWithTag(tag))
            {
                if (busy.Count >= PoliceBots.Hired)
                    return;
                if (crime == null || Assigned(crime) || PlayerNear(crime.transform.position))
                    continue;
                PoliceBotCar bot = PoliceBotCar.Dispatch(StationPosition(), crime, Speed, WorkSeconds);
                if (bot != null)
                    busy.Add(bot);
            }
        }
    }

    private bool Assigned(GameObject crime)
    {
        foreach (PoliceBotCar b in busy)
            if (b != null && b.Crime == crime)
                return true;
        return false;
    }

    public static bool PlayerNear(Vector3 at)
    {
        float sq = PlayerHandlingDistance * PlayerHandlingDistance;
        if (LocalPlayer.Transform != null && (LocalPlayer.Transform.position - at).sqrMagnitude < sq)
            return true;
        if (MultiplayerSession.IsOnline)
            foreach (NetworkPlayer np in NetworkPlayer.All)
                if (np != null && np.IsSpawned && !np.IsOwner && np.InCity.Value && (np.transform.position - at).sqrMagnitude < sq)
                    return true;
        return false;
    }

    private static Vector3? station;

    private static Vector3 StationPosition()
    {
        if (station == null)
        {
            foreach (EnterUpgradeScene e in FindObjectsByType<EnterUpgradeScene>(FindObjectsSortMode.None))
                if (e.gameScene != null && e.gameScene.Contains("Upgrade"))
                    station = e.transform.position;
            if (station == null)
                station = LocalPlayer.Transform != null ? LocalPlayer.Transform.position : Vector3.zero;
        }
        return station.Value;
    }
}

/// <summary>One officer's patrol car: drives the roads to a crime, deals with it, and drives off.</summary>
public class PoliceBotCar : MonoBehaviour
{
    public GameObject Crime { get; private set; }

    private static readonly List<PoliceBotCar> all = new List<PoliceBotCar>();
    private void Awake() => all.Add(this);
    private void OnDestroy() => all.Remove(this);

    /// <summary>Is an officer on the way to (or working) this crime?</summary>
    public static bool IsAssigned(GameObject crime)
    {
        foreach (PoliceBotCar b in all)
            if (b != null && b.Crime == crime && !b.leaving)
                return true;
        return false;
    }

    private readonly List<Vector3> path = new List<Vector3>();
    private int index;
    private float speed, workSeconds, workTimer;
    private bool working, leaving;
    private float lifetime;

    private static Material paint;

    public static PoliceBotCar Dispatch(Vector3 from, GameObject crime, float speed, float workSeconds)
    {
        WaypointNode start = Nearest(from), goal = Nearest(crime.transform.position);
        List<Vector3> route = start != null && goal != null ? Route(start, goal) : null;

        GameObject car = BuildCar();
        PoliceBotCar bot = car.AddComponent<PoliceBotCar>();
        bot.Crime = crime;
        bot.speed = speed;
        bot.workSeconds = workSeconds;
        if (route != null && route.Count > 0)
        {
            bot.path.AddRange(route);
            car.transform.position = route[0];
        }
        else
        {
            // No road route: the officer just gets there after the time it would take
            car.transform.position = crime.transform.position + Vector3.right * 6f;
            car.SetActive(false);
            bot.workTimer = -Vector3.Distance(from, crime.transform.position) / speed;
            bot.working = true;
        }
        return bot;
    }

    private static GameObject BuildCar()
    {
        // Your own cop car (standard paint), light bar on and siren going
        RemoteCar copCar = RemoteCar.CreateUnowned("PoliceOfficerCar");
        if (copCar != null)
        {
            GameObject cop = copCar.gameObject;
            foreach (Collider c in cop.GetComponentsInChildren<Collider>(true))
                c.enabled = false; // a ghost on the roads: it never bumps into traffic or you
            foreach (Light l in cop.GetComponentsInChildren<Light>(true))
                l.shadows = LightShadows.None;
            AudioClip siren = LocalPlayer.Car != null ? LocalPlayer.Car.siren : null;
            if (siren != null)
            {
                AudioSource a = cop.AddComponent<AudioSource>();
                a.clip = siren;
                a.loop = true;
                a.spatialBlend = 1f;
                a.rolloffMode = AudioRolloffMode.Linear;
                a.minDistance = 8f;
                a.maxDistance = 90f;
                a.volume = 0.6f;
                a.dopplerLevel = 0f;
                a.Play();
            }
            return cop;
        }

        NPCCarSpawner spawner = FindFirstObjectByType<NPCCarSpawner>();
        GameObject prefab = null;
        if (spawner != null && spawner.carPrefabs != null)
            foreach (GameObject p in spawner.carPrefabs)
                if (p != null) { prefab = p; break; }

        GameObject car;
        if (prefab != null)
        {
            GameObject holder = new GameObject("BotHolder");
            holder.SetActive(false);
            car = Instantiate(prefab, holder.transform);
            foreach (NPCCarRoute r in car.GetComponentsInChildren<NPCCarRoute>(true))
                DestroyImmediate(r);
            car.transform.SetParent(null, false);
            Destroy(holder);
        }
        else
            car = GameObject.CreatePrimitive(PrimitiveType.Cube);

        car.name = "PoliceOfficerCar";
        // A ghost on the roads: it never bumps into traffic or you
        foreach (Collider c in car.GetComponentsInChildren<Collider>(true))
            c.enabled = false;
        foreach (Rigidbody rb in car.GetComponentsInChildren<Rigidbody>(true))
            rb.isKinematic = true;

        if (paint == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");
            paint = new Material(lit) { color = new Color(0.08f, 0.12f, 0.3f) };
        }
        foreach (MeshRenderer mr in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] mats = mr.sharedMaterials;
            if (mats.Length > 0)
            {
                mats[0] = paint;
                mr.sharedMaterials = mats;
            }
        }
        car.SetActive(true);
        return car;
    }

    // Red and blue flashing on the light bar
    private Light[] red, blue;

    private void FlashLights()
    {
        if (red == null)
        {
            var r = new List<Light>();
            var b = new List<Light>();
            foreach (Light l in GetComponentsInChildren<Light>(true))
            {
                if (l.color.r > l.color.b * 1.3f && l.color.g < 0.6f) r.Add(l);
                else if (l.color.b > l.color.r * 1.3f) b.Add(l);
            }
            red = r.ToArray();
            blue = b.ToArray();
        }
        bool redOn = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
        foreach (Light l in red) if (l != null) l.enabled = redOn;
        foreach (Light l in blue) if (l != null) l.enabled = !redOn;
    }

    private void Update()
    {
        FlashLights();
        lifetime += Time.deltaTime;
        if (lifetime > 300f)
        {
            Destroy(gameObject);
            return;
        }

        // Someone else got there first (you, or the crime timed out)
        if (!leaving && Crime == null)
            Leave();

        if (working)
        {
            if (Crime != null && PoliceDispatch.PlayerNear(Crime.transform.position))
            {
                Leave(); // you turned up: it's yours
                return;
            }
            workTimer += Time.deltaTime;
            if (workTimer >= workSeconds)
                Resolve();
            return;
        }

        if (index >= path.Count)
        {
            if (leaving)
                Destroy(gameObject);
            else
                working = true;
            return;
        }

        Vector3 target = path[index];
        Vector3 to = target - transform.position;
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        if (flat.magnitude < 1.5f)
        {
            index++;
            return;
        }
        Quaternion look = Quaternion.LookRotation(flat.normalized);
        float angle = Quaternion.Angle(transform.rotation, look);
        float s = speed * (angle > 60f ? 0.4f : angle > 25f ? 0.7f : 1f);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 200f * Time.deltaTime);
        transform.position = Vector3.MoveTowards(transform.position, target, s * Time.deltaTime);
    }

    private void Leave()
    {
        leaving = true;
        working = false;
        if (!gameObject.activeSelf)
        {
            Destroy(gameObject);
            return;
        }
        // Drive back the way it came
        path.Reverse();
        index = 0;
    }

    private void Resolve()
    {
        GameObject crime = Crime;
        Crime = null;
        if (crime != null)
        {
            string what = crime.CompareTag("crimeOne") ? "Illegal Parking" : "Graffiti";
            RemoveCrime(crime);

            CrimeCompletion completion = FindFirstObjectByType<CrimeCompletion>();
            PlayerData data = LocalPlayer.Data;
            if (completion != null && data != null)
            {
                int xp = Mathf.RoundToInt(completion.tierOneXP * PoliceBots.PayShare);
                int credits = Mathf.RoundToInt(completion.tierOneCredits * PoliceBots.PayShare);
                data.AddCredits(credits);
                data.AddXP(xp);
                ShiftStats.Credits += credits;
                ShiftStats.XP += xp;
                MultiplayerToast.Show("Your officer handled " + what + ": +" + credits + " credits, +" + xp + " XP");
            }
        }
        if (!gameObject.activeSelf)
            Destroy(gameObject);
        else
            Leave();
    }

    // Same cleanup as a crime ending: its map marker can live outside the crime object
    private static void RemoveCrime(GameObject crime)
    {
        foreach (MonoBehaviour script in crime.GetComponents<MonoBehaviour>())
        {
            if (script == null)
                continue;
            FieldInfo f = script.GetType().GetField("exclamationPoint", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.FieldType == typeof(GameObject) && f.GetValue(script) is GameObject marker && marker != null)
                Destroy(marker);
        }
        Destroy(crime); // online: tells the team it ended (no pay for them)
    }

    // ---------------------------------------------------------------- Roads

    private static WaypointNode[] nodes;

    private static WaypointNode Nearest(Vector3 at)
    {
        if (nodes == null || nodes.Length == 0 || nodes[0] == null)
            nodes = FindObjectsByType<WaypointNode>(FindObjectsSortMode.None);
        WaypointNode best = null;
        float bestSq = float.MaxValue;
        foreach (WaypointNode n in nodes)
        {
            if (n == null) continue;
            float d = (n.transform.position - at).sqrMagnitude;
            if (d < bestSq) { bestSq = d; best = n; }
        }
        return best;
    }

    // Shortest hop count over the road graph
    private static List<Vector3> Route(WaypointNode start, WaypointNode goal)
    {
        var came = new Dictionary<WaypointNode, WaypointNode> { [start] = null };
        var queue = new Queue<WaypointNode>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            WaypointNode n = queue.Dequeue();
            if (n == goal)
                break;
            if (n.neighbors == null)
                continue;
            foreach (WaypointNode next in n.neighbors)
            {
                if (next == null || came.ContainsKey(next))
                    continue;
                came[next] = n;
                queue.Enqueue(next);
            }
        }
        if (!came.ContainsKey(goal))
            return null;
        var route = new List<Vector3>();
        for (WaypointNode n = goal; n != null; n = came[n])
            route.Add(n.transform.position);
        route.Reverse();
        return route;
    }
}

/// <summary>The "Police Officers" card in the upgrade store: hire officers and put them on duty.</summary>
public class PoliceBotsPanel : MonoBehaviour
{
    private UpgradeManager manager;
    private Canvas canvas;
    private TextMeshProUGUI status;
    private Button hire, duty;

    private void Start()
    {
        manager = GetComponent<UpgradeManager>();
        canvas = RuntimeUI.CreateOverlayCanvas("PoliceOfficersCanvas", 50);
        canvas.transform.SetParent(transform, false);
        RuntimeUI.EnsureEventSystem();

        Image bg = RuntimeUI.Panel("Card", canvas.transform, new Vector2(1f, 0.5f), new Vector2(-240f, 0f),
            new Vector2(400f, 330f), RuntimeUI.PanelColor);
        RuntimeUI.Text("Title", bg.transform, "POLICE OFFICERS", 32, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(380f, 44f));
        RuntimeUI.Text("Info", bg.transform, "Officers drive out and handle Tier 1 crimes for you (half pay). They leave it to you if you're already there.",
            19, new Vector2(0.5f, 1f), new Vector2(0f, -96f), new Vector2(360f, 80f));
        status = RuntimeUI.Text("Status", bg.transform, "", 24, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(360f, 36f));
        hire = RuntimeUI.Button("Hire", bg.transform, "", new Vector2(0.5f, 0f), new Vector2(0f, 104f), new Vector2(300f, 54f), Hire);
        duty = RuntimeUI.Button("Duty", bg.transform, "", new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(300f, 54f), ToggleDuty);
        foreach (Button b in new[] { hire, duty })
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 26;
        ButtonJuice.Add(hire);
        ButtonJuice.Add(duty);
        Refresh();
    }

    private void Hire()
    {
        if (manager == null || !PoliceBots.TryHire(manager.playerData))
            return;
        if (manager.upgradeSoundEffects != null && manager.upgradeSound != null)
            manager.upgradeSoundEffects.PlayOneShot(manager.upgradeSound);
        manager.SendMessage("UpdateUI", SendMessageOptions.DontRequireReceiver); // the credits shown
        Refresh();
    }

    private void ToggleDuty()
    {
        PoliceBots.SetDuty(!PoliceBots.OnDuty);
        Refresh();
    }

    private void Refresh()
    {
        int n = PoliceBots.Hired;
        status.text = "Hired: " + n + " / " + PoliceBots.MaxOfficers;
        TextMeshProUGUI hireLabel = hire.GetComponentInChildren<TextMeshProUGUI>();
        if (n >= PoliceBots.MaxOfficers)
        {
            hireLabel.text = "FULL SQUAD";
            hire.interactable = false;
        }
        else
        {
            hireLabel.text = "HIRE  $" + PoliceBots.HireCost(n).ToString("N0");
            hire.interactable = manager != null && manager.playerData != null && manager.playerData.credits >= PoliceBots.HireCost(n);
        }
        duty.GetComponentInChildren<TextMeshProUGUI>().text = "TIER 1 DUTY: " + (PoliceBots.OnDuty ? "ON" : "OFF");
        duty.gameObject.SetActive(n > 0);
    }

    private void Update()
    {
        // Credits change elsewhere on this screen (other upgrades)
        if (Time.frameCount % 15 == 0)
            Refresh();
    }
}
