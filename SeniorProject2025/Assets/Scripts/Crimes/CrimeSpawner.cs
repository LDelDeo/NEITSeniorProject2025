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
        public GameObject prefab;
        public GameObject[] locations;
    }

    private readonly List<CrimeOption> candidates = new List<CrimeOption>();

    void Start()
    {
        tierOneTimer = tierOneInterval;
        tierTwoTimer = tierTwoInterval;
        tierThreeTimer = tierThreeInterval;

        // Start the game with a tier 1 crime (no sound for the first one)
        TrySpawnCrime(1, playSound: false);
    }

    void Update()
    {
        if (Tick(ref tierOneTimer, tierOneInterval)) spawnCrime(1);
        if (Tick(ref tierTwoTimer, tierTwoInterval)) spawnCrime(2);
        if (Tick(ref tierThreeTimer, tierThreeInterval)) spawnCrime(3);
    }

    private static bool Tick(ref float timer, float interval)
    {
        timer -= Time.deltaTime;
        if (timer > 0f)
            return false;

        timer = interval;
        return true;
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
                AddIfAvailable(illegalParkedCarPrefab, illegalParkedCarLocations, "crimeOne", 1);
                AddIfAvailable(graffitiPrefab, graffitiLocations, "crimeTwo", 2);
                break;

            case 2:
                AddIfAvailable(vandalismPrefab, vandalismLocations, "crimeSeven", 3);
                AddIfAvailable(streetFightPrefab, streetFightLocations, "crimeThree", 4);
                AddIfAvailable(drugDealPrefab, drugDealLocations, "crimeFour", 5);
                break;

            case 3:
                AddIfAvailable(armedRobberyPrefab, armedRobberyLocations, "crimeFive", 6);
                AddIfAvailable(bombPlantPrefab, bombPlantLocations, "crimeSix", 7);
                break;
        }

        if (candidates.Count == 0)
            return;

        CrimeOption chosen = candidates[Random.Range(0, candidates.Count)];
        Instantiate(chosen.prefab, GetRandomPos(chosen.locations), Quaternion.identity);

        if (playSound && crimeSpawnerAudioSource != null)
            crimeSpawnerAudioSource.PlayOneShot(spawnCrimeSound, 1.5f);
    }

    // A crime can spawn if the player is a high enough level and it isn't already running
    private void AddIfAvailable(GameObject prefab, GameObject[] locations, string crimeTag, int requiredLevel)
    {
        if (prefab == null || locations == null || locations.Length == 0)
            return;

        if (playerData.level < requiredLevel || isCrimeActive(crimeTag))
            return;

        candidates.Add(new CrimeOption { prefab = prefab, locations = locations });
    }

    private Vector3 GetRandomPos(GameObject[] locations)
    {
        return locations[Random.Range(0, locations.Length)].transform.position;
    }
}
