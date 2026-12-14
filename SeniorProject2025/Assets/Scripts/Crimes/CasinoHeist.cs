using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Tier 4: Casino Heist (level 10). A gang hits the casino in three waves of orcs, each bigger than
/// the last; the next wave storms in when the last one is down. Built for the whole team: big pay
/// (2.5x tier 3 XP, 2x credits).
///
/// No prefab: the orcs are copies of the armed robbery's orcs, placed around the casino. Every
/// wave is built at the start (hidden), so online the host's enemy sync covers all of them; each
/// machine sends the next wave in when it sees the last one die.
///
/// The bank robbery (also tier 4, level 10, once DelDedria is open) is the same thing at the bank in
/// DelDedria: the crew gathers in the lot out front, round the armoured truck, never inside a building.
/// Only one tier 4 runs at a time.
/// </summary>
public class CasinoHeist : MonoBehaviour
{
    public const string Key = "CasinoHeist";
    public const string BankKey = "BankHeist";
    public const int RequiredLevel = 10;

    private static readonly int[,] WaveMakeup = { { 3, 1 }, { 3, 3 }, { 4, 4 } }; // melee, ranged
    private const float EngageDistance = 40f;
    private const float XPMultiplier = 2.5f;
    private const float CreditMultiplier = 2f;

    private static readonly List<CasinoHeist> active = new List<CasinoHeist>();
    public static bool AnyActive => active.Count > 0;
    public static CasinoHeist Current => active.Count > 0 ? active[0] : null;

    /// <summary>The bank robbery rather than the casino heist.</summary>
    public bool IsBank { get; private set; }
    public string Title => IsBank ? "Bank Robbery" : "Casino Heist";
    public static bool IsKey(string key) => key == Key || key == BankKey;

    private readonly List<List<GameObject>> waves = new List<List<GameObject>>();
    private int wave;
    private bool engaged, done;
    private CrimeCompletion completion;

    public int Wave => wave + 1;
    public int WaveCount => waves.Count;

    /// <summary>Where the casino is (the middle of its game tables), or null if this city has none.</summary>
    public static Vector3? CasinoPosition()
    {
        EnterCasinoGame[] games = FindObjectsByType<EnterCasinoGame>(FindObjectsSortMode.None);
        if (games.Length == 0)
            return null;
        Vector3 sum = Vector3.zero;
        foreach (EnterCasinoGame g in games)
            sum += g.transform.position;
        return sum / games.Length;
    }

    // The casino building, roughly: the game machines plus a margin for the walls
    private static Bounds CasinoFootprint()
    {
        EnterCasinoGame[] games = FindObjectsByType<EnterCasinoGame>(FindObjectsSortMode.None);
        Bounds b = new Bounds(games[0].transform.position, Vector3.zero);
        foreach (EnterCasinoGame g in games)
            b.Encapsulate(g.transform.position);
        b.Expand(new Vector3(24f, 0f, 24f));
        return b;
    }

    // A spot on the street around the casino, never inside it: outside its footprint, on the NavMesh,
    // with open sky above. Waves come from further out each time, from all sides
    private static Vector3 OutsideSpot(Vector3 centre, Bounds building, int wave, System.Random rng)
    {
        Vector3 fallback = centre;
        for (int tries = 0; tries < 16; tries++)
        {
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            // from the middle out to the footprint's edge in this direction, then a bit further
            float toEdge = Mathf.Min(
                Mathf.Abs(dir.x) > 0.001f ? building.extents.x / Mathf.Abs(dir.x) : float.MaxValue,
                Mathf.Abs(dir.z) > 0.001f ? building.extents.z / Mathf.Abs(dir.z) : float.MaxValue);
            float dist = toEdge + 4f + wave * 5f + (float)rng.NextDouble() * 8f;
            Vector3 p = new Vector3(building.center.x, centre.y, building.center.z) + dir * dist;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                continue;
            p = hit.position;
            fallback = p;
            bool inFootprint = p.x > building.min.x && p.x < building.max.x && p.z > building.min.z && p.z < building.max.z;
            bool roofed = Physics.Raycast(p + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore);
            if (!inFootprint && !roofed)
                return p;
        }
        return fallback;
    }

