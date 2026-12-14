using UnityEngine;
using System.Collections.Generic;

public class CrimeSpawner : MonoBehaviour
{
    [Header("Script Grabs")]
    public PlayerData playerData;

    [Header("Spawn Locations")]
    // Tier 1 Crimes
    public GameObject[] illegalParkedCarLocations;
    public GameObject[] graffitiLocations;

    // Tier 2 Crimes
    public GameObject[] drugDealLocations;
    public GameObject[] streetFightLocations;
    public GameObject[] vandalismLocations;

    // Tier 3 Crimes
    public GameObject[] armedRobberyLocations;
    public GameObject[] bombPlantLocations;

    [Header("Crime Prefabs")]
    // Tier 1 Crimes
    public GameObject illegalParkedCarPrefab;
    public GameObject graffitiPrefab;

    // Tier 2 Crimes
    public GameObject drugDealPrefab;
    public GameObject streetFightPrefab;
    public GameObject vandalismPrefab;

    // Tier 3 Crimes
    public GameObject armedRobberyPrefab;
    public GameObject bombPlantPrefab;

    [Header("Spawning Intervals")]
    public float tierOneInterval = 40f;
    public float tierTwoInterval = 70f;
    public float tierThreeInterval = 110f;

    [Header("Pacing (so crimes don't pile up)")]
    [Tooltip("Seconds between any two new crimes (shorter with more players online)")]
    public float minGapBetweenCrimes = 25f;
    [Tooltip("Seconds of calm after a crime is finished before the next one can appear")]
    public float breatherAfterClear = 15f;

    private float gapTimer;
    private float countTimer;
    private int activeCount;

    private static readonly string[] CrimeTags =
        { "crimeOne", "crimeTwo", "crimeThree", "crimeFour", "crimeFive", "crimeSix", "crimeSeven" };

    private float tierOneTimer;
    private float tierTwoTimer;
    private float tierThreeTimer;

    [SerializeField] private AudioSource crimeSpawnerAudioSource;
    [SerializeField] private AudioClip spawnCrimeSound;

    private struct CrimeOption
    {
        public string key;
        public GameObject prefab;
        public GameObject[] locations;
        public List<int> allowed; // spawn points inside districts on your beat
    }

    /// <summary>The city's spawner (online, teammates build the host's crimes through it).</summary>
    public static CrimeSpawner Instance { get; private set; }

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private readonly List<CrimeOption> candidates = new List<CrimeOption>();

    void Start()
    {
        // Online, only the host picks crimes; everyone else builds the host's (see CrimeNet)
        if (CrimeNet.IsClient)
        {
            CrimeNet.ClientCityReady(this);
            return;
        }

        tierOneTimer = tierOneInterval;
        tierTwoTimer = tierTwoInterval;
        tierThreeTimer = tierThreeInterval;

        // Start the game with a tier 1 crime (no sound for the first one)
        if (TrySpawnCrime(1, playSound: false))
            gapTimer = MinGap();
    }

