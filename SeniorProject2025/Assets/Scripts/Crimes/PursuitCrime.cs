using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reckless Driving (tier 2, level 4; "Pursuit" in the code and saves): a reckless driver waits
/// somewhere in the city, a random colour, with the crimes' "!" and an arrow over it. Get close and it takes off
/// through the streets, away from the police, while roadblocks go up ahead of it. Ram it or
/// pin it with your car to fill the BUSTED meter (it drains when you stop touching it). Lose it for too long and it
/// gets away. Busted, it smokes, blows up and the wreck goes when nobody's looking.
///
/// There's no prefab: the car is a copy of the first NPC traffic car. Online the host drives it and
/// sends its position; everyone who took part in the chase (got close in their car) gets paid.
/// </summary>
public class PursuitCrime : MonoBehaviour
{
    public const string Key = "Pursuit";
    public const int RequiredLevel = 4;

    private const float WakeDistance = 45f;      // gets this close and it takes off
    private const float RamPressure = 0.2f;
    private const float ContactGrace = 1.5f;      // seconds after a touch before the meter drains
    private const float DrainSeconds = 30f;       // a full meter drains in this long without contact
    private const float EscapeDistance = 250f;
    private const float EscapeSeconds = 15f;
    private const float MaxChaseSeconds = 240f;
    private const float FleeSpeed = 15f;          // your car tops out at 18
    [System.NonSerialized] public float SpeedMultiplier = 1f; // Getaway Pro twist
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
    private float lastContactTime = -10f;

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
    public static int PickLocation(bool onBeatOnly = true)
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
            if (onBeatOnly && Districts.SpawnWeight(Districts.Of(n.transform.position), 2) <= 0f)
                continue; // only in districts you patrol (one turned up in Morgatelis at station level 2)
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
        // Keep what the traffic script knew (paints, crash smoke and sound) before it goes
        NPCCarRoute traffic = car.GetComponentInChildren<NPCCarRoute>(true);
        List<Material> paints = traffic != null ? new List<Material>(traffic.possibleMaterials) : null;
        ParticleSystem smoke = traffic != null ? traffic.smoke : null;
        Transform smokeAt = traffic != null ? traffic.smokePosition : null;
        AudioSource crashSound = traffic != null ? traffic.crashSFX : null;
        foreach (NPCCarRoute route in car.GetComponentsInChildren<NPCCarRoute>(true))
            DestroyImmediate(route);
        Paint(car, paints, location);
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
        p.smoke = smoke;
        p.smokeAt = smokeAt;
        p.crashSound = crashSound;
        p.AddMapMarker(spawner);
        FindExplosionSound(spawner);
        car.SetActive(true);
        return car;
    }

    // A random paint from the traffic cars' paints, the same on every machine (picked from the
    // spawn spot, which teammates are sent)
    private static void Paint(GameObject car, List<Material> paints, int location)
    {
        if (paints == null)
            return;
        paints.RemoveAll(m => m == null);
        if (paints.Count == 0)
            return;
        Material m = paints[(int)((uint)(location * 2654435761u) % (uint)paints.Count)];
        foreach (MeshRenderer r in car.GetComponentsInChildren<MeshRenderer>(true))
            r.sharedMaterial = m;
    }

    // On the map, your own car's icon riding on the getaway car, flashing red/blue like the other
    // crimes' icons. Over the car in the world, the same "!" every other crime has, under a red/blue arrow
    private void AddMapMarker(CrimeSpawner spawner)
    {
        GameObject source = spawner != null ? spawner.vandalismPrefab : null;
        ColorLoop loop = source != null ? source.GetComponentInChildren<ColorLoop>(true) : null;
        mapMarker = MakeCarIcon(loop);
        if (mapMarker == null) // your car isn't loaded: fall back to the text label
            mapMarker = MapLabel.Create(transform, "RECKLESS DRIVING", loop).gameObject;

        BuildArrow();
        AddExclamation(spawner);
    }

    private GameObject mapMarker;

    // A copy of the car icon from your own car's map marker (same sprite, layer and size)
    private GameObject MakeCarIcon(ColorLoop crimeIcon)
    {
        EnterCarScript mine = LocalPlayer.Car;
        CarMapMarker marker = mine != null && mine.car != null ? mine.car.GetComponentInChildren<CarMapMarker>(true) : null;
        Transform icon = marker != null ? marker.markerTransform : null;
        SpriteRenderer sprite = icon != null ? icon.GetComponentInChildren<SpriteRenderer>(true) : null;
        if (sprite == null || sprite.sprite == null)
            return null;

        var go = new GameObject("PursuitMapIcon");
        go.layer = sprite.gameObject.layer;
        float height = sprite.transform.position.y - mine.car.transform.position.y;
        go.transform.position = transform.position + Vector3.up * Mathf.Max(height, 10f);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = sprite.transform.lossyScale;
        go.transform.SetParent(transform, true);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        // The car icon art is black, which no tint can turn red or blue: use the white copy
        Sprite white = Resources.Load<Sprite>("MapIcons/CarIconWhite");
        sr.sprite = white != null ? white : sprite.sprite;
        sr.sharedMaterial = sprite.sharedMaterial;
        sr.sortingLayerID = sprite.sortingLayerID;
        sr.sortingOrder = sprite.sortingOrder + 1; // over your own car's icon when they overlap
        sr.color = Color.red;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;

        ColorLoop flash = go.AddComponent<ColorLoop>(); // red/blue, and keeps it facing north
        if (crimeIcon != null)
            flash.colorChangeSpeed = crimeIcon.colorChangeSpeed;
        return go;
    }

    // The crimes' "!" (ExclamationPoint prefab), found on any crime prefab that has one
    private GameObject mark;

    private void AddExclamation(CrimeSpawner spawner)
    {
        if (spawner == null || arrow == null)
            return;
        GameObject source = null;
        foreach (GameObject crime in new[] { spawner.vandalismPrefab, spawner.drugDealPrefab, spawner.graffitiPrefab, spawner.armedRobberyPrefab })
        {
            if (crime == null || source != null)
                continue;
            foreach (MonoBehaviour b in crime.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (b == null) continue;
                System.Reflection.FieldInfo f = b.GetType().GetField("exclamationPoint");
                if (f != null && f.FieldType == typeof(GameObject) && f.GetValue(b) is GameObject g && g != null)
                {
                    source = g;
                    break;
                }
            }
        }
        if (source == null)
            return;
        mark = Instantiate(source);
        mark.name = "PursuitExclamation";
        Billboarding spin = mark.GetComponent<Billboarding>();
        if (spin != null) Destroy(spin); // turned here, after the arrow spins
        Vector3 scale = mark.transform.localScale;
        mark.transform.SetParent(arrow, false);
        mark.transform.localPosition = new Vector3(0f, -1.6f, 0f); // under the arrow's point
        mark.transform.localScale = scale * 1.5f;
        mark.SetActive(true);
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
        // Bigger the further away you are, so it still reads at a distance
        Transform me = LocalPlayer.IsInCar && LocalPlayer.Car.car != null ? LocalPlayer.Car.car.transform : LocalPlayer.Transform;
        float d = me != null ? Vector3.Distance(me.position, transform.position) : 50f;
        float scale = Mathf.Clamp(d / 35f, 1f, 5f);
        arrow.localScale = Vector3.one * scale;
        // The "!" hangs 1.6 (scaled) under the arrow: lift the arrow as it grows so the "!" stays over
        // the car instead of sinking into it (it used to vanish once you were far enough away)
        arrow.position = transform.position + Vector3.up * (4.5f + bob + 1.6f * (scale - 1f));
        arrow.rotation = Quaternion.Euler(0f, Time.time * 120f, 0f);
        if (mark != null)
        {
            // ...and faces whichever camera you are looking through (on foot or the car camera)
            Camera cam = Billboarding.ActiveCamera();
            if (cam != null)
            {
                Vector3 to = cam.transform.position - mark.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    mark.transform.rotation = Quaternion.LookRotation(to);
            }
        }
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
    private bool RoadHeight(Vector3 at, out float y) => RoadHeight(at, out y, out _);

    private bool RoadHeight(Vector3 at, out float y, out Vector3 normal)
    {
        y = 0f;
        normal = Vector3.up;
        RaycastHit[] hits = Physics.RaycastAll(at + Vector3.up * 6f, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            if (h.transform.IsChildOf(transform) || (h.rigidbody != null && h.rigidbody != rb && !h.rigidbody.isKinematic))
                continue;
            if (h.rigidbody == rb)
                continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; normal = h.normal; }
        }
        if (Vector3.Angle(normal, Vector3.up) > 35f)
            normal = Vector3.up; // a wall or kerb face, not a slope to drive on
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
                // Only contact fills the meter (rams and pinning, below); it drains slowly once you
                // stop touching it. Just following close behind used to fill it too.
                if (Time.time - lastContactTime > ContactGrace)
                    Pressure = Mathf.Clamp01(Pressure - Time.deltaTime / DrainSeconds);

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
        Vector3 flatForward = transform.forward; flatForward.y = 0f;
        float angle = Vector3.Angle(flatForward, dir);
        float speed = FleeSpeed * SpeedMultiplier * (angle > 70f ? 0.35f : angle > 30f ? 0.6f : 1f);

        Vector3 next = rb.position + flatForward.normalized * speed * Time.fixedDeltaTime;
        Vector3 roadUp = Vector3.up;
        if (RoadHeight(next, out float roadY, out roadUp))
            next.y = Mathf.Lerp(next.y, roadY + groundOffset, 0.5f);
        rb.MovePosition(next);
        // Tilt with the road on hills/ramps (flat roads: same as before)
        Vector3 heading = Vector3.ProjectOnPlane(dir, roadUp);
        Quaternion look = heading.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(heading.normalized, roadUp) : Quaternion.LookRotation(dir);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, look, 240f * Time.fixedDeltaTime));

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
            if (!Districts.IsUnlocked(Districts.Of(n.transform.position))) score -= 8f; // doesn't flee into a locked district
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
        lastContactTime = Time.time;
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
        lastContactTime = Time.time;
        Pressure = Mathf.Clamp01(Pressure + RamPressure);
        if (Pressure >= 1f)
            End(State.Busted);
    }

    // ---------------------------------------------------------------- Ending

    /// <summary>A hired officer caught it (the officer's pay goes out instead of yours).</summary>
    public bool CaughtByOfficer { get; private set; }

    public void OfficerCaught()
    {
        if (finished)
            return;
        CaughtByOfficer = true;
        End(State.Busted);
    }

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
        active.Remove(this); // off the meter, the crimes list and the compass straight away
        if (mapMarker != null)
            Destroy(mapMarker);

        bool online = MultiplayerSession.IsOnline;
        bool paid = how == State.Busted && !CaughtByOfficer && (!online || helped);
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
        else if (how == State.Busted && CaughtByOfficer)
        { } // the officer's own message says so
        else if (how == State.Busted)
            MultiplayerToast.Show("Your team stopped the reckless driver!");
        else if (!online || helped)
            MultiplayerToast.Show("The reckless driver got away!");

        if (online && TryGetComponent(out CrimeInstance ci))
        {
            CrimeNet.Forget(ci.Id);
            ci.MarkQuiet();
        }
        // Busted: it smokes, blows up, and the wreck goes once nobody's looking, like crashed
        // traffic. Escaped: it's gone (after a moment, so the payout can use its position).
        if (how == State.Busted)
            StartCoroutine(Wreck());
        else
            Destroy(gameObject, 0.5f);
    }

    // ---------------------------------------------------------------- Wreck

    private ParticleSystem smoke;
    private Transform smokeAt;
    private AudioSource crashSound;
    private static AudioClip explosionClip;
    private static float explosionVolume = 1f;

    // The bomb plant's explosion sound
    private static void FindExplosionSound(CrimeSpawner spawner)
    {
        if (explosionClip != null || spawner == null || spawner.bombPlantPrefab == null)
            return;
        EnterBombPlant bomb = spawner.bombPlantPrefab.GetComponentInChildren<EnterBombPlant>(true);
        if (bomb != null && bomb.explosion != null && bomb.explosion.clip != null)
        {
            explosionClip = bomb.explosion.clip;
            explosionVolume = bomb.explosion.volume;
        }
    }

    private System.Collections.IEnumerator Wreck()
    {
        if (crashSound != null)
            crashSound.Play();
        Vector3 at = smokeAt != null ? smokeAt.position : transform.position + Vector3.up;
        if (smoke != null)
            Instantiate(smoke, at, Quaternion.Euler(-90f, 0f, 0f), transform);

        yield return new WaitForSeconds(1.2f);
        Explode(smokeAt != null ? smokeAt.position : transform.position + Vector3.up);
        Scorch();

        // The wreck stays until nobody's looking at it, then quietly goes (a minute at most)
        yield return new WaitForSeconds(15f);
        var check = new WaitForSeconds(1f);
        float waited = 0f;
        while (waited < 45f && !SpawnVisibility.IsHidden(transform.position, 2f, 5f, transform))
        {
            waited += 1f;
            yield return check;
        }
        Destroy(gameObject);
    }

    // A fireball, a flash of light and a bang, made in code
    private void Explode(Vector3 at)
    {
        if (explosionClip != null)
            AudioSource.PlayClipAtPoint(explosionClip, at, explosionVolume);

        var go = new GameObject("PursuitExplosion");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.6f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 11f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 3f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.3f), new Color(1f, 0.35f, 0.05f));
        main.gravityModifier = -0.2f; // the fire rises
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 120;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 70) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.8f;
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 0.35f), new GradientColorKey(new Color(0.15f, 0.15f, 0.15f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.6f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader != null)
        {
            var m = new Material(shader);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);     // additive
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            r.sharedMaterial = m;
        }
        ps.Play();

        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.6f, 0.25f);
        light.range = 18f;
        light.intensity = 8f;
        StartCoroutine(FadeLight(light));
        Destroy(go, 2.5f);
    }

    private static System.Collections.IEnumerator FadeLight(Light flash)
    {
        float start = flash.intensity;
        while (flash != null && flash.intensity > 0f)
        {
            flash.intensity = Mathf.MoveTowards(flash.intensity, 0f, start * Time.deltaTime * 1.5f);
            yield return null;
        }
    }

    // Burnt: every part of the car goes dark
    private void Scorch()
    {
        foreach (MeshRenderer r in GetComponentsInChildren<MeshRenderer>())
        {
            if (arrow != null && r.transform.IsChildOf(arrow))
                continue;
            foreach (Material m in r.materials)
            {
                Color c = Color.Lerp(m.color, new Color(0.08f, 0.08f, 0.08f), 0.8f);
                m.color = c;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            }
        }
    }

    private void Announce(State s)
    {
        if (s == State.Fleeing && NearestPlayerDistance(transform.position) < 400f)
            MultiplayerToast.Show("Reckless driver! Ram it or pin it with your car to bust it!");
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

