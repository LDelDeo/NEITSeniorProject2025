using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pursuit (tier 2, level 4): a getaway car waits somewhere in the city. Get close and it takes off
/// through the streets, away from the police, while roadblocks go up ahead of it. Stay on its tail
/// in your car with the sirens on (or ram it) to fill the BUSTED meter. Lose it for too long and it
/// gets away.
///
/// There's no prefab: the car is a copy of the first NPC traffic car. Online the host drives it and
/// sends its position; everyone who took part in the chase (got close in their car) gets paid.
/// </summary>
public class PursuitCrime : MonoBehaviour
{
    public const string Key = "Pursuit";
    public const int RequiredLevel = 4;

    private const float WakeDistance = 45f;      // gets this close and it takes off
    private const float TailDistance = 14f;      // close enough to count as on its tail
    private const float TailSecondsToBust = 6f;
    private const float RamPressure = 0.2f;
    private const float EscapeDistance = 250f;
    private const float EscapeSeconds = 15f;
    private const float MaxChaseSeconds = 240f;
    private const float FleeSpeed = 15f;          // your car tops out at 18
    private const float HelpDistance = 45f;
    private const float RewardMultiplier = 1.5f;  // harder than a normal tier 2

    public enum State { Parked, Fleeing, Busted, Escaped }

    private static readonly List<PursuitCrime> active = new List<PursuitCrime>();
    public static bool AnyActive => active.Count > 0;
    public static IReadOnlyList<PursuitCrime> Active => active;

    public State Current { get; private set; }
    public float Pressure { get; private set; }

    private bool puppet;         // online client: the host drives it
    private bool helped;
    private bool finished;
    private Rigidbody rb;
    private WaypointNode current, previous;
    private float farTimer, chaseTime, sendTimer;
    private readonly HashSet<WaypointNode> blocked = new HashSet<WaypointNode>();
    private readonly List<GameObject> roadblocks = new List<GameObject>();
    private Vector3 netPos;
    private Quaternion netRot;
    private float lastRamTime = -10f;

    private int Id => TryGetComponent(out CrimeInstance ci) ? ci.Id : -1;

    // ---------------------------------------------------------------- Spawning

    private static WaypointNode[] nodes;

    /// <summary>All road nodes in the same order on every machine (the spawn spot is sent as an index).</summary>
    private static WaypointNode[] Nodes()
    {
        if (nodes == null || nodes.Length == 0 || nodes[0] == null)
        {
            nodes = FindObjectsByType<WaypointNode>(FindObjectsSortMode.None);
            System.Array.Sort(nodes, (a, b) =>
            {
                Vector3 p = a.transform.position, q = b.transform.position;
                int c = p.x.CompareTo(q.x);
                return c != 0 ? c : p.z.CompareTo(q.z);
            });
        }
        return nodes;
    }

    private static GameObject CarPrefab()
    {
        NPCCarSpawner spawner = FindFirstObjectByType<NPCCarSpawner>();
        if (spawner == null || spawner.carPrefabs == null)
            return null;
        foreach (GameObject p in spawner.carPrefabs)
            if (p != null)
                return p;
        return null;
    }

    /// <summary>Host/offline: a spot for a new getaway car (away from everyone, out of sight), or -1.</summary>
    public static int PickLocation()
    {
        if (CarPrefab() == null)
            return -1;
        WaypointNode[] all = Nodes();
        List<int> options = new List<int>();
        for (int i = 0; i < all.Length; i++)
        {
            WaypointNode n = all[i];
            if (n == null || n.neighbors == null || n.neighbors.Length == 0)
                continue;
            if (NearestPlayerDistance(n.transform.position) < 120f || CarNear(n.transform.position)
                || !SpawnVisibility.IsHidden(n.transform.position, 2f, 5f))
                continue;
            options.Add(i);
        }
        return options.Count == 0 ? -1 : options[Random.Range(0, options.Count)];
    }

    private static readonly Collider[] overlap = new Collider[32];

