using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Police officers you hire at the station: one for each of Tier I, II and III. While an officer is
/// on duty they drive out in a squad car (lights and siren) to crimes of their tier, deal with them,
/// and you get half the usual pay. They leave a crime alone if you're already there.
///
/// Online only the host's officers work (they clear the crime for the whole team), so teammates'
/// hires take effect when they play single player or host.
/// </summary>
public static class PoliceBots
{
    public const int Tiers = 3;
    public const float PayShare = 0.5f;

    public static readonly string[][] TierTags =
    {
        new[] { "crimeOne", "crimeTwo" },
        new[] { "crimeThree", "crimeFour", "crimeSeven" },
        new[] { "crimeFive", "crimeSix" },
    };
    public static readonly string[] TierCrimes =
    {
        "Illegal Parking, Graffiti",
        "Street Fight, Drug Deal, Vandalism",
        "Armed Robbery, Bomb Plant",
    };
    private static readonly int[] Costs = { 1500, 4000, 9000 };
    private static readonly int[] Levels = { 1, 3, 6 };              // when the tier's first crime unlocks
    private static readonly float[] WorkTimes = { 8f, 15f, 25f };    // seconds on scene

    public static int HireCost(int tier) => Costs[tier - 1];
    public static int RequiredLevel(int tier) => Levels[tier - 1];
    public static float WorkSeconds(int tier) => WorkTimes[tier - 1];

    public static bool IsHired(int tier) => GameSave.GetInt("PoliceBotHired" + tier, 0) == 1;
    public static bool OnDuty(int tier) => IsHired(tier) && GameSave.GetInt("PoliceBotDuty" + tier, 1) == 1;

    public static int HiredCount
    {
        get
        {
            int n = 0;
            for (int t = 1; t <= Tiers; t++)
                if (IsHired(t)) n++;
            return n;
        }
    }

    public static bool TryHire(int tier, PlayerData data)
    {
        if (IsHired(tier) || data == null || data.level < RequiredLevel(tier) || data.credits < HireCost(tier))
            return false;
        data.credits -= HireCost(tier);
        GameSave.SetInt("PoliceBotHired" + tier, 1);
        GameSave.SetInt("PoliceBotDuty" + tier, 1);
        GameSave.SetInt("Credits", data.credits);
        GameSave.Save();
        return true;
    }

    public static void SetDuty(int tier, bool on)
    {
        GameSave.SetInt("PoliceBotDuty" + tier, on ? 1 : 0);
        GameSave.Save();
    }

    public static void ForgetSave()
    {
        for (int t = 1; t <= Tiers; t++)
        {
            GameSave.DeleteKey("PoliceBotHired" + t);
            GameSave.DeleteKey("PoliceBotDuty" + t);
        }
        GameSave.DeleteKey("PoliceBots");
        GameSave.DeleteKey("PoliceBotsDuty");
    }

    // Saves from before tiers: "PoliceBots" was how many Tier 1 officers you had. Each one becomes
    // an officer for the next tier up, so nobody loses what they paid for.
    private static void MigrateOldSave()
    {
        int old = GameSave.GetInt("PoliceBots", 0);
        if (old <= 0)
            return;
        bool duty = GameSave.GetInt("PoliceBotsDuty", 1) == 1;
        for (int t = 1; t <= Mathf.Min(old, Tiers); t++)
        {
            GameSave.SetInt("PoliceBotHired" + t, 1);
            GameSave.SetInt("PoliceBotDuty" + t, duty ? 1 : 0);
        }
        GameSave.DeleteKey("PoliceBots");
        GameSave.DeleteKey("PoliceBotsDuty");
        GameSave.Save();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        MigrateOldSave();

        if (scene.name == MultiplayerSession.GameScene && Object.FindFirstObjectByType<PoliceDispatch>() == null)
            new GameObject("PoliceDispatch").AddComponent<PoliceDispatch>();

        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (UpgradeManager m in root.GetComponentsInChildren<UpgradeManager>(true))
                if (m.GetComponent<PoliceBotsPanel>() == null)
                    m.gameObject.AddComponent<PoliceBotsPanel>();
    }
}

/// <summary>In the city (host or single player): sends each tier's officer to a crime of their tier.</summary>
public class PoliceDispatch : MonoBehaviour
{
    private const float Speed = 14f;
    private const float PlayerHandlingDistance = 25f;

    private readonly PoliceBotCar[] busy = new PoliceBotCar[PoliceBots.Tiers + 1];
    private float checkTimer;