    // The armoured bank truck parked in the casino's lot (null if there isn't one): the gang hits it
    private static Vector3? BankTruck(Vector3 casino)
    {
        Vector3? best = null;
        float bestD = 120f * 120f;
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (!t.name.StartsWith("ArmoredCar", System.StringComparison.OrdinalIgnoreCase)) continue;
            Vector3 d = t.position - casino;
            d.y = 0f;
            if (d.sqrMagnitude < bestD) { bestD = d.sqrMagnitude; best = t.position; }
        }
        return best;
    }

    // Around the truck: 5-13 m from it, on the NavMesh, open sky
    private static bool TruckSpot(Vector3 truck, System.Random rng, out Vector3 spot)
    {
        for (int tries = 0; tries < 16; tries++)
        {
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float dist = 5f + (float)rng.NextDouble() * 8f;
            Vector3 p = truck + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
            if (Physics.Raycast(hit.position + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) continue;
            spot = hit.position;
            return true;
        }
        spot = default;
        return false;
    }

    // The casino's parking lot: the biggest flat "Parking" piece near it (null if there's none)
    private static Bounds? ParkingLot(Vector3 casino)
    {
        Bounds? best = null;
        float bestArea = 0f;
        foreach (MeshRenderer r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            Bounds b = r.bounds;
            if (b.size.y > 1.5f || b.size.x < 8f || b.size.z < 8f) continue;
            Vector3 d = b.center - casino;
            d.y = 0f;
            if (d.sqrMagnitude > 110f * 110f) continue;
            bool lot = false;
            for (Transform t = r.transform; t != null && !lot; t = t.parent)
                lot = t.name.ToLowerInvariant().Contains("parking");
            if (!lot) continue;
            float area = b.size.x * b.size.z;
            if (area > bestArea) { bestArea = area; best = b; }
        }
        return best;
    }

    // A spot in the parking lot (on the NavMesh, open sky), so the orcs are inside the play area
    // (around the building they could end up past the invisible wall at the city's edge)
    private static bool LotSpot(Bounds lot, System.Random rng, out Vector3 spot)
    {
        for (int tries = 0; tries < 12; tries++)
        {
            Vector3 p = new Vector3(
                Mathf.Lerp(lot.min.x + 2f, lot.max.x - 2f, (float)rng.NextDouble()),
                lot.max.y + 0.5f,
                Mathf.Lerp(lot.min.z + 2f, lot.max.z - 2f, (float)rng.NextDouble()));
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
            if (Physics.Raycast(hit.position + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) continue;
            spot = hit.position;
            return true;
        }
        spot = default;
        return false;
    }

    // ---------------------------------------------------------------- The bank (DelDedria)

    /// <summary>The bank building in DelDedria (its walls), or null if this city has none.</summary>
    public static Bounds? BankBuilding()
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (t.name != "Bank") continue;
            Bounds b = default;
            bool any = false;
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            if (any && b.size.x > 8f && b.size.z > 8f && Districts.Of(b.center) == Districts.DelDedria)
                return b;
        }
        return null;
    }

    // Which way the bank's doors face: towards its armoured truck, out front in the lot (north here)
    private static Vector3 BankFront(Bounds bank)
    {
        Vector3? truck = BankTruck(bank.center);
        Vector3 d = truck.HasValue ? truck.Value - bank.center : Vector3.forward;
        return Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(d.z));
    }

    // A spot in the lot in front of the bank: past the steps, across the front, on the NavMesh with open
    // sky, never inside the bank (the lot wraps round its sides too, but the front is where the truck is)
    private static bool BankSpot(Bounds bank, Vector3 front, System.Random rng, out Vector3 spot)
    {
        Vector3 side = new Vector3(front.z, 0f, -front.x);
        float halfDepth = Mathf.Abs(Vector3.Dot(bank.extents, front));
        float halfWidth = Mathf.Abs(Vector3.Dot(bank.extents, side));
        Bounds walls = bank;
        walls.Expand(new Vector3(2f, 0f, 2f));
        for (int tries = 0; tries < 20; tries++)
        {
            float across = ((float)rng.NextDouble() * 2f - 1f) * (halfWidth + 3f);
            float outFront = halfDepth + 2.5f + (float)rng.NextDouble() * 6.5f;
            Vector3 p = new Vector3(bank.center.x, bank.min.y + 1f, bank.center.z) + front * outFront + side * across;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
            Vector3 h = hit.position;
            if (h.x > walls.min.x && h.x < walls.max.x && h.z > walls.min.z && h.z < walls.max.z) continue;
            if (Physics.Raycast(h + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) continue;
            spot = h;
            return true;
        }
        spot = default;
        return false;
    }

    /// <summary>Builds the heist (bank: the bank robbery). The seed places the orcs the same way on every machine.</summary>
    public static GameObject Build(int seed, CrimeSpawner spawner, bool bank = false)
    {
        Bounds? bankWalls = bank ? BankBuilding() : null;
        Vector3 bankFront = bankWalls.HasValue ? BankFront(bankWalls.Value) : Vector3.forward;
        Vector3? at = !bank ? CasinoPosition()
            : bankWalls.HasValue ? bankWalls.Value.center + bankFront * (Mathf.Abs(Vector3.Dot(bankWalls.Value.extents, bankFront)) + 5f) : (Vector3?)null;
        if (at == null || spawner == null || spawner.armedRobberyPrefab == null)
            return null;

        // Every orc variant the robbery has (different builds and outfits), not just the first one
        var melees = new List<GameObject>();
        var rangeds = new List<GameObject>();
        foreach (MeleeOrcEnemy m in spawner.armedRobberyPrefab.GetComponentsInChildren<MeleeOrcEnemy>(true)) melees.Add(m.gameObject);
        foreach (RangedOrcEnemy r in spawner.armedRobberyPrefab.GetComponentsInChildren<RangedOrcEnemy>(true)) rangeds.Add(r.gameObject);
        if (melees.Count == 0 && rangeds.Count == 0)
            return null;

        GameObject root = new GameObject(bank ? "BankHeist" : "CasinoHeist");
        root.transform.position = new Vector3(at.Value.x, bank ? bankWalls.Value.min.y : at.Value.y, at.Value.z);
        CasinoHeist heist = root.AddComponent<CasinoHeist>();
        heist.IsBank = bank;
        System.Random rng = new System.Random(seed);
        Bounds building = bank ? bankWalls.Value : CasinoFootprint();
        Bounds? lot = bank ? null : ParkingLot(at.Value);
        Vector3? truck = bank ? null : BankTruck(at.Value);

        for (int w = 0; w < WaveMakeup.GetLength(0); w++)
        {
            GameObject group = new GameObject("Wave" + (w + 1));
            group.transform.SetParent(root.transform, false);
            List<GameObject> list = new List<GameObject>();
            for (int kind = 0; kind < 2; kind++)
            {
                List<GameObject> pool = kind == 0 ? (melees.Count > 0 ? melees : rangeds) : (rangeds.Count > 0 ? rangeds : melees);
                for (int i = 0; i < WaveMakeup[w, kind]; i++)
                {
                    GameObject source = pool[(w * 3 + i) % pool.Count];
                    Vector3 p = bank && BankSpot(building, bankFront, rng, out Vector3 byBank)
                        ? byBank // in the lot out front of the bank
                        : truck.HasValue && TruckSpot(truck.Value, rng, out Vector3 byTruck)
                        ? byTruck // around the bank truck in the lot
                        : lot.HasValue && LotSpot(lot.Value, rng, out Vector3 inLot)
                        ? inLot // elsewhere in the casino's parking lot
                        : OutsideSpot(at.Value, building, w, rng); // on the street, never inside
                    GameObject orc = Instantiate(source, p, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), group.transform);
                    orc.SetActive(true);
                    list.Add(orc);
                }
            }
            group.SetActive(w == 0);
            heist.waves.Add(list);
        }
        heist.AddMapMarker(spawner);
        return root;
    }

    private void AddMapMarker(CrimeSpawner spawner)
    {
        ColorLoop loop = spawner.armedRobberyPrefab.GetComponentInChildren<ColorLoop>(true);
        if (loop == null && spawner.vandalismPrefab != null)
            loop = spawner.vandalismPrefab.GetComponentInChildren<ColorLoop>(true);
        // Text until it gets its own icon, a bit bigger: it's a big one
        MapLabel label = MapLabel.Create(transform, IsBank ? "BANK JOB" : "HEIST", loop, 1.3f);
        if (label != null && !IsBank)
        {
            // The casino's own card icon sits right here: draw the text above it (nearer the map
            // camera, so the icon doesn't cover it) and just north of it, not underneath
            TMPro.TextMeshPro tmp = label.GetComponent<TMPro.TextMeshPro>();
            float tall = tmp != null ? tmp.rectTransform.sizeDelta.y : 10f;
            label.transform.position += Vector3.up * 2f + Vector3.forward * tall * 0.85f; // just above the cards icon (1.6 sat too far up)
            if (tmp != null) tmp.sortingOrder = 50;
        }
    }

    private void Awake() => active.Add(this);
    private void OnDestroy() => active.Remove(this);

    private void Start()
    {
        completion = FindFirstObjectByType<CrimeCompletion>();
    }

    private static bool Alive(GameObject orc) =>
        orc != null && (orc.CompareTag("MeleeOrcEnemy") || orc.CompareTag("RangedOrcEnemy"));

    private void Update()
    {
        if (done || waves.Count == 0)
            return;

        if (!engaged && PoliceDispatch.PlayerNear(transform.position) || !engaged && Near(EngageDistance))
        {
            engaged = true;
            Engage(wave);
            Announce((IsBank ? "BANK ROBBERY! Wave 1 of " : "CASINO HEIST! Wave 1 of ") + waves.Count);
        }

        foreach (GameObject orc in waves[wave])
            if (Alive(orc))
                return;

        // This wave is down
        if (wave + 1 < waves.Count)
        {
            wave++;
            waves[wave][0].transform.parent.gameObject.SetActive(true);
            Engage(wave);
            Announce(wave + 1 == waves.Count ? "FINAL WAVE!" : "Wave " + (wave + 1) + " of " + waves.Count + " incoming!");
            return;
        }

        done = true;
        if (completion != null)
            completion.CrimeStopped(Mathf.RoundToInt(completion.tierThreeXP * XPMultiplier),
                Mathf.RoundToInt(completion.tierThreeCredits * CreditMultiplier), false, 4, gameObject);
        Destroy(gameObject);
    }

    private bool Near(float distance)
    {
        Transform me = LocalPlayer.Transform;
        return me != null && (me.position - transform.position).sqrMagnitude < distance * distance;
    }

    // Host / single player: this wave comes straight for you
    private void Engage(int w)
    {
        if (!engaged || CrimeNet.IsClient)
            return;
        foreach (GameObject orc in waves[w])
            if (Alive(orc))
                orc.SendMessage("BecomeHostile", SendMessageOptions.DontRequireReceiver);
    }

    private void Announce(string text)
    {
        if (Near(250f))
            MultiplayerToast.Show(text);
    }
}