    private static bool CarNear(Vector3 at)
    {
        int count = Physics.OverlapSphereNonAlloc(at, 7f, overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (overlap[i].attachedRigidbody is Rigidbody r && (r.GetComponent<NPCCarRoute>() != null || r.GetComponent<CarController>() != null || r.GetComponent<PursuitCrime>() != null))
                return true;
        return false;
    }

    /// <summary>Builds the getaway car at a road node (puppet: online client, the host drives it).</summary>
    public static GameObject Build(int location, CrimeSpawner spawner)
    {
        WaypointNode[] all = Nodes();
        GameObject prefab = CarPrefab();
        if (prefab == null || location < 0 || location >= all.Length || all[location] == null)
            return null;

        // Build it switched off, so the traffic script never wakes up and drives it around
        GameObject holder = new GameObject("PursuitHolder");
        holder.SetActive(false);
        GameObject car = Instantiate(prefab, holder.transform);
        foreach (NPCCarRoute route in car.GetComponentsInChildren<NPCCarRoute>(true))
            DestroyImmediate(route);
        car.transform.SetParent(null, false);
        Destroy(holder);

        car.name = "GetawayCar";
        WaypointNode start = all[location];
        car.transform.position = start.transform.position;
        if (start.neighbors != null && start.neighbors.Length > 0 && start.neighbors[0] != null)
        {
            Vector3 d = start.neighbors[0].transform.position - start.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f)
                car.transform.rotation = Quaternion.LookRotation(d);
        }

        PursuitCrime p = car.AddComponent<PursuitCrime>();
        p.puppet = CrimeNet.IsClient;
        p.current = start;
        p.netPos = car.transform.position;
        p.netRot = car.transform.rotation;
        p.AddMapMarker(spawner);
        car.SetActive(true);
        return car;
    }

    // A flashing "PURSUIT" label on the map riding on the car (text until it gets its own icon)
    private void AddMapMarker(CrimeSpawner spawner)
    {
        GameObject source = spawner != null ? spawner.vandalismPrefab : null;
        ColorLoop loop = source != null ? source.GetComponentInChildren<ColorLoop>(true) : null;
        MapLabel.Create(transform, "PURSUIT", loop);

        BuildArrow();
    }

    // ---------------------------------------------------------------- Arrow

    // A big red/blue arrow bobbing over the getaway car, so you can pick it out of traffic
    private Transform arrow;
    private Renderer[] arrowParts;
    private static Material arrowRed, arrowBlue;