    void Update()
    {
        // Single player, in a shop or casino game: no new crimes and no Heat drift until you're back
        if (OnlineOverlay.CityOnHold)
            return;

        if (CrimeNet.IsClient)
            return;

        CityEvents.Tick(this, Time.deltaTime);
        Districts.Tick(Time.deltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Testing: F6 starts the next city event now
        // F7 starts a casino heist (Shift+F7 the bank robbery), F8 a pursuit (ignoring level)
        var keys = UnityEngine.InputSystem.Keyboard.current;
        if (keys != null && keys.f6Key.wasPressedThisFrame)
            CityEvents.StartNextNow();
        if (keys != null && keys.f7Key.wasPressedThisFrame && !CasinoHeist.AnyActive)
        {
            int seed = Random.Range(1, int.MaxValue);
            bool bankJob = keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed;
            GameObject heist = CasinoHeist.Build(seed, this, bankJob);
            if (heist != null) CrimeNet.HostSpawned(heist, bankJob ? CasinoHeist.BankKey : CasinoHeist.Key, seed);
        }
        if (keys != null && keys.f8Key.wasPressedThisFrame && !PursuitCrime.AnyActive)
        {
            int loc = PursuitCrime.PickLocation();
            GameObject car = loc >= 0 ? PursuitCrime.Build(loc, this) : null;
            if (car != null) CrimeNet.HostSpawned(car, PursuitCrime.Key, loc);
        }
#endif

        // How many crimes are running (checked once a second). When one gets finished, the
        // city stays calm for a bit before the next one shows up.
        gapTimer -= Time.deltaTime * CityEvents.SpawnRate;
        countTimer -= Time.deltaTime;
        if (countTimer <= 0f)
        {
            countTimer = 1f;
            int now = ActiveCrimes();
            if (now < activeCount)
                gapTimer = Mathf.Max(gapTimer, breatherAfterClear);
            activeCount = now;
        }

        // Bigger crimes get first pick so the frequent small ones can't crowd them out.
        // A tier that's due waits (instead of being skipped) while the city is full or too soon.
        if (Tick(ref tierThreeTimer)) TrySpawnDue(3, ref tierThreeTimer, tierThreeInterval);
        if (Tick(ref tierTwoTimer)) TrySpawnDue(2, ref tierTwoTimer, tierTwoInterval);
        if (Tick(ref tierOneTimer)) TrySpawnDue(1, ref tierOneTimer, tierOneInterval);
    }

    private static bool Tick(ref float timer)
    {
        timer -= Time.deltaTime * CityEvents.SpawnRate; // faster during a Crime Wave
        return timer <= 0f;
    }

    private void TrySpawnDue(int tier, ref float timer, float interval)
    {
        if (StationSiege.AnyActive)
            return; // the final stand: the whole city is at the station, no other crimes
        if (gapTimer > 0f || activeCount >= MaxActiveCrimes())
            return; // stays due; spawns as soon as there's room

        timer = interval * Random.Range(0.85f, 1.15f); // a little variety so tiers don't line up
        if (TrySpawnCrime(tier, playSound: true))
        {
            activeCount++;
            gapTimer = MinGap();
        }
    }

    /// <summary>How many crimes may run at once: 1 while you're learning (levels 1-2), 2 from level 3,
    /// 3 from level 6. Online, one more per extra player; one more during a Crime Wave. At most 5.</summary>
    public int MaxActiveCrimes()
    {
        int level = UnlockedLevel();
        int cap = level < 2 ? 1 : level < 6 ? 2 : 3; // less waiting around early on
        if (CrimeNet.Online)
            cap += Mathf.Max(0, NetworkPlayer.All.Count - 1);
        if (CityEvents.SpawnRate > 1f)
            cap += 1;
        return Mathf.Min(cap, 5);
    }

    private float MinGap()
    {
        int players = CrimeNet.Online ? Mathf.Max(1, NetworkPlayer.All.Count) : 1;
        return minGapBetweenCrimes / Mathf.Sqrt(players);
    }

    /// <summary>Crimes running right now (each kind can only run once at a time).</summary>
    public int ActiveCrimes()
    {
        int n = 0;
        foreach (string tag in CrimeTags)
            if (GameObject.FindWithTag(tag) != null)
                n++;
        if (PursuitCrime.AnyActive) n++;
        if (CasinoHeist.AnyActive) n++;
        return n;
    }

    /// <summary>Is any crime of this tier unlocked and not already running?</summary>
    public bool CanSpawnTier(int tier)
    {
        candidates.Clear();
        if (tier == 3)
        {
            AddIfAvailable("ArmedRobbery", armedRobberyPrefab, armedRobberyLocations, "crimeFive", 6, 3);
            AddIfAvailable("BombPlant", bombPlantPrefab, bombPlantLocations, "crimeSix", 7, 3);
        }
        bool any = candidates.Count > 0;
        candidates.Clear();
        return any;
    }

    public bool isCrimeActive(string crimeTag)
    {
        return GameObject.FindWithTag(crimeTag) != null;
    }

    public void spawnCrime(int tier)
    {
        TrySpawnCrime(tier, playSound: true);
    }

    private bool TrySpawnCrime(int tier, bool playSound)
    {
        candidates.Clear();

        switch (tier)
        {
            case 1:
                AddIfAvailable("IllegalParking", illegalParkedCarPrefab, illegalParkedCarLocations, "crimeOne", 1, 1);
                AddIfAvailable("Graffiti", graffitiPrefab, graffitiLocations, "crimeTwo", 2, 1);
                break;

            case 2:
                AddIfAvailable("Vandalism", vandalismPrefab, vandalismLocations, "crimeSeven", 3, 2);
                AddIfAvailable("StreetFight", streetFightPrefab, streetFightLocations, "crimeThree", 4, 2);
                AddIfAvailable("DrugDeal", drugDealPrefab, drugDealLocations, "crimeFour", 5, 2);
                if (UnlockedLevel() >= PursuitCrime.RequiredLevel && !PursuitCrime.AnyActive && Districts.IsUnlocked(Districts.DelDedria))
                    candidates.Add(new CrimeOption { key = PursuitCrime.Key });
                break;

            case 3:
                AddIfAvailable("ArmedRobbery", armedRobberyPrefab, armedRobberyLocations, "crimeFive", 6, 3);
                AddIfAvailable("BombPlant", bombPlantPrefab, bombPlantLocations, "crimeSix", 7, 3);
                // Tier 4: a rare casino heist for the whole team
                if (UnlockedLevel() >= CasinoHeist.RequiredLevel && !CasinoHeist.AnyActive && Districts.IsUnlocked(Districts.Morgatelis) && Random.value < 0.35f)
                    candidates.Add(new CrimeOption { key = CasinoHeist.Key });
                // ...or the bank in DelDedria (one tier 4 at a time)
                if (UnlockedLevel() >= CasinoHeist.RequiredLevel && !CasinoHeist.AnyActive && Districts.IsUnlocked(Districts.DelDedria) && Random.value < 0.35f)
                    candidates.Add(new CrimeOption { key = CasinoHeist.BankKey });
                break;
        }

        if (candidates.Count == 0)
            return false;

        CrimeOption chosen = candidates[Random.Range(0, candidates.Count)];
        int location;
        GameObject crime;
        if (chosen.key == PursuitCrime.Key)
        {
            // No prefab: a getaway car on a road somewhere out of sight
            location = PursuitCrime.PickLocation();
            crime = location >= 0 ? PursuitCrime.Build(location, this) : null;
            if (crime == null)
                return false;
        }
        else if (CasinoHeist.IsKey(chosen.key))
        {
            location = Random.Range(1, int.MaxValue); // the seed that places the orcs
            crime = CasinoHeist.Build(location, this, chosen.key == CasinoHeist.BankKey);
            if (crime == null)
                return false;
        }
        else
        {
            location = PickLocation(chosen, tier);
            crime = Instantiate(chosen.prefab, chosen.locations[location].transform.position, Quaternion.identity);
        }
        CrimeModifier.Roll(crime, chosen.key, CasinoHeist.IsKey(chosen.key) ? 4 : tier, Random.Range(1, int.MaxValue));
        CrimeNet.HostSpawned(crime, chosen.key, location); // online: teammates get the same crime
        Districts.Track(crime, CasinoHeist.IsKey(chosen.key) ? 4 : tier); // the heist is tier 4

        if (playSound && crimeSpawnerAudioSource != null)
            crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
        return true;
    }

    /// <summary>
    /// The first shift's scripted calls (see FirstShift): a street fight a short drive away, then a
    /// reckless driver, whatever your level. Single player or host only. Returns the crime, or null
    /// if it can't run right now (already running, nowhere to put it).
    /// </summary>
    public GameObject SpawnFirstShiftCrime(string key, Vector3 near)
    {
        if (CrimeNet.IsClient)
            return null;
        GameObject crime;
        int location, tier = 2;
        if (key == PursuitCrime.Key)
        {
            if (PursuitCrime.AnyActive)
                return null;
            location = PursuitCrime.PickLocation(onBeatOnly: true);
            crime = location >= 0 ? PursuitCrime.Build(location, this) : null;
        }
        else if (key == "StreetFight")
        {
            if (streetFightPrefab == null || streetFightLocations == null || isCrimeActive("crimeThree"))
                return null;
            // The spawn point closest to a short drive away (about 150 m), on your beat
            location = -1;
            float best = float.MaxValue;
            for (int i = 0; i < streetFightLocations.Length; i++)
            {
                GameObject at = streetFightLocations[i];
                if (at == null || Districts.SpawnWeight(Districts.Of(at.transform.position), tier) <= 0f)
                    continue;
                float score = Mathf.Abs(Vector3.Distance(at.transform.position, near) - 150f);
                if (score < best) { best = score; location = i; }
            }
            crime = location >= 0 ? Instantiate(streetFightPrefab, streetFightLocations[location].transform.position, Quaternion.identity) : null;
        }
        else
            return null;

        if (crime == null)
            return null;
        CrimeModifier.Roll(crime, key, tier, Random.Range(1, int.MaxValue)); // no twist during the briefing
        CrimeNet.HostSpawned(crime, key, location);
        Districts.Track(crime, tier);
        gapTimer = Mathf.Max(gapTimer, MinGap()); // no pile-up right behind it
        if (crimeSpawnerAudioSource != null)
            crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
        return crime;
    }

    // A crime can spawn if the player is a high enough level and it isn't already running
    private void AddIfAvailable(string key, GameObject prefab, GameObject[] locations, string crimeTag, int requiredLevel, int tier)
    {
        if (prefab == null || locations == null || locations.Length == 0)
            return;

        if (UnlockedLevel() < requiredLevel || isCrimeActive(crimeTag))
            return;

        // Only spawn points in districts on your beat (that allow crimes this big)
        var allowed = new List<int>();
        for (int i = 0; i < locations.Length; i++)
            if (locations[i] != null && Districts.SpawnWeight(Districts.Of(locations[i].transform.position), tier) > 0f)
                allowed.Add(i);
        if (allowed.Count == 0)
            return;

        candidates.Add(new CrimeOption { key = key, prefab = prefab, locations = locations, allowed = allowed });
    }

    // Hotter districts get more of the crimes
    private static int PickLocation(CrimeOption option, int tier)
    {
        float total = 0f;
        foreach (int i in option.allowed)
            total += Districts.SpawnWeight(Districts.Of(option.locations[i].transform.position), tier);
        float roll = Random.value * total;
        foreach (int i in option.allowed)
        {
            roll -= Districts.SpawnWeight(Districts.Of(option.locations[i].transform.position), tier);
            if (roll <= 0f)
                return i;
        }
        return option.allowed[option.allowed.Count - 1];
    }

    // Online, the highest level in the room unlocks crimes for everyone
    private int UnlockedLevel() => CrimeNet.Online ? CrimeNet.HighestLevel(playerData.level) : playerData.level;

    /// <summary>The level a crime needs (same numbers as in TrySpawnCrime).</summary>
    /// <summary>The tier of a crime by its key (the heist is 4).</summary>
    public static int TierOf(string key)
    {
        switch (key)
        {
            case "IllegalParking": case "Graffiti": return 1;
            case "ArmedRobbery": case "BombPlant": return 3;
            case CasinoHeist.Key: case CasinoHeist.BankKey: return 4;
            default: return 2;
        }
    }

    public static int RequiredLevel(string key)
    {
        switch (key)
        {
            case "IllegalParking": return 1;
            case "Graffiti": return 2;
            case "Vandalism": return 3;
            case "StreetFight": return 4;
            case "DrugDeal": return 5;
            case "ArmedRobbery": return 6;
            case "BombPlant": return 7;
            case PursuitCrime.Key: return PursuitCrime.RequiredLevel;
            case CasinoHeist.Key: case CasinoHeist.BankKey: return CasinoHeist.RequiredLevel;
            default: return 1;
        }
    }

    // ---------------------------------------------------------------- Dev console

    private static readonly (string key, string tag, string[] names)[] DebugCrimes =
    {
        ("IllegalParking", "crimeOne", new[] { "parking", "illegalparking" }),
        ("Graffiti", "crimeTwo", new[] { "graffiti" }),
        ("Vandalism", "crimeSeven", new[] { "vandalism" }),
        ("StreetFight", "crimeThree", new[] { "fight", "streetfight", "assault" }),
        ("DrugDeal", "crimeFour", new[] { "drugs", "drugdeal", "drug" }),
        (PursuitCrime.Key, null, new[] { "pursuit", "reckless", "driving" }),
        ("ArmedRobbery", "crimeFive", new[] { "robbery", "armedrobbery" }),
        ("BombPlant", "crimeSix", new[] { "bomb", "bombplant" }),
        (CasinoHeist.Key, null, new[] { "casino", "heist", "casinoheist" }),
        (CasinoHeist.BankKey, null, new[] { "bank", "bankrobbery", "bankheist" }),
    };

    /// <summary>The names the dev console's "crime" command takes.</summary>
    public static string DebugCrimeNames()
    {
        var names = new List<string>();
        foreach (var c in DebugCrimes) names.Add(c.names[0]);
        return string.Join("  ", names);
    }

    /// <summary>
    /// Dev console: start this crime now, whatever your level or beat, at its spawn point nearest you.
    /// Returns what happened, to print.
    /// </summary>
    public string DebugSpawn(string name)
    {
        name = name.ToLowerInvariant();
        int found = -1;
        for (int i = 0; i < DebugCrimes.Length && found < 0; i++)
            if (System.Array.IndexOf(DebugCrimes[i].names, name) >= 0) found = i;
        if (found < 0)
            return "No crime called \"" + name + "\". Try: " + DebugCrimeNames();
        if (CrimeNet.IsClient)
            return "Only the host can start crimes.";
        var (key, tag, _) = DebugCrimes[found];
        int tier = TierOf(key);

        int location;
        GameObject crime;
        if (key == PursuitCrime.Key)
        {
            if (PursuitCrime.AnyActive) return "A pursuit is already running.";
            location = PursuitCrime.PickLocation();
            crime = location >= 0 ? PursuitCrime.Build(location, this) : null;
        }
        else if (CasinoHeist.IsKey(key))
        {
            if (CasinoHeist.AnyActive) return "A tier 4 crime is already running.";
            location = Random.Range(1, int.MaxValue);
            crime = CasinoHeist.Build(location, this, key == CasinoHeist.BankKey);
        }
        else
        {
            if (isCrimeActive(tag)) return "That crime is already running.";
            GameObject prefab = SpawnPrefab(key, out GameObject[] locations);
            location = -1;
            float best = float.MaxValue;
            Vector3 me = LocalPlayer.Transform != null ? LocalPlayer.Transform.position : transform.position;
            if (locations != null)
                for (int i = 0; i < locations.Length; i++)
                {
                    if (locations[i] == null) continue;
                    float d = (locations[i].transform.position - me).sqrMagnitude;
                    if (d < best) { best = d; location = i; }
                }
            crime = prefab != null && location >= 0 ? Instantiate(prefab, locations[location].transform.position, Quaternion.identity) : null;
        }
        if (crime == null)
            return "Couldn't place that crime here.";
        CrimeModifier.Roll(crime, key, tier, Random.Range(1, int.MaxValue));
        CrimeNet.HostSpawned(crime, key, location);
        Districts.Track(crime, tier);
        if (crimeSpawnerAudioSource != null && spawnCrimeSound != null)
            crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
        return "Started " + DebugCrimes[found].names[0] + " in " + Districts.Names[Districts.Of(crime.transform.position)] + ".";
    }

    private GameObject SpawnPrefab(string key, out GameObject[] locations)
    {
        switch (key)
        {
            case "IllegalParking": locations = illegalParkedCarLocations; return illegalParkedCarPrefab;
            case "Graffiti": locations = graffitiLocations; return graffitiPrefab;
            case "Vandalism": locations = vandalismLocations; return vandalismPrefab;
            case "StreetFight": locations = streetFightLocations; return streetFightPrefab;
            case "DrugDeal": locations = drugDealLocations; return drugDealPrefab;
            case "ArmedRobbery": locations = armedRobberyLocations; return armedRobberyPrefab;
            case "BombPlant": locations = bombPlantLocations; return bombPlantPrefab;
            default: locations = null; return null;
        }
    }

    /// <summary>Online teammate: build the crime the host spawned, at the same spot.</summary>
    public GameObject SpawnFromNetwork(string key, int location)
    {
        GameObject prefab;
        GameObject[] locations;
        switch (key)
        {
            case "IllegalParking": prefab = illegalParkedCarPrefab; locations = illegalParkedCarLocations; break;
            case "Graffiti": prefab = graffitiPrefab; locations = graffitiLocations; break;
            case "Vandalism": prefab = vandalismPrefab; locations = vandalismLocations; break;
            case "StreetFight": prefab = streetFightPrefab; locations = streetFightLocations; break;
            case "DrugDeal": prefab = drugDealPrefab; locations = drugDealLocations; break;
            case "ArmedRobbery": prefab = armedRobberyPrefab; locations = armedRobberyLocations; break;
            case "BombPlant": prefab = bombPlantPrefab; locations = bombPlantLocations; break;
            case CasinoHeist.Key:
            case CasinoHeist.BankKey:
                GameObject heist = CasinoHeist.Build(location, this, key == CasinoHeist.BankKey);
                if (heist != null && crimeSpawnerAudioSource != null && spawnCrimeSound != null)
                    crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
                return heist;
            case StationSiege.Key:
                return StationSiege.Build(location, this);
            case PursuitCrime.Key:
                GameObject car = PursuitCrime.Build(location, this);
                if (car != null && crimeSpawnerAudioSource != null && spawnCrimeSound != null)
                    crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
                return car;
            default: return null;
        }
        if (prefab == null || locations == null || location < 0 || location >= locations.Length)
            return null;

        GameObject crime = Instantiate(prefab, locations[location].transform.position, Quaternion.identity);
        if (crimeSpawnerAudioSource != null && spawnCrimeSound != null)
            crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
        return crime;
    }
}
