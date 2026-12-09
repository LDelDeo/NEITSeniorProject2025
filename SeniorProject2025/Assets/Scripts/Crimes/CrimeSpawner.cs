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
    public float tierOneInterval = 45f;
    public float tierTwoInterval = 60f;
    public float tierThreeInterval = 75f;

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
        TrySpawnCrime(1, playSound: false);
    }

    void Update()
    {
        if (CrimeNet.IsClient)
            return;

        CityEvents.Tick(this, Time.deltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Testing: F6 starts the next city event now
        // F7 starts a casino heist, F8 a pursuit (ignoring level)
        var keys = UnityEngine.InputSystem.Keyboard.current;
        if (keys != null && keys.f6Key.wasPressedThisFrame)
            CityEvents.StartNextNow();
        if (keys != null && keys.f7Key.wasPressedThisFrame && !CasinoHeist.AnyActive)
        {
            int seed = Random.Range(1, int.MaxValue);
            GameObject heist = CasinoHeist.Build(seed, this);
            if (heist != null) CrimeNet.HostSpawned(heist, CasinoHeist.Key, seed);
        }
        if (keys != null && keys.f8Key.wasPressedThisFrame && !PursuitCrime.AnyActive)
        {
            int loc = PursuitCrime.PickLocation();
            GameObject car = loc >= 0 ? PursuitCrime.Build(loc, this) : null;
            if (car != null) CrimeNet.HostSpawned(car, PursuitCrime.Key, loc);
        }
#endif

        if (Tick(ref tierOneTimer, tierOneInterval)) spawnCrime(1);
        if (Tick(ref tierTwoTimer, tierTwoInterval)) spawnCrime(2);
        if (Tick(ref tierThreeTimer, tierThreeInterval)) spawnCrime(3);
    }

    private static bool Tick(ref float timer, float interval)
    {
        timer -= Time.deltaTime * CityEvents.SpawnRate; // faster during a Crime Wave
        if (timer > 0f)
            return false;

        timer = interval;
        return true;
    }

    /// <summary>Is any crime of this tier unlocked and not already running?</summary>
    public bool CanSpawnTier(int tier)
    {
        candidates.Clear();
        if (tier == 3)
        {
            AddIfAvailable("ArmedRobbery", armedRobberyPrefab, armedRobberyLocations, "crimeFive", 6);
            AddIfAvailable("BombPlant", bombPlantPrefab, bombPlantLocations, "crimeSix", 7);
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

    private void TrySpawnCrime(int tier, bool playSound)
    {
        candidates.Clear();

        switch (tier)
        {
            case 1:
                AddIfAvailable("IllegalParking", illegalParkedCarPrefab, illegalParkedCarLocations, "crimeOne", 1);
                AddIfAvailable("Graffiti", graffitiPrefab, graffitiLocations, "crimeTwo", 2);
                break;

            case 2:
                AddIfAvailable("Vandalism", vandalismPrefab, vandalismLocations, "crimeSeven", 3);
                AddIfAvailable("StreetFight", streetFightPrefab, streetFightLocations, "crimeThree", 4);
                AddIfAvailable("DrugDeal", drugDealPrefab, drugDealLocations, "crimeFour", 5);
                if (UnlockedLevel() >= PursuitCrime.RequiredLevel && !PursuitCrime.AnyActive)
                    candidates.Add(new CrimeOption { key = PursuitCrime.Key });
                break;

            case 3:
                AddIfAvailable("ArmedRobbery", armedRobberyPrefab, armedRobberyLocations, "crimeFive", 6);
                AddIfAvailable("BombPlant", bombPlantPrefab, bombPlantLocations, "crimeSix", 7);
                // Tier 4: a rare casino heist for the whole team
                if (UnlockedLevel() >= CasinoHeist.RequiredLevel && !CasinoHeist.AnyActive && Random.value < 0.35f)
                    candidates.Add(new CrimeOption { key = CasinoHeist.Key });
                break;
        }

        if (candidates.Count == 0)
            return;

        CrimeOption chosen = candidates[Random.Range(0, candidates.Count)];
        int location;
        GameObject crime;
        if (chosen.key == PursuitCrime.Key)
        {
            // No prefab: a getaway car on a road somewhere out of sight
            location = PursuitCrime.PickLocation();
            crime = location >= 0 ? PursuitCrime.Build(location, this) : null;
            if (crime == null)
                return;
        }
        else if (chosen.key == CasinoHeist.Key)
        {
            location = Random.Range(1, int.MaxValue); // the seed that places the orcs
            crime = CasinoHeist.Build(location, this);
            if (crime == null)
                return;
        }
        else
        {
            location = Random.Range(0, chosen.locations.Length);
            crime = Instantiate(chosen.prefab, chosen.locations[location].transform.position, Quaternion.identity);
        }
        CrimeNet.HostSpawned(crime, chosen.key, location); // online: teammates get the same crime

        if (playSound && crimeSpawnerAudioSource != null)
            crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
    }

    // A crime can spawn if the player is a high enough level and it isn't already running
    private void AddIfAvailable(string key, GameObject prefab, GameObject[] locations, string crimeTag, int requiredLevel)
    {
        if (prefab == null || locations == null || locations.Length == 0)
            return;

        if (UnlockedLevel() < requiredLevel || isCrimeActive(crimeTag))
            return;

        candidates.Add(new CrimeOption { key = key, prefab = prefab, locations = locations });
    }

    // Online, the highest level in the room unlocks crimes for everyone
    private int UnlockedLevel() => CrimeNet.Online ? CrimeNet.HighestLevel(playerData.level) : playerData.level;

    /// <summary>The level a crime needs (same numbers as in TrySpawnCrime).</summary>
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
            case CasinoHeist.Key: return CasinoHeist.RequiredLevel;
            default: return 1;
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
                GameObject heist = CasinoHeist.Build(location, this);
                if (heist != null && crimeSpawnerAudioSource != null && spawnCrimeSound != null)
                    crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
                return heist;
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
