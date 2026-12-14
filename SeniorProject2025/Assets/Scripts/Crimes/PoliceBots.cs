using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Police officers you hire at the player upgrades NPC (POLICE OFFICERS): one for each of Tier I,
/// II and III, each a human officer whose look (skin, shirt, pants) you pick. While an officer is on
/// duty they drive out in a squad car (lights and siren) to crimes of their tier, step out and deal
/// with them, and the officer's pay (half the usual reward) is yours. They leave a crime alone if
/// you're already there.
///
/// Online the squad shares them: only one officer of each tier for the whole squad, kept by whoever
/// bought it, and when any officer clears a crime its pay is split evenly between everyone in the
/// session. The host runs the officers (its own and everyone else's, from their synced hires).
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

    /// <summary>The tier of a crime from its tag (fallback if it isn't one of the tiered crimes).</summary>
    public static int TierOfTag(string tag, int fallback)
    {
        for (int t = 0; t < TierTags.Length; t++)
            if (System.Array.IndexOf(TierTags[t], tag) >= 0)
                return t + 1;
        return fallback;
    }
    public static int RequiredLevel(int tier) => Levels[tier - 1];
    public static float WorkSeconds(int tier) => WorkTimes[tier - 1] * Station.OfficerWorkMultiplier;

    // ---------------------------------------------------------------- Districts and wages

    private static readonly int[] Wages = { 40, 90, 180 };              // credits per in-game day, on duty only
    public const float DaySeconds = 300f;                                // LightingManager's day length

    public static int Wage(int tier) => Wages[tier - 1];

    /// <summary>The district this officer patrols (only crimes there, up to their tier).</summary>
    public static int DistrictOf(int tier) => Mathf.Clamp(GameSave.GetInt("PoliceBotDistrict" + tier, Districts.Hannara), 0, Districts.Count - 1);

    public static void SetDistrict(int tier, int district)
    {
        GameSave.SetInt("PoliceBotDistrict" + tier, Mathf.Clamp(district, 0, Districts.Count - 1));
        GameSave.Save();
        SyncLocal();
    }

    /// <summary>The station has room for another officer (online: counts the whole squad's).</summary>
    public static bool HasFreeSlot
    {
        get
        {
            int used = 0;
            for (int t = 1; t <= Tiers; t++)
                if (IsHired(t) || TeammateOwner(t) != null) used++;
            return used < Station.OfficerSlots;
        }
    }

    /// <summary>On-duty officers in the squad patrolling a district (stops its Heat creeping up).</summary>
    public static int OnDutyIn(int district)
    {
        int n = 0;
        for (int t = 1; t <= Tiers; t++)
        {
            if (OnDuty(t) && DistrictOf(t) == district) { n++; continue; }
            if (!MultiplayerSession.IsOnline) continue;
            foreach (NetworkPlayer np in NetworkPlayer.All)
                if (np != null && np.IsSpawned && !np.IsOwner && np.OfficerOnDuty(t) && np.OfficerDistrict(t) == district)
                    n++;
        }
        return n;
    }

    private static float wageTimer = -1f;

    /// <summary>Every in-game day, pay your on-duty officers. Can't pay: they go off duty.</summary>
    public static void TickWages(float dt)
    {
        if (wageTimer < 0f) wageTimer = DaySeconds;
        if ((wageTimer -= dt) > 0f)
            return;
        wageTimer = DaySeconds;
        PlayerData data = LocalPlayer.Data;
        if (data == null)
            return;
        int total = 0;
        for (int t = 1; t <= Tiers; t++)
        {
            if (!OnDuty(t)) continue;
            if (data.credits >= Wage(t))
            {
                data.SpendCredits(Wage(t));
                total += Wage(t);
            }
            else
            {
                SetDuty(t, false);
                MultiplayerToast.Show("Couldn't pay " + NameOf(t) + "'s wage ($" + Wage(t) + "). They went off duty.");
            }
        }
        if (total > 0)
            MultiplayerToast.Show("Paid officer wages: -$" + total);
    }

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
        if (IsHired(tier) || data == null || data.level < RequiredLevel(tier) || data.credits < HireCost(tier) || !HasFreeSlot)
            return false;
        if (TeammateOwner(tier) != null)
            return false; // one per squad
        data.credits -= HireCost(tier);
        GameSave.SetInt("PoliceBotHired" + tier, 1);
        GameSave.SetInt("PoliceBotDuty" + tier, 1);
        GameSave.SetInt("Credits", data.credits);
        GameSave.Save();
        Juice.Purchase();
        SyncLocal();
        return true;
    }

    public static void SetDuty(int tier, bool on)
    {
        GameSave.SetInt("PoliceBotDuty" + tier, on ? 1 : 0);
        GameSave.Save();
        SyncLocal();
    }

    // ---------------------------------------------------------------- Looks and names

    private static readonly string[] Names = { "Ofc. Reyes", "Sgt. Walsh", "Lt. Okafor" };
    private static readonly int[] DefaultSkins = { 2, 5, 3 };

    public const int MaxNameLength = 20;

    /// <summary>Your officer's name (the one you gave them, or the default).</summary>
    public static string NameOf(int tier)
    {
        string custom = GameSave.GetString("PoliceBotName" + tier, "");
        return string.IsNullOrWhiteSpace(custom) ? Names[tier - 1] : custom;
    }

    public static string DefaultName(int tier) => Names[tier - 1];

    public static void SetName(int tier, string name)
    {
        name = (name ?? "").Replace("|", "").Trim();
        if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
        GameSave.SetString("PoliceBotName" + tier, name);
        GameSave.Save();
        SyncLocal();
    }

    /// <summary>The name to show for this tier's officer in the squad: yours, or the teammate's who owns it.</summary>
    public static string SquadNameOf(int tier)
    {
        if (IsHired(tier) || !MultiplayerSession.IsOnline)
            return NameOf(tier);
        NetworkPlayer owner = TeammateOwner(tier);
        if (owner == null) return NameOf(tier);
        string n = owner.OfficerName(tier);
        return string.IsNullOrWhiteSpace(n) ? Names[tier - 1] : n;
    }

    /// <summary>All three names joined for the network.</summary>
    public static string LocalNames => NameOf(1) + "|" + NameOf(2) + "|" + NameOf(3);

    /// <summary>The officer's look, packed like OfficerLook.Packed (always human).</summary>
    public static int LookOf(int tier) => GameSave.GetInt("PoliceBotLook" + tier, DefaultSkins[tier - 1]);

    public static void LookParts(int packed, out int skin, out int shirt, out int pants)
    {
        skin = Mathf.Clamp(packed & 0xFF, 0, OfficerLook.Skins.Length - 1);
        shirt = Mathf.Clamp((packed >> 8) & 0xFF, 0, OfficerLook.Shirts.Length - 1);
        pants = Mathf.Clamp((packed >> 16) & 0xFF, 0, OfficerLook.Pants.Length - 1);
    }

    public static int PackLook(int skin, int shirt, int pants) => skin | (shirt << 8) | (pants << 16);

    public static void SetLook(int tier, int packed)
    {
        GameSave.SetInt("PoliceBotLook" + tier, packed);
        GameSave.Save();
        SyncLocal();
    }

    // 13 bits a look for the network: skin 3, shirt 5, pants 5 (up to 32 shirt and pants colours)
    public const int LookBits = 13;

    private static int Compact(int packed)
    {
        LookParts(packed, out int skin, out int shirt, out int pants);
        return skin | (shirt << 3) | (pants << 8);
    }

    public static int Expand(int compact) => PackLook(compact & 0x7, (compact >> 3) & 0x1F, (compact >> 8) & 0x1F);

    // ---------------------------------------------------------------- Squad (online)

    /// <summary>Bits 0-2: hired Tier I-III. Bits 3-5: on duty. Bits 6-11: each one's district (2 bits).</summary>
    public static int LocalState
    {
        get
        {
            int s = 0;
            for (int t = 1; t <= Tiers; t++)
            {
                if (IsHired(t)) s |= 1 << (t - 1);
                if (OnDuty(t)) s |= 1 << (t + 2);
                s |= (DistrictOf(t) & 0x3) << (6 + 2 * (t - 1));
            }
            return s;
        }
    }

    public static long LocalLooks
    {
        get
        {
            long l = 0;
            for (int t = 1; t <= Tiers; t++)
                l |= (long)Compact(LookOf(t)) << (LookBits * (t - 1));
            return l;
        }
    }

    /// <summary>Tells the squad what officers you have (and how they look).</summary>
    public static void SyncLocal()
    {
        if (!MultiplayerSession.IsOnline)
            return;
        NetworkPlayer me = NetworkPlayer.Local;
        if (me == null || !me.IsSpawned)
            return;
        int state = LocalState;
        long looks = LocalLooks;
        if (me.Officers.Value != state) me.Officers.Value = state;
        if (me.OfficerLooks.Value != looks) me.OfficerLooks.Value = looks;
        string names = LocalNames;
        if (System.Text.Encoding.UTF8.GetByteCount(names) > 120)
            names = DefaultName(1) + "|" + DefaultName(2) + "|" + DefaultName(3); // too long for the network
        if (me.OfficerNames.Value.ToString() != names) me.OfficerNames.Value = names;
    }

    /// <summary>A teammate who already has this tier's officer (online), or null.</summary>
    public static NetworkPlayer TeammateOwner(int tier)
    {
        if (!MultiplayerSession.IsOnline)
            return null;
        foreach (NetworkPlayer np in NetworkPlayer.All)
            if (np != null && np.IsSpawned && !np.IsOwner && np.HasOfficer(tier))
                return np;
        return null;
    }

    public static string PlayerName(NetworkPlayer np) =>
        np == null ? "" : string.IsNullOrEmpty(np.PlayerName.Value.ToString()) ? "A teammate" : np.PlayerName.Value.ToString();

    /// <summary>How many ways an officer's pay is split: everyone in the session.</summary>
    public static int SquadSize
    {
        get
        {
            if (!MultiplayerSession.IsOnline)
                return 1;
            int n = 0;
            foreach (NetworkPlayer np in NetworkPlayer.All)
                if (np != null && np.IsSpawned) n++;
            return Mathf.Max(1, n);
        }
    }

    /// <summary>A share of an officer's pay landing on this machine.</summary>
    public static void ReceivePay(int tier, int credits, int xp, int split, string what, string whose)
    {
        PlayerData data = LocalPlayer.Data;
        if (data != null)
        {
            data.AddCredits(credits);
            data.AddXP(xp);
        }
        else
        {
            GameSave.SetInt("Credits", GameSave.GetInt("Credits", 0) + credits);
            GameSave.Save();
        }
        ShiftStats.Credits += credits;
        ShiftStats.XP += xp;
        string splitText = split > 1 ? "  (split " + split + " ways)" : "";
        MultiplayerToast.Show(whose + " Tier " + CrimesHud.TierLabel(tier) + " officer handled " + what + ": +$" + credits + ", +" + xp + " XP" + splitText);
    }

    public static void ForgetSave()
    {
        for (int t = 1; t <= Tiers; t++)
        {
            GameSave.DeleteKey("PoliceBotHired" + t);
            GameSave.DeleteKey("PoliceBotDuty" + t);
            GameSave.DeleteKey("PoliceBotLook" + t);
            GameSave.DeleteKey("PoliceBotDistrict" + t);
            GameSave.DeleteKey("PoliceBotName" + t);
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

        // The upgrade store's skill tree (officers have their own NPC in the city now)
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (UpgradeManager m in root.GetComponentsInChildren<UpgradeManager>(true))
                if (m.GetComponent<UpgradeSkillTree>() == null)
                    m.gameObject.AddComponent<UpgradeSkillTree>();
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
        PoliceBots.TickWages(Time.deltaTime);
        if ((checkTimer -= Time.deltaTime) > 0f)
            return;
        checkTimer = 2f;

        PoliceBots.SyncLocal();
        if (CrimeNet.IsClient || CrimeSpawner.Instance == null)
            return;

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
        {
            if (busy[tier] != null || !OnDutyInSquad(tier, out int look, out string whose, out int district))
                continue;

            // The nearest free crime in their district, up to their tier. Big crimes in a hot
            // district are left for the players.
            GameObject best = null;
            float bestSq = float.MaxValue;
            Vector3 from = StationPosition();
            for (int crimeTier = 1; crimeTier <= tier; crimeTier++)
            foreach (string tag in PoliceBots.TierTags[crimeTier - 1])
            {
                if (crimeTier == 3 && Districts.Heat(district) > 50f)
                    continue;
                foreach (GameObject crime in GameObject.FindGameObjectsWithTag(tag))
                {
                    if (crime == null || PoliceBotCar.IsAssigned(crime) || PlayerNear(crime.transform.position)
                        || Districts.Of(crime.transform.position) != district)
                        continue;
                    float d = (crime.transform.position - from).sqrMagnitude;
                    if (d < bestSq) { bestSq = d; best = crime; }
                }
            }
            // Reckless drivers (Tier II): chased down by a Tier II or III officer
            if (tier >= 2)
                foreach (PursuitCrime p in PursuitCrime.Active)
                {
                    if (p == null || PoliceBotCar.IsAssigned(p.gameObject) || PlayerNear(p.transform.position)
                        || Districts.Of(p.transform.position) != district)
                        continue;
                    float d = (p.transform.position - from).sqrMagnitude;
                    if (d < bestSq) { bestSq = d; best = p.gameObject; }
                }
            if (best != null)
                busy[tier] = PoliceBotCar.Dispatch(from, best, tier, Speed, PoliceBots.WorkSeconds(tier), look, whose);
        }
    }

    // This tier's officer, if anyone in the squad has one on duty: yours first, then a teammate's
    private static bool OnDutyInSquad(int tier, out int look, out string whose, out int district)
    {
        look = PoliceBots.LookOf(tier);
        whose = "";
        district = PoliceBots.DistrictOf(tier);
        if (PoliceBots.OnDuty(tier))
            return true;
        if (!MultiplayerSession.IsOnline)
            return false;
        foreach (NetworkPlayer np in NetworkPlayer.All)
        {
            if (np == null || !np.IsSpawned || np.IsOwner || !np.OfficerOnDuty(tier))
                continue;
            look = np.OfficerLookOf(tier);
            whose = PoliceBots.PlayerName(np);
            district = np.OfficerDistrict(tier);
            return true;
        }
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

    public static Vector3 StationPosition()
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
    private void OnDestroy()
    {
        all.Remove(this);
        if (officer != null)
            Destroy(officer);
        NetworkPlayer me = NetworkPlayer.Local;
        if (MultiplayerSession.IsOnline && me != null && me.IsSpawned)
            me.OfficerCarStateRpc(Tier, 0, look, Vector3.zero, 0f);
    }

    /// <summary>Where your officer of this tier is while out on a call (for the map), if they are.</summary>
    public static bool TryFind(int tier, out Vector3 position, out bool onScene)
    {
        foreach (PoliceBotCar b in all)
            if (b != null && b.Tier == tier && b.whose.Length == 0 && b.gameObject.activeInHierarchy)
            {
                position = b.officer != null ? b.officer.transform.position : b.transform.position;
                onScene = b.working;
                return true;
            }
        position = Vector3.zero;
        onScene = false;
        return false;
    }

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

    private int look;
    private string whose = ""; // a teammate's name, or empty for yours
    private GameObject officer;

    public static PoliceBotCar Dispatch(Vector3 from, GameObject crime, int tier, float speed, float workSeconds, int look, string whose)
    {
        WaypointNode start = Nearest(from), goal = Nearest(crime.transform.position);
        List<Vector3> route = start != null && goal != null ? Route(start, goal) : null;

        GameObject car = Rig(BuildCar(), out float groundOffset);
        PoliceBotCar bot = car.AddComponent<PoliceBotCar>();
        bot.groundOffset = groundOffset;
        bot.Crime = crime;
        bot.Tier = tier;
        bot.look = look;
        bot.whose = whose ?? "";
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
            // (It used to be switched off, so it never ticked and the officer never showed up)
            bot.SitOnRoad(true);
            bot.SetVisible(false);
            bot.workTimer = -Vector3.Distance(from, crime.transform.position) / speed;
            bot.working = true;
        }
        return bot;
    }

    private readonly List<Behaviour> hiddenParts = new List<Behaviour>();
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();

    // Hidden while it's "on the way" with no road to drive (only what was showing is switched back on)
    private void SetVisible(bool on)
    {
        if (!on)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
            foreach (Behaviour b in GetComponentsInChildren<Light>())
                if (b.enabled) { b.enabled = false; hiddenParts.Add(b); }
            foreach (Behaviour b in GetComponentsInChildren<AudioSource>())
                if (b.enabled) { b.enabled = false; hiddenParts.Add(b); }
            return;
        }
        foreach (Renderer r in hiddenRenderers) if (r != null) r.enabled = true;
        foreach (Behaviour b in hiddenParts) if (b != null) b.enabled = true;
        hiddenRenderers.Clear();
        hiddenParts.Clear();
        foreach (AudioSource a in GetComponentsInChildren<AudioSource>())
            if (a.clip != null && a.loop && !a.isPlaying) a.Play();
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
            // Only real meshes: skid trails, particles and map sprites reach below the tyres and lifted the car
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            float y = r.bounds.min.y - rig.transform.position.y;
            if (!any || y < bottom) { bottom = y; any = true; }
        }
        model.transform.localPosition = new Vector3(0f, any ? -bottom : 0f, 0f);
        groundOffset = 0f;
        return rig;
    }

    private Vector3 roadNormal = Vector3.up;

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
            // Only the ground: anything with a body (traffic, parked cars, the player, crates) is
            // skipped. Traffic cars are kinematic, so the car used to land on their roofs and float.
            if (h.rigidbody != null || h.collider.GetComponentInParent<NPCCarRoute>() != null)
                continue;
            if (h.transform.IsChildOf(transform))
                continue;
            // Not overhead things (sign gantries, lamp arms, the underside of a bridge) or walls:
            // the highest flat surface no more than a kerb above the wheels
            if (h.point.y > p.y - groundOffset + 1.2f || Vector3.Angle(h.normal, Vector3.up) > 40f)
                continue;
            if (h.distance < best)
            {
                best = h.distance;
                p.y = h.point.y + groundOffset;
                roadNormal = Vector3.Angle(h.normal, Vector3.up) <= 35f ? h.normal : Vector3.up;
            }
        }
        if (best < float.MaxValue)
            transform.position = p;
    }

    // The officers' cars are solid (they used to be ghosts you walked and drove through): driven along
    // the road by script, so kinematic, with its body colliders on and no wheel physics
    private static void Solid(GameObject car)
    {
        foreach (Rigidbody rb in car.GetComponentsInChildren<Rigidbody>(true))
        {
            rb.isKinematic = true;
        }
        foreach (Collider c in car.GetComponentsInChildren<Collider>(true))
            c.enabled = !(c is WheelCollider);
        if (car.GetComponentInChildren<Rigidbody>(true) == null)
        {
            Rigidbody body = car.AddComponent<Rigidbody>();
            body.isKinematic = true;
        }
        if (car.GetComponentInChildren<Collider>() == null)
        {
            // no collider of its own: a box around the body
            Bounds b = new Bounds(car.transform.position, Vector3.zero);
            bool any = false;
            foreach (MeshRenderer r in car.GetComponentsInChildren<MeshRenderer>())
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (any)
            {
                BoxCollider box = car.AddComponent<BoxCollider>();
                box.center = car.transform.InverseTransformPoint(b.center);
                box.size = b.size;
            }
        }
    }

    private static GameObject BuildCar()
    {
        // Your own cop car (standard paint), light bar on and siren going
        RemoteCar copCar = RemoteCar.CreateUnowned("PoliceOfficerCar");
        if (copCar != null)
        {
            GameObject cop = copCar.gameObject;
            Solid(cop); // you can't walk or drive through it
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
                a.minDistance = 6f;
                a.maxDistance = 70f;
                a.volume = EnterCarScript.SirenVolume * 1.5f; // a touch louder than your own, since it fades with distance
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
        Solid(car);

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

    private void FlashLights() => Flash(transform, ref red, ref blue);

    private void Update()
    {
        FlashLights();
        Broadcast(false);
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
            bool wasAway = workTimer < 0f;
            workTimer += Time.deltaTime;
            if (wasAway && workTimer >= 0f)
            {
                SetVisible(true); // arrived
                StepOut();
            }
            if (workTimer >= workSeconds)
                Resolve();
            return;
        }

        if (index >= path.Count)
        {
            if (leaving)
                Destroy(gameObject);
            else
            {
                if (Chase())
                    return;
                working = true;
                StepOut();
            }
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
        // Tilt with the road on hills/ramps (flat roads: same as before)
        Vector3 heading = Vector3.ProjectOnPlane(flat.normalized, roadNormal);
        Quaternion look = heading.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(heading.normalized, roadNormal)
            : Quaternion.LookRotation(flat.normalized);
        float angle = Quaternion.Angle(transform.rotation, look);
        float s = speed * (angle > 60f ? 0.4f : angle > 25f ? 0.7f : 1f) * TrafficAhead();
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 200f * Time.deltaTime);
        transform.position = Vector3.MoveTowards(transform.position, target, s * Time.deltaTime);
        SitOnRoad();
    }

    private float trafficTimer, trafficFactor = 1f, stuckFor, passingFor;
    private static readonly Collider[] nearby = new Collider[32];

    // Slows down and waits behind a car in its lane instead of driving through it (it used to go
    // straight through traffic). Something that never moves (a car parked across the road) is
    // passed after a few seconds, so the officer still gets there.
    private float TrafficAhead()
    {
        if (passingFor > 0f)
        {
            passingFor -= Time.deltaTime;
            return 1f;
        }
        if ((trafficTimer -= Time.deltaTime) <= 0f)
        {
            trafficTimer = 0.15f;
            trafficFactor = 1f;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.0001f)
            {
                fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                Vector3 me = transform.position;
                int n = Physics.OverlapSphereNonAlloc(me + fwd * 7f + Vector3.up, 7f, nearby, ~0, QueryTriggerInteraction.Ignore);
                float gap = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    Collider c = nearby[i];
                    Rigidbody rb = c.attachedRigidbody;
                    if (rb == null || c.transform.IsChildOf(transform))
                        continue;
                    if (rb.GetComponentInParent<NPCCarRoute>() == null && rb.GetComponentInParent<CarController>() == null)
                        continue; // only cars (traffic, the player's car)
                    Vector3 d = rb.worldCenterOfMass - me;
                    d.y = 0f;
                    float ahead = Vector3.Dot(d, fwd);
                    if (ahead < 1f || Mathf.Abs(Vector3.Dot(d, right)) > 2.2f)
                        continue; // beside or behind: another lane
                    gap = Mathf.Min(gap, ahead - 4.6f); // nose to tail
                }
                if (gap < float.MaxValue)
                    trafficFactor = Mathf.Clamp01((gap - 1f) / 6f);
            }
        }
        if (trafficFactor < 0.05f)
        {
            stuckFor += Time.deltaTime;
            if (stuckFor > 6f)
            {
                stuckFor = 0f;
                passingFor = 2.5f;
            }
        }
        else
            stuckFor = 0f;
        return trafficFactor;
    }

    // The officer gets out and stands by the car, facing the crime
    private void StepOut()
    {
        if (officer != null || Crime == null)
            return;
        Vector3 spot = transform.position + transform.right * 2.4f;
        Vector3 face = Crime.transform.position - spot;
        face.y = 0f;
        float yaw = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face).eulerAngles.y : transform.eulerAngles.y;
        officer = SpawnOfficer(spot, yaw, look, Tier);
        officerAt = officer != null ? officer.transform.position : spot;
        officerYaw = yaw;
        Broadcast(true);
    }

    /// <summary>A hired officer standing on the ground at <paramref name="spot"/> (also used for teammates' copies).</summary>
    public static GameObject SpawnOfficer(Vector3 spot, float yaw, int look, int tier)
    {
        var officer = new GameObject("Officer " + PoliceBots.SquadNameOf(tier));
        if (OfficerPreview.BuildBody(officer.transform, 0) == null)
        {
            Destroy(officer);
            return null;
        }
        officer.AddComponent<OfficerLookApplier>().Apply(look);

        RaycastHit[] hits = Physics.RaycastAll(spot + Vector3.up * 3f, Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            if (h.collider.GetComponentInParent<PoliceBotCar>() != null) continue; // not on its own car's roof
            if (h.distance < best) { best = h.distance; spot.y = h.point.y; }
        }
        officer.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, yaw, 0f));
        return officer;
    }

    // ---------------------------------------------------------------- Online: teammates see it too

    private Vector3 officerAt;
    private float officerYaw, moveTimer, stateTimer;

    private int NetState => !gameObject.activeSelf ? 0 : officer != null ? 2 : 1;

    private void Broadcast(bool stateNow)
    {
        NetworkPlayer me = NetworkPlayer.Local;
        if (!MultiplayerSession.IsOnline || me == null || !me.IsSpawned)
            return;
        // State now and then (so late joiners catch up), movement ten times a second
        if (stateNow || (stateTimer -= Time.deltaTime) <= 0f)
        {
            stateTimer = 2f;
            me.OfficerCarStateRpc(Tier, NetState, look, officerAt, officerYaw);
        }
        if (NetState != 0 && (moveTimer -= Time.deltaTime) <= 0f)
        {
            moveTimer = 0.1f;
            me.OfficerCarMoveRpc(Tier, transform.position, transform.eulerAngles.y);
        }
    }

    /// <summary>The squad car with no driving: for teammates' copies.</summary>
    public static GameObject BuildVisual(out float groundOffset) => Rig(BuildCar(), out groundOffset);

    /// <summary>Red and blue flashing on a car's light bar.</summary>
    public static void Flash(Transform car, ref Light[] red, ref Light[] blue)
    {
        if (red == null)
        {
            var r = new List<Light>();
            var b = new List<Light>();
            foreach (Light l in car.GetComponentsInChildren<Light>(true))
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

    // A reckless driver doesn't wait: at the end of the route, if it's close it's caught (straight
    // away, no standing around), otherwise drive on to where it is now. Returns true while chasing.
    private bool Chase()
    {
        if (Crime == null || !Crime.TryGetComponent(out PursuitCrime pursuit))
            return false;
        if ((Crime.transform.position - transform.position).sqrMagnitude < 30f * 30f)
        {
            Resolve();
            return true;
        }
        WaypointNode start = Nearest(transform.position), goal = Nearest(Crime.transform.position);
        List<Vector3> route = start != null && goal != null ? Route(start, goal) : null;
        if (route == null || route.Count == 0)
        {
            Resolve(); // no road there: call it caught rather than circling
            return true;
        }
        path.Clear();
        path.AddRange(route);
        index = 0;
        return true;
    }

    private void Leave()
    {
        if (officer != null)
        {
            Destroy(officer);
            officer = null;
            Broadcast(true);
        }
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
            PursuitCrime pursuit = crime.GetComponent<PursuitCrime>();
            string what = pursuit != null ? "Reckless Driving" : CrimesHud.NameForTag(crime.tag);
            string crimeTag = crime.tag;
            if (pursuit != null) pursuit.OfficerCaught(); // pulled over and wrecked, like when you catch it
            else RemoveCrime(crime);

            CrimeCompletion completion = FindFirstObjectByType<CrimeCompletion>();
            if (completion != null)
            {
                // The officer's pay (half the crime's), split evenly between everyone in the squad
                // Paid by the crime's tier (a Tier III officer on a parking ticket earns parking-ticket money)
                int crimeTier = pursuit != null ? 2 : PoliceBots.TierOfTag(crimeTag, Tier);
                int fullXP = crimeTier == 3 ? completion.tierThreeXP : crimeTier == 2 ? completion.tierTwoXP : completion.tierOneXP;
                int fullCredits = crimeTier == 3 ? completion.tierThreeCredits : crimeTier == 2 ? completion.tierTwoCredits : completion.tierOneCredits;
                int split = PoliceBots.SquadSize;
                int xp = Mathf.RoundToInt(fullXP * PoliceBots.PayShare / split);
                int credits = Mathf.RoundToInt(fullCredits * PoliceBots.PayShare / split);
                string owner = whose.Length > 0 ? whose + "'s" : "Your";
                PoliceBots.ReceivePay(Tier, credits, xp, split, what, owner);
                string article = what.Length > 0 && "AEIOUaeiou".IndexOf(what[0]) >= 0 ? "an " : "a ";
                ChatBox.AnnounceToAll("Officer " + PoliceBots.SquadNameOf(Tier) + " cleared " + article + what
                    + "  +$" + credits + (split > 1 ? " each" : ""));
                if (split > 1 && NetworkPlayer.Local != null && NetworkPlayer.Local.IsSpawned)
                {
                    string host = PoliceBots.PlayerName(NetworkPlayer.Local);
                    NetworkPlayer.Local.OfficerPaidRpc(Tier, credits, xp, split, what, whose.Length > 0 ? whose : host);
                }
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
            if (f != null && f.FieldType == typeof(GameObject) && f.GetValue(script) is GameObject marker && marker != null && marker.scene.IsValid()) // not a prefab asset some crimes keep there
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
/// Online, on teammates' screens: a copy of the host's squad car for one officer tier, following
/// where the host says it is, and the officer standing by it while they work.
/// </summary>
public class PoliceBotGhost : MonoBehaviour
{
    private static readonly PoliceBotGhost[] ghosts = new PoliceBotGhost[PoliceBots.Tiers + 1];

    private Vector3 target;
    private float targetYaw;
    private GameObject officer;
    private Vector3 officerAt;
    private Light[] red, blue;

    public static void Move(int tier, Vector3 position, float yaw)
    {
        PoliceBotGhost g = Get(tier, position, yaw);
        if (g == null)
            return;
        g.target = position;
        g.targetYaw = yaw;
    }

    public static void State(int tier, int state, int look, Vector3 officerAt, float officerYaw)
    {
        if (tier < 1 || tier > PoliceBots.Tiers)
            return;
        if (state == 0)
        {
            if (ghosts[tier] != null)
                Destroy(ghosts[tier].gameObject);
            ghosts[tier] = null;
            return;
        }
        PoliceBotGhost g = ghosts[tier];
        if (g == null)
            return; // made by the first movement message, which says where it is
        if (state == 2 && (g.officer == null || (g.officerAt - officerAt).sqrMagnitude > 1f))
        {
            if (g.officer != null) Destroy(g.officer);
            g.officer = PoliceBotCar.SpawnOfficer(officerAt, officerYaw, look, tier);
            g.officerAt = officerAt;
        }
        else if (state == 1 && g.officer != null)
        {
            Destroy(g.officer);
            g.officer = null;
        }
    }

    private static PoliceBotGhost Get(int tier, Vector3 position, float yaw)
    {
        if (tier < 1 || tier > PoliceBots.Tiers)
            return null;
        if (ghosts[tier] != null)
            return ghosts[tier];
        GameObject car = PoliceBotCar.BuildVisual(out _);
        car.name = "PoliceOfficerCar (squad)";
        car.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        PoliceBotGhost g = car.AddComponent<PoliceBotGhost>();
        g.target = position;
        g.targetYaw = yaw;
        ghosts[tier] = g;
        return g;
    }

    private void Update()
    {
        PoliceBotCar.Flash(transform, ref red, ref blue);
        float k = 1f - Mathf.Exp(-10f * Time.deltaTime);
        // Far off (a missed message or a teleport): jump there
        if ((transform.position - target).sqrMagnitude > 400f)
            transform.position = target;
        transform.position = Vector3.Lerp(transform.position, target, k);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, targetYaw, 0f), k);

        // Left online play
        if (!MultiplayerSession.IsOnline)
            Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (officer != null)
            Destroy(officer);
    }
}