    private void BuildArrow()
    {
        arrow = new GameObject("PursuitArrow").transform;
        arrow.SetParent(null, false);
        // Shaft and a downward point (two slanted bars)
        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shaft.transform.SetParent(arrow, false);
        shaft.transform.localPosition = new Vector3(0f, 2.4f, 0f);
        shaft.transform.localScale = new Vector3(0.8f, 3f, 0.8f);
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.transform.SetParent(arrow, false);
            head.transform.localPosition = new Vector3(side * 0.7f, 0.75f, 0f);
            head.transform.localRotation = Quaternion.Euler(0f, 0f, side * 45f);
            head.transform.localScale = new Vector3(0.8f, 2.4f, 0.8f);
        }
        arrowParts = arrow.GetComponentsInChildren<Renderer>();
        if (arrowRed == null)
        {
            // Unlit so it glows the same day or night; if that shader isn't in the build, the
            // cube's own material tinted
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");
            Material basis = unlit != null ? new Material(unlit) : new Material(arrowParts[0].sharedMaterial);
            arrowRed = new Material(basis);
            arrowBlue = new Material(basis);
            Tint(arrowRed, new Color(1f, 0.15f, 0.1f));
            Tint(arrowBlue, new Color(0.15f, 0.4f, 1f));
        }
        foreach (Renderer r in arrowParts)
        {
            Destroy(r.GetComponent<Collider>());
            r.sharedMaterial = arrowRed;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.gameObject.layer = gameObject.layer;
        }
    }

    private static void Tint(Material m, Color c)
    {
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * 1.5f);
        }
    }

    private void UpdateArrow()
    {
        if (arrow == null)
            return;
        bool show = !finished;
        if (arrow.gameObject.activeSelf != show)
            arrow.gameObject.SetActive(show);
        float bob = Mathf.Sin(Time.time * 3f) * 0.35f;
        arrow.position = transform.position + Vector3.up * (4.5f + bob);
        arrow.rotation = Quaternion.Euler(0f, Time.time * 120f, 0f);
        // Bigger the further away you are, so it still reads at a distance
        Transform me = LocalPlayer.IsInCar && LocalPlayer.Car.car != null ? LocalPlayer.Car.car.transform : LocalPlayer.Transform;
        float d = me != null ? Vector3.Distance(me.position, transform.position) : 50f;
        arrow.localScale = Vector3.one * Mathf.Clamp(d / 35f, 1f, 5f);
        Material m = Mathf.Repeat(Time.time * 2.5f, 1f) < 0.5f ? arrowRed : arrowBlue;
        foreach (Renderer r in arrowParts)
            if (r != null && r.sharedMaterial != m)
                r.sharedMaterial = m;
    }

    // ---------------------------------------------------------------- Lifetime

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        active.Add(this);
    }

    private void Start()
    {
        if (rb != null)
        {
            // Always kinematic and held on the road by SnapToRoad: left to gravity while parked it
            // could drop through the road, leaving only its marker and arrow on the street
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        // How far the car's origin sits above its tyres
        float bottom = float.MaxValue;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
            if (!(r is ParticleSystemRenderer) && r.enabled && (arrow == null || !r.transform.IsChildOf(arrow)) && r.GetComponent<MapLabel>() == null
                && r.GetComponentInParent<MapLabel>() == null)
                bottom = Mathf.Min(bottom, r.bounds.min.y);
        groundOffset = bottom < float.MaxValue ? Mathf.Clamp(transform.position.y - bottom, 0f, 3f) : 0.5f;
        if (!puppet)
        {
            Vector3 p = transform.position;
            if (RoadHeight(p, out float y))
            {
                p.y = y + groundOffset;
                transform.position = p;
                if (rb != null) rb.position = p;
            }
        }
    }

    private float groundOffset;

    // The road surface under a point (ignoring this car, other moving cars and the player)
    private bool RoadHeight(Vector3 at, out float y)
    {
        y = 0f;
        RaycastHit[] hits = Physics.RaycastAll(at + Vector3.up * 6f, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            if (h.transform.IsChildOf(transform) || (h.rigidbody != null && h.rigidbody != rb && !h.rigidbody.isKinematic))
                continue;
            if (h.rigidbody == rb)
                continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return best < float.MaxValue;
    }

    private void OnDestroy()
    {
        if (arrow != null)
            Destroy(arrow.gameObject);
        active.Remove(this);
        ClearRoadblocks();
    }

    private void Update()
    {
        if (finished)
            return;

        // Anyone who chased it in their car gets paid
        if (Current == State.Fleeing && LocalPlayer.IsInCar && LocalPlayer.Car.car != null
            && (LocalPlayer.Car.car.transform.position - transform.position).sqrMagnitude < HelpDistance * HelpDistance)
        {
            helped = true;
            if (TryGetComponent(out CrimeInstance ci))
                ci.LocalHelped = true;
        }

        if (puppet)
            return;

        switch (Current)
        {
            case State.Parked:
                if (NearestPlayerDistance(transform.position) < WakeDistance)
                    StartFleeing();
                break;

            case State.Fleeing:
                chaseTime += Time.deltaTime;
                // On its tail: full speed with the sirens on, half without
                float tail = TailRate();
                Pressure = Mathf.Clamp01(Pressure + (tail > 0f ? tail * Time.deltaTime / TailSecondsToBust : -Time.deltaTime / 30f));

                farTimer = NearestPlayerDistance(transform.position) > EscapeDistance ? farTimer + Time.deltaTime : 0f;
                if (Pressure >= 1f)
                    End(State.Busted);
                else if (farTimer > EscapeSeconds || chaseTime > MaxChaseSeconds)
                    End(State.Escaped);
                else if (MultiplayerSession.IsHost && (sendTimer -= Time.deltaTime) <= 0f && NetworkPlayer.Local != null)
                {
                    sendTimer = 0.1f;
                    NetworkPlayer.Local.PursuitMoveRpc(Id, transform.position, transform.eulerAngles.y, Pressure);
                }
                break;
        }
    }

    private void LateUpdate()
    {
        UpdateArrow();
        if (!puppet || finished)
            return;
        float k = 1f - Mathf.Exp(-10f * Time.deltaTime);
        Vector3 pos = Vector3.Lerp(transform.position, netPos, k);
        Quaternion rot = Quaternion.Slerp(transform.rotation, netRot, k);
        if (rb != null)
        {
            rb.MovePosition(pos);
            rb.MoveRotation(rot);
        }
        else
            transform.SetPositionAndRotation(pos, rot);
    }

    // ---------------------------------------------------------------- Driving (host/offline)

    private void FixedUpdate()
    {
        if (puppet || finished || Current != State.Fleeing || current == null || rb == null)
            return;

        Vector3 target = current.transform.position;
        target.y = rb.position.y;
        Vector3 to = target - rb.position;
        Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : transform.forward;
        float angle = Vector3.Angle(transform.forward, dir);
        float speed = FleeSpeed * (angle > 70f ? 0.35f : angle > 30f ? 0.6f : 1f);

        Vector3 next = rb.position + transform.forward * speed * Time.fixedDeltaTime;
        if (RoadHeight(next, out float roadY))
            next.y = Mathf.Lerp(next.y, roadY + groundOffset, 0.5f);
        rb.MovePosition(next);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(dir), 240f * Time.fixedDeltaTime));

        to.y = 0f;
        if (to.magnitude < 2f)
            PickNext();
    }

    // Away from the police where it can, never back the way it came, never through a roadblock
    private void PickNext()
    {
        WaypointNode[] options = current.neighbors;
        if (options == null || options.Length == 0)
            return;

        Vector3 threat = NearestPlayerPosition(transform.position);
        WaypointNode best = null;
        float bestScore = float.MinValue;
        foreach (WaypointNode n in options)
        {
            if (n == null)
                continue;
            float score = Random.Range(0f, 0.6f);
            if (n == previous) score -= 5f;
            if (blocked.Contains(n)) score -= 10f;
            Vector3 away = transform.position - threat; away.y = 0f;
            Vector3 go = n.transform.position - current.transform.position; go.y = 0f;
            if (away.sqrMagnitude > 0.01f && go.sqrMagnitude > 0.01f)
                score += Vector3.Dot(away.normalized, go.normalized);
            if (score > bestScore)
            {
                bestScore = score;
                best = n;
            }
        }
        if (best == null)
            return;
        previous = current;
        current = best;
    }

    private void StartFleeing()
    {
        Current = State.Fleeing;
        PursuitMeter.Ensure();
        PickNext();
        PlaceRoadblocks();
        Announce(State.Fleeing);
        if (MultiplayerSession.IsHost && NetworkPlayer.Local != null)
            NetworkPlayer.Local.PursuitStateRpc(Id, (int)State.Fleeing);
    }

    // ---------------------------------------------------------------- Roadblocks

    // Two roadblocks a few streets ahead, on roads it might take: it has to turn away from them
    private void PlaceRoadblocks()
    {
        List<WaypointNode> ahead = new List<WaypointNode>();
        WaypointNode a = current, b = previous;
        for (int step = 0; step < 6 && a != null && a.neighbors != null && a.neighbors.Length > 0; step++)
        {
            WaypointNode next = null;
            foreach (WaypointNode n in a.neighbors)
                if (n != null && n != b) { next = n; if (Random.value < 0.5f) break; }
            if (next == null)
                break;
            b = a;
            a = next;
            if (step >= 2)
                ahead.Add(a);
        }
        for (int i = 0; i < ahead.Count && roadblocks.Count < 2; i += 2)
        {
            WaypointNode n = ahead[i];
            Vector3 along = n.transform.position - (i > 0 ? ahead[i - 1].transform.position : current.transform.position);
            along.y = 0f;
            roadblocks.Add(BuildRoadblock(n.transform.position, along.sqrMagnitude > 0.01f ? Quaternion.LookRotation(along) : Quaternion.identity));
            blocked.Add(n);
        }
    }

    private static Material stripeA, stripeB;

    private static GameObject BuildRoadblock(Vector3 at, Quaternion facing)
    {
        if (stripeA == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");
            stripeA = new Material(lit) { color = new Color(1f, 0.45f, 0.05f) };
            stripeB = new Material(lit) { color = Color.white };
        }
        GameObject root = new GameObject("Roadblock");
        root.transform.SetPositionAndRotation(at, facing);
        for (int i = -2; i <= 2; i++)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = "Barrier";
            bar.transform.SetParent(root.transform, false);
            bar.transform.localPosition = new Vector3(i * 1.6f, 0.55f, 0f);
            bar.transform.localScale = new Vector3(1.4f, 0.35f, 0.25f);
            bar.GetComponent<Renderer>().sharedMaterial = (i & 1) == 0 ? stripeA : stripeB;
            for (int leg = -1; leg <= 1; leg += 2)
            {
                GameObject l = GameObject.CreatePrimitive(PrimitiveType.Cube);
                l.transform.SetParent(bar.transform, false);
                l.transform.localPosition = new Vector3(leg * 0.4f, -0.9f, 0f);
                l.transform.localScale = new Vector3(0.08f, 1.6f, 0.6f);
                l.GetComponent<Renderer>().sharedMaterial = stripeB;
                Destroy(l.GetComponent<Collider>());
            }
        }
        return root;
    }

    private void ClearRoadblocks()
    {
        foreach (GameObject r in roadblocks)
            if (r != null)
                Destroy(r);
        roadblocks.Clear();
        blocked.Clear();
    }

    // ---------------------------------------------------------------- Rams

    private bool IsMyCar(Collision collision)
    {
        EnterCarScript mine = LocalPlayer.Car;
        return mine != null && mine.isInCar && mine.car != null && collision.rigidbody != null
               && (collision.rigidbody.gameObject == mine.car || collision.transform.IsChildOf(mine.car.transform));
    }

    // Pinning it with your car (holding it against a wall or just pushing into it) keeps filling the
    // meter. The getaway car is kinematic, so a push is one long contact, not a string of rams.
    private const float PinSecondsToBust = 3f;
    private float pinSend;

    private void OnCollisionStay(Collision collision)
    {
        if (finished || Current != State.Fleeing || !IsMyCar(collision))
            return;
        if (puppet)
        {
            // Teammate: a small ram every half second while pinning
            if ((pinSend -= Time.fixedDeltaTime) <= 0f && NetworkPlayer.Local != null)
            {
                pinSend = 0.6f;
                NetworkPlayer.Local.PursuitRamRpc(Id);
            }
            return;
        }
        Pressure = Mathf.Clamp01(Pressure + Time.fixedDeltaTime / PinSecondsToBust);
        if (Pressure >= 1f)
            End(State.Busted);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (finished || Current != State.Fleeing || Time.time - lastRamTime < 0.75f)
            return;
        if (!IsMyCar(collision))
            return;
        if (collision.relativeVelocity.magnitude < 2.5f)
            return;
        lastRamTime = Time.time;
        if (puppet)
        {
            if (NetworkPlayer.Local != null)
                NetworkPlayer.Local.PursuitRamRpc(Id);
        }
        else
            Ram();
    }

    /// <summary>Host/offline: someone rammed the getaway car.</summary>
    public void Ram()
    {
        if (Current != State.Fleeing)
            return;
        Pressure = Mathf.Clamp01(Pressure + RamPressure);
        if (Pressure >= 1f)
            End(State.Busted);
    }

    // ---------------------------------------------------------------- Ending

    private void End(State how)
    {
        if (finished)
            return;
        if (MultiplayerSession.IsHost && NetworkPlayer.Local != null)
            NetworkPlayer.Local.PursuitStateRpc(Id, (int)how);
        Finish(how);
    }

    private void Finish(State how)
    {
        if (finished)
            return;
        finished = true;
        Current = how;
        ClearRoadblocks();

        bool online = MultiplayerSession.IsOnline;
        bool paid = how == State.Busted && (!online || helped);
        if (paid)
            SteamAchievementsManager.Unlock("pursuitBust");
        if (paid)
        {
            CrimeCompletion completion = FindFirstObjectByType<CrimeCompletion>();
            if (completion != null)
            {
                int xp = Mathf.RoundToInt(completion.tierTwoXP * RewardMultiplier);
                int credits = Mathf.RoundToInt(completion.tierTwoCredits * RewardMultiplier);
                GameObject self = gameObject;
                Vector3 scene = transform.position;
                OnlineOverlay.WhenClosed(() =>
                {
                    if (self == null)
                        CashBags.NextDropPoint = scene; // (if you were in a shop, your cut drops where it was caught)
                    completion.CrimeStopped(xp, credits, false, 2, self != null ? self : null);
                });
            }
        }
        else if (how == State.Busted)
            MultiplayerToast.Show("Your team busted the getaway driver!");
        else if (!online || helped)
            MultiplayerToast.Show("The getaway car escaped!");

        if (online && TryGetComponent(out CrimeInstance ci))
        {
            CrimeNet.Forget(ci.Id);
            // Leave it a moment so the payout can use its position for the cash drop
            Destroy(gameObject, 0.5f);
            ci.MarkQuiet();
        }
        else
            Destroy(gameObject, 0.5f);
    }

    private void Announce(State s)
    {
        if (s == State.Fleeing && NearestPlayerDistance(transform.position) < 400f)
            MultiplayerToast.Show("The getaway car is fleeing! Sirens on and stay on its tail, or ram it!");
    }

    // ---------------------------------------------------------------- Network (see NetworkPlayer.World)

    private static PursuitCrime Find(int id)
    {
        foreach (PursuitCrime p in active)
            if (p != null && p.Id == id)
                return p;
        return null;
    }

    public static void OnMove(int id, Vector3 pos, float yaw, float pressure)
    {
        PursuitCrime p = Find(id);
        if (p == null || !p.puppet)
            return;
        if (p.Current == State.Parked)
        {
            p.Current = State.Fleeing; // missed the start message
            PursuitMeter.Ensure();
        }
        p.netPos = pos;
        p.netRot = Quaternion.Euler(0f, yaw, 0f);
        p.Pressure = pressure;
    }

    public static void OnState(int id, int state)
    {
        PursuitCrime p = Find(id);
        State s = (State)state;
        if (p == null)
        {
            if (s == State.Busted || s == State.Escaped)
                CrimeNet.Forget(id); // never built here (e.g. in a shop): just drop it
            return;
        }
        if (s == State.Fleeing)
        {
            p.Current = State.Fleeing;
            PursuitMeter.Ensure();
            p.Announce(s);
        }
        else
            p.Finish(s);
    }

    public static void OnRam(int id)
    {
        PursuitCrime p = Find(id);
        if (p != null && !p.puppet)
            p.Ram();
    }

    // ---------------------------------------------------------------- Players

    private static float NearestPlayerDistance(Vector3 at) => Vector3.Distance(at, NearestPlayerPosition(at));

    private static Vector3 NearestPlayerPosition(Vector3 at)
    {
        Vector3 best = at + Vector3.one * 100000f;
        float bestSq = float.MaxValue;
        void Consider(Vector3 p)
        {
            float d = (p - at).sqrMagnitude;
            if (d < bestSq) { bestSq = d; best = p; }
        }
        if (LocalPlayer.IsInCar && LocalPlayer.Car.car != null)
            Consider(LocalPlayer.Car.car.transform.position);
        else if (LocalPlayer.Transform != null)
            Consider(LocalPlayer.Transform.position);
        if (MultiplayerSession.IsOnline)
            foreach (NetworkPlayer np in NetworkPlayer.All)
                if (np != null && np.IsSpawned && !np.IsOwner && np.InCity.Value)
                    Consider(np.InCar.Value ? np.CarPosition.Value : np.transform.position);
        return best;
    }

    // In a car, sirens on, close behind (or alongside)
    private float TailRate()
    {
        float sq = TailDistance * TailDistance;
        float rate = 0f;
        EnterCarScript mine = LocalPlayer.Car;
        if (mine != null && mine.isInCar && mine.car != null
            && (mine.car.transform.position - transform.position).sqrMagnitude < sq)
            rate = Mathf.Max(rate, mine.areLightsOn ? 1f : 0.5f);
        if (MultiplayerSession.IsOnline)
            foreach (NetworkPlayer np in NetworkPlayer.All)
                if (np != null && np.IsSpawned && !np.IsOwner && np.InCar.Value
                    && (np.CarPosition.Value - transform.position).sqrMagnitude < sq)
                    rate = Mathf.Max(rate, np.CarLightsOn.Value ? 1f : 0.5f);
        return rate;
    }
}

