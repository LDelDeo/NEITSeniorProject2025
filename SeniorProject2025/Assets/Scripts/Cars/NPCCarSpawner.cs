using UnityEngine;

public class NPCCarSpawner : MonoBehaviour
{
    [Header("Car Prefabs")]
    public GameObject[] carPrefabs;

    [Header("Spawn Amounts (match order of prefabs)")]
    public int[] amountToSpawn;

    void Start()
    {
        SpawnCars();
    }

    void SpawnCars()
    {
        for (int i = 0; i < carPrefabs.Length; i++)
        {
            if (i >= amountToSpawn.Length || carPrefabs[i] == null)
                continue;

            for (int j = 0; j < amountToSpawn[i]; j++)
            {
                Instantiate(carPrefabs[i]);
            }
        }
    }

    /// <summary>A replacement car (after a crash): appears on a free road spot that no player can see.</summary>
    public void SpawnOneMoreCar()
    {
        if (carPrefabs.Length == 0) return;
        StartCoroutine(SpawnOutOfSight());
    }

    private System.Collections.IEnumerator SpawnOutOfSight()
    {
        var retry = new WaitForSeconds(3f);
        for (int attempt = 0; attempt < 100; attempt++)
        {
            GameObject randomCar = carPrefabs[Random.Range(0, carPrefabs.Length)];
            NPCCarRoute.SpawnOutOfSight = true;
            Instantiate(randomCar);
            NPCCarRoute.SpawnOutOfSight = false;
            if (!NPCCarRoute.LastSpawnFailed)
                yield break;
            yield return retry; // every free spot is in view right now
        }
    }

}
