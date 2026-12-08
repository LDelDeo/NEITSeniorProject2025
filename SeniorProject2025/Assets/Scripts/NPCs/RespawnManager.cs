using UnityEngine;

public class RespawnManager : MonoBehaviour
{
    public GameObject prefabToRespawn;  
    public Transform respawnLocation;   
    private GameObject currentInstance;
    private bool isRespawning = false;
    private bool hasSpawned;

    void Start()
    {
        SpawnObject();
    }

    void Update()
    {
        if (currentInstance == null && !isRespawning)
        {
            isRespawning = true;
            Invoke(nameof(SpawnObject), 30f); // a while after it's gone, then out of sight
        }
    }

    void SpawnObject()
    {
        // After the first one, only bring it back while no player can see the spot
        if (hasSpawned && !SpawnVisibility.IsHidden(respawnLocation.position, 2f, 1.5f))
        {
            Invoke(nameof(SpawnObject), 2f);
            return;
        }
        hasSpawned = true;
        isRespawning = false;
        currentInstance = Instantiate(prefabToRespawn, respawnLocation.position, respawnLocation.rotation);
    }
}