    private void Update()
    {
        if ((checkTimer -= Time.deltaTime) > 0f)
            return;
        checkTimer = 2f;

        if (CrimeNet.IsClient || CrimeSpawner.Instance == null)
            return;

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
        {
            if (busy[tier] != null || !PoliceBots.OnDuty(tier))
                continue;

            // The nearest free crime of this tier
            GameObject best = null;
            float bestSq = float.MaxValue;
            Vector3 from = StationPosition();
            foreach (string tag in PoliceBots.TierTags[tier - 1])
            {
                foreach (GameObject crime in GameObject.FindGameObjectsWithTag(tag))
                {
                    if (crime == null || PoliceBotCar.IsAssigned(crime) || PlayerNear(crime.transform.position))
                        continue;
                    float d = (crime.transform.position - from).sqrMagnitude;
                    if (d < bestSq) { bestSq = d; best = crime; }
                }
            }
            if (best != null)
                busy[tier] = PoliceBotCar.Dispatch(from, best, tier, Speed, PoliceBots.WorkSeconds(tier));
        }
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
    public int Tier { get; private set; } = 1;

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

    public static PoliceBotCar Dispatch(Vector3 from, GameObject crime, int tier, float speed, float workSeconds)
    {
        WaypointNode start = Nearest(from), goal = Nearest(crime.transform.position);
        List<Vector3> route = start != null && goal != null ? Route(start, goal) : null;

        GameObject car = Rig(BuildCar(), out float groundOffset);
        PoliceBotCar bot = car.AddComponent<PoliceBotCar>();
        bot.groundOffset = groundOffset;
        bot.Crime = crime;
        bot.Tier = tier;
        bot.speed = speed;
        bot.workSeconds = workSeconds;
        if (route != null && route.Count > 0)
        {
            bot.path.AddRange(route);
            car.transform.position = route[0];
            if (route.Count > 1)
            {
                Vector3 dir = route[1] - route[0];
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    car.transform.rotation = Quaternion.LookRotation(dir);
            }
            bot.SitOnRoad(true);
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

    private float groundOffset;
    private float groundTimer;

    // The cop car model faces backwards from its root, and its root sits above the wheels. Put it
    // under a rig that faces the way it drives, with the wheels at the rig's origin.
    private static GameObject Rig(GameObject model, out float groundOffset)
    {
        var rig = new GameObject("PoliceOfficerCar");
        bool copCar = model.GetComponent<RemoteCar>() != null;
        model.transform.SetParent(rig.transform, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = copCar ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;

        // Lowest point of the body (the tyres) relative to the rig
        float bottom = 0f;
        bool any = false;
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            float y = r.bounds.min.y - rig.transform.position.y;
            if (!any || y < bottom) { bottom = y; any = true; }
        }
        model.transform.localPosition = new Vector3(0f, any ? -bottom : 0f, 0f);
        groundOffset = 0f;
        return rig;
    }

    // Keep the wheels on the road (the waypoints aren't exactly at road height)
    private void SitOnRoad(bool now = false)
    {
        if (!now && (groundTimer -= Time.deltaTime) > 0f)
            return;
        groundTimer = 0.1f;
        Vector3 p = transform.position;
        RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 4f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            if (h.rigidbody != null && !h.rigidbody.isKinematic)
                continue; // other cars, the player
            if (h.transform.IsChildOf(transform))
                continue;
            if (h.distance < best) { best = h.distance; p.y = h.point.y + groundOffset; }
        }
        if (best < float.MaxValue)
            transform.position = p;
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
        SitOnRoad();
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
            string what = CrimesHud.NameForTag(crime.tag);
            RemoveCrime(crime);

            CrimeCompletion completion = FindFirstObjectByType<CrimeCompletion>();
            PlayerData data = LocalPlayer.Data;
            if (completion != null && data != null)
            {
                int fullXP = Tier == 3 ? completion.tierThreeXP : Tier == 2 ? completion.tierTwoXP : completion.tierOneXP;
                int fullCredits = Tier == 3 ? completion.tierThreeCredits : Tier == 2 ? completion.tierTwoCredits : completion.tierOneCredits;
                int xp = Mathf.RoundToInt(fullXP * PoliceBots.PayShare);
                int credits = Mathf.RoundToInt(fullCredits * PoliceBots.PayShare);
                data.AddCredits(credits);
                data.AddXP(xp);
                ShiftStats.Credits += credits;
                ShiftStats.XP += xp;
                MultiplayerToast.Show("Your Tier " + CrimesHud.TierLabel(Tier) + " officer handled " + what + ": +" + credits + " credits, +" + xp + " XP");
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


/// <summary>
/// In the upgrade store: a "POLICE OFFICERS" card that opens the officers screen, where you hire one
/// officer for each of Tier I, II and III and put them on or off duty.
/// </summary>
public class PoliceBotsPanel : MonoBehaviour
{
    private UpgradeManager manager;
    private Canvas canvas;
    private GameObject card, screen;
    private CanvasGroup screenGroup;
    private RectTransform screenContent;
    private float shownFor;
    private TextMeshProUGUI cardStatus, credits;

    private readonly TextMeshProUGUI[] status = new TextMeshProUGUI[PoliceBots.Tiers + 1];
    private readonly Button[] action = new Button[PoliceBots.Tiers + 1];
    private readonly Image[] dutyLight = new Image[PoliceBots.Tiers + 1];

    private static readonly Color OnColor = new Color(0.35f, 0.9f, 0.45f);
    private static readonly Color OffColor = new Color(1f, 1f, 1f, 0.35f);

    private void Start()
    {
        manager = GetComponent<UpgradeManager>();
        canvas = RuntimeUI.CreateOverlayCanvas("PoliceOfficersCanvas", 200);
        canvas.transform.SetParent(transform, false);
        RuntimeUI.EnsureEventSystem();

        // The card in the store
        Image bg = RuntimeUI.Panel("Card", canvas.transform, new Vector2(1f, 0.5f), new Vector2(-240f, 0f),
            new Vector2(400f, 230f), RuntimeUI.PanelColor);
        card = bg.gameObject;
        RuntimeUI.Text("Title", bg.transform, "POLICE OFFICERS", 32, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(380f, 44f));
        cardStatus = RuntimeUI.Text("Status", bg.transform, "", 22, new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(360f, 40f));
        cardStatus.richText = true;
        Button open = RuntimeUI.Button("Open", bg.transform, "MANAGE SQUAD", new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(300f, 58f), OpenScreen);
        open.GetComponentInChildren<TextMeshProUGUI>().fontSize = 26;
        ButtonJuice.Add(open);

        BuildScreen();
        screen.SetActive(false);
        Refresh();
    }

    private void BuildScreen()
    {
        Image dim = RuntimeUI.Panel("OfficersScreen", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.95f));
        RuntimeUI.Stretch(dim.rectTransform);
        screen = dim.gameObject;
        screenGroup = screen.AddComponent<CanvasGroup>();
        screenContent = RuntimeUI.Rect("Content", screen.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(screenContent);

        RuntimeUI.Text("Title", screenContent, "POLICE OFFICERS", 60, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(1000f, 70f));
        RuntimeUI.Text("Info", screenContent,
            "One officer per tier. On duty, they drive out in a squad car and clear crimes of their tier for half pay.\nIf you're already at the crime, they leave it to you. Online, the host's officers work for the whole team.",
            22, new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(1400f, 70f)).color = new Color(1f, 1f, 1f, 0.75f);
        credits = RuntimeUI.Text("Credits", screenContent, "", 28, new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(600f, 40f));
        credits.color = new Color(1f, 0.84f, 0.3f);

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
            BuildTierCard(tier, (tier - 2) * 540f);

        Button back = RuntimeUI.Button("Back", screenContent, "BACK", new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(300f, 60f), CloseScreen);
        back.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
        ButtonJuice.Add(back);
    }

    private void BuildTierCard(int tier, float x)
    {
        Color tc = CrimesHud.TierColor(tier);
        Image c = RuntimeUI.Panel("Tier" + tier, screenContent, new Vector2(0.5f, 0.5f), new Vector2(x, -50f), new Vector2(480f, 560f), RuntimeUI.PanelColor);
        RuntimeUI.Panel("Stripe", c.transform, new Vector2(0.5f, 1f), new Vector2(0f, -5f), new Vector2(480f, 10f), tc).raycastTarget = false;

        Image badge = RuntimeUI.Panel("Badge", c.transform, new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(110f, 80f), tc);
        badge.raycastTarget = false;
        TextMeshProUGUI bl = RuntimeUI.Text("BadgeText", badge.transform, CrimesHud.TierLabel(tier), 46, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 80f));
        bl.color = new Color(0.05f, 0.05f, 0.05f);
        bl.fontStyle = FontStyles.Bold;

        TextMeshProUGUI title = RuntimeUI.Text("Title", c.transform, "TIER " + CrimesHud.TierLabel(tier) + " OFFICER", 34,
            new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(440f, 46f));
        title.color = tc;
        RuntimeUI.Text("Handles", c.transform, "Handles: " + PoliceBots.TierCrimes[tier - 1], 22,
            new Vector2(0.5f, 1f), new Vector2(0f, -222f), new Vector2(420f, 60f)).color = new Color(1f, 1f, 1f, 0.85f);
        RuntimeUI.Text("Terms", c.transform, PoliceBots.WorkSeconds(tier).ToString("0") + "s on scene  |  half pay", 20,
            new Vector2(0.5f, 1f), new Vector2(0f, -276f), new Vector2(420f, 30f)).color = new Color(1f, 1f, 1f, 0.6f);

        dutyLight[tier] = RuntimeUI.Panel("DutyLight", c.transform, new Vector2(0.5f, 1f), new Vector2(-150f, -350f), new Vector2(18f, 18f), OffColor);
        status[tier] = RuntimeUI.Text("Status", c.transform, "", 26, new Vector2(0.5f, 1f), new Vector2(10f, -350f), new Vector2(320f, 40f));

        int t = tier;
        action[tier] = RuntimeUI.Button("Action", c.transform, "", new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(360f, 64f), () => Press(t));
        action[tier].GetComponentInChildren<TextMeshProUGUI>().fontSize = 26;
        ButtonJuice.Add(action[tier]);
    }

    private void OpenScreen()
    {
        screen.SetActive(true);
        card.SetActive(false);
        shownFor = 0f;
        Refresh();
    }

    private void CloseScreen()
    {
        screen.SetActive(false);
        card.SetActive(true);
        Refresh();
    }

    private void Press(int tier)
    {
        if (!PoliceBots.IsHired(tier))
        {
            if (manager == null || !PoliceBots.TryHire(tier, manager.playerData))
                return;
            if (manager.upgradeSoundEffects != null && manager.upgradeSound != null)
                manager.upgradeSoundEffects.PlayOneShot(manager.upgradeSound);
            manager.SendMessage("UpdateUI", SendMessageOptions.DontRequireReceiver); // the credits shown
        }
        else
            PoliceBots.SetDuty(tier, !PoliceBots.OnDuty(tier));
        Refresh();
    }

    private void Refresh()
    {
        PlayerData data = manager != null ? manager.playerData : null;
        int level = data != null ? data.level : 1;

        int hired = PoliceBots.HiredCount, onDuty = 0;
        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
            if (PoliceBots.OnDuty(tier)) onDuty++;
        cardStatus.text = hired == 0 ? "No officers yet" : hired + " / " + PoliceBots.Tiers + " hired, " + onDuty + " on duty";

        if (!screen.activeSelf)
            return;
        credits.text = data != null ? "Credits: $" + data.credits.ToString("N0") : "";

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
        {
            TextMeshProUGUI label = action[tier].GetComponentInChildren<TextMeshProUGUI>();
            if (!PoliceBots.IsHired(tier))
            {
                bool levelOk = level >= PoliceBots.RequiredLevel(tier);
                status[tier].text = levelOk ? "NOT HIRED" : "UNLOCKS AT LEVEL " + PoliceBots.RequiredLevel(tier);
                status[tier].color = OffColor;
                dutyLight[tier].color = OffColor;
                label.text = "HIRE  $" + PoliceBots.HireCost(tier).ToString("N0");
                action[tier].interactable = levelOk && data != null && data.credits >= PoliceBots.HireCost(tier);
            }
            else
            {
                bool on = PoliceBots.OnDuty(tier);
                status[tier].text = on ? "ON DUTY" : "OFF DUTY";
                status[tier].color = on ? OnColor : OffColor;
                // The duty light blinks like a light bar while they're working
                bool blink = Mathf.Repeat(Time.unscaledTime * 2f, 1f) < 0.5f;
                dutyLight[tier].color = on ? (blink ? new Color(0.95f, 0.2f, 0.2f) : new Color(0.25f, 0.45f, 1f)) : OffColor;
                label.text = on ? "SEND OFF DUTY" : "PUT ON DUTY";
                action[tier].interactable = true;
            }
        }
    }

    private void Update()
    {
        if (screen != null && screen.activeSelf)
        {
            // Fades and rises in
            shownFor += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.3f), 3f);
            screenGroup.alpha = k;
            screenContent.anchoredPosition = new Vector2(0f, Mathf.Lerp(-40f, 0f, k));

            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
                CloseScreen();
        }

        // Credits change elsewhere on this screen (other upgrades), and the duty lights blink
        if (Time.frameCount % 10 == 0)
            Refresh();
    }
}