/// <summary>The BUSTED meter at the top of the screen while you're in a chase.</summary>
public class PursuitMeter : MonoBehaviour
{
    private static PursuitMeter instance;
    private Canvas canvas;
    private UnityEngine.UI.Image fill;
    private TMPro.TextMeshProUGUI label;
    private float shown;

    public static void Ensure()
    {
        if (instance != null)
            return;
        GameObject go = new GameObject("PursuitMeter");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<PursuitMeter>();
        instance.Build();
    }

    private void Build()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("PursuitMeterCanvas", 140);
        canvas.transform.SetParent(transform, false);
        UnityEngine.UI.Image bg = RuntimeUI.Panel("Meter", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -206f),
            new Vector2(460f, 64f), RuntimeUI.PanelColor);
        label = RuntimeUI.Text("Label", bg.transform, "BUSTED", 24, new Vector2(0.5f, 1f), new Vector2(0f, -16f), new Vector2(440f, 30f));
        UnityEngine.UI.Image track = RuntimeUI.Panel("Track", bg.transform, new Vector2(0.5f, 0f), new Vector2(0f, 16f),
            new Vector2(420f, 14f), new Color(1f, 1f, 1f, 0.12f));
        fill = RuntimeUI.Panel("Fill", track.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(420f, 14f), new Color(0.3f, 0.6f, 1f));
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
    }

    private void Update()
    {
        PursuitCrime chase = null;
        float best = 350f * 350f;
        Vector3 me = LocalPlayer.IsInCar && LocalPlayer.Car.car != null ? LocalPlayer.Car.car.transform.position
            : LocalPlayer.Transform != null ? LocalPlayer.Transform.position : Vector3.zero;
        foreach (PursuitCrime p in PursuitCrime.Active)
        {
            if (p == null || p.Current != PursuitCrime.State.Fleeing)
                continue;
            float d = (p.transform.position - me).sqrMagnitude;
            if (d < best) { best = d; chase = p; }
        }
        bool show = chase != null && !OnlineOverlay.IsOpen && !PauseMenu.IsPausedNow;
        if (canvas.gameObject.activeSelf != show)
            canvas.gameObject.SetActive(show);
        if (!show)
        {
            shown = 0f;
            return;
        }
        shown += Time.unscaledDeltaTime;
        fill.rectTransform.sizeDelta = new Vector2(420f * chase.Pressure, 14f);
        // Blue to red as it fills; flashes when nearly there
        Color c = Color.Lerp(new Color(0.3f, 0.6f, 1f), new Color(1f, 0.2f, 0.2f), chase.Pressure);
        if (chase.Pressure > 0.8f && Mathf.Repeat(Time.unscaledTime * 4f, 1f) < 0.5f)
            c = Color.white;
        fill.color = c;
        int metres = Mathf.RoundToInt(Mathf.Sqrt(best));
        label.text = "BUSTED  <size=70%>" + metres + " m</size>";
        canvas.transform.GetChild(0).localScale = Vector3.one * Mathf.Lerp(1.2f, 1f, Mathf.Clamp01(shown / 0.25f));
    }
}
