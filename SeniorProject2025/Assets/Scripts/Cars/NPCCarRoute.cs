using UnityEngine;
using System.Collections;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class NPCCarRoute : MonoBehaviour
{
    [Header("Movement Settings")]
    public float moveSpeed = 3f;
    public float rotationSpeed = 5f;
    public float arrivalThreshold = 0.3f;
    public bool hasToBeRotated = false;

    [Header("Pull Over Settings")]
    public float pullOverDistance = 2f;
    public float pullOverSpeed = 2f;
    public float pullOverTurnAngle = 15f;

    [Header("Turn Slowdown")]
    public float turnSlowdownAngleThreshold = 30f;
    public float slowTurnSpeedMultiplier = 0.4f;

    [Header("Random Materials")]
    public List<Material> possibleMaterials = new List<Material>();
    public GameObject carPrefab;

    [Header("Script Grabs")]
    public EnterCarScript enterCarScript;
    private NPCCarSpawner npcCarSpawner;

    [Header("Audio")]
    public AudioSource crashSFX;

    [Header("Particles")]
    public ParticleSystem smoke;
    public Transform smokePosition;

    public WaypointNode currentNode;
    private WaypointNode previousNode;
    private WaypointNode spawnNode;
    private bool isPulledOver = false;
    private bool isPullingOver = false;
    private bool hasCrashed = false;
    private Vector3 pullOverTarget;
    private Quaternion pullOverRotation;

    private Rigidbody rb;

    [Header("Spawning")]
    [Tooltip("A spawn point is skipped if another car is within this distance of it")]
    public float spawnClearance = 6f;

    private static readonly Collider[] overlapBuffer = new Collider[32];

    /// <summary>Set by the spawner for replacement cars: only spawn where no player is looking.</summary>
    public static bool SpawnOutOfSight;
    /// <summary>The last car couldn't find a spot (the spawner tries again later).</summary>
    public static bool LastSpawnFailed;

    /// <summary>Every driving NPC car (the host sends these to teammates).</summary>
    public static readonly List<NPCCarRoute> All = new List<NPCCarRoute>();

    /// <summary>Which of <see cref="possibleMaterials"/> it's painted (-1: its own paint).</summary>
    public int PaintIndex { get; private set; } = -1;

    void Awake()
    {
        // Online, teammates get the host's traffic (AmbientSync) instead of their own
        if (CrimeNet.IsClient)
        {
            LastSpawnFailed = false;
            Destroy(gameObject);
            return;
        }
        All.Add(this);
        rb = GetComponent<Rigidbody>();

        // Pick the spawn point here (Awake runs inside Instantiate) so the car is never left sitting at the
        // prefab position with all the other new cars, where they would collide before Start
        LastSpawnFailed = false;
        if (!PlaceOnFreeNode())
        {
            if (!SpawnOutOfSight)
                Debug.LogWarning("No free WaypointNode to spawn an NPC car on.");
            LastSpawnFailed = true;
            Destroy(gameObject);
        }
    }

    private bool PlaceOnFreeNode()
    {
        WaypointNode[] allNodes = FindObjectsByType<WaypointNode>(FindObjectsSortMode.None);
        List<WaypointNode> availableNodes = new List<WaypointNode>();
        foreach (WaypointNode node in allNodes)
        {
            if (!node.isOccupied && !IsCarNear(node.transform.position)
                && (!SpawnOutOfSight || SpawnVisibility.IsHidden(node.transform.position, 2f, 5f)))
                availableNodes.Add(node);
        }

        if (availableNodes.Count == 0)
            return false;

        currentNode = availableNodes[Random.Range(0, availableNodes.Count)];
        currentNode.isOccupied = true;
        spawnNode = currentNode;
        transform.position = currentNode.transform.position;
        rb.position = transform.position;
        return true;
    }

    // Is a car (NPC traffic, wreck, police car or the player's car) already parked or driving at this spot?
    private bool IsCarNear(Vector3 position)
    {
        int count = Physics.OverlapSphereNonAlloc(position, spawnClearance, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Rigidbody other = overlapBuffer[i].attachedRigidbody;
            if (other == null || other == rb)
                continue;

            if (other.GetComponent<NPCCarRoute>() != null || other.GetComponent<CarController>() != null ||
                other.CompareTag("NPCCar") || other.CompareTag("Cop"))
                return true;
        }
        return false;
    }

    void Start()
    {
        if (currentNode == null)
            return;
    
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        if (npcCarSpawner == null)
            npcCarSpawner = FindFirstObjectByType<NPCCarSpawner>();

        if (possibleMaterials.Count > 0)
        {
            // One paint for the whole car, so teammates can be sent the same one
            PaintIndex = Random.Range(0, possibleMaterials.Count);
            foreach (MeshRenderer meshRenderer in GetComponentsInChildren<MeshRenderer>())
                meshRenderer.material = possibleMaterials[PaintIndex];
        }

        if (enterCarScript == null)
            enterCarScript = LocalPlayer.Car;

        PickNextNode();
    }

    private void OnDestroy()
    {
        All.Remove(this);
        // Free the spawn point so a replacement car can use it (the overlap check above still
        // stops it from spawning on a car that is currently there)
        if (spawnNode != null)
            spawnNode.isOccupied = false;
    }

     void FixedUpdate()
    {
        if (currentNode == null || isPulledOver || hasCrashed) return;

        if (isPullingOver)
        {
            Vector3 newPos = Vector3.MoveTowards(rb.position, pullOverTarget, pullOverSpeed * Time.fixedDeltaTime);
            Quaternion newRot = Quaternion.Slerp(rb.rotation, pullOverRotation, rotationSpeed * Time.fixedDeltaTime);

            rb.MovePosition(newPos);
            rb.MoveRotation(newRot);

            if (Vector3.Distance(rb.position, pullOverTarget) < 0.1f)
            {
                isPullingOver = false;
                isPulledOver = true;
            }
            return;
        }

        Vector3 targetPos = currentNode.transform.position;
        targetPos.y = rb.position.y;

        Vector3 direction = (targetPos - rb.position).normalized;
        Vector3 flatForward = transform.forward; flatForward.y = 0f;
        float angleToTarget = Vector3.Angle(flatForward, direction);

        // Slow down for corners
        float adjustedSpeed = moveSpeed;
        if (angleToTarget > 70f)
            adjustedSpeed = moveSpeed * 0.3f;
        else if (angleToTarget > 30f)
            adjustedSpeed = moveSpeed * 0.5f;

        Vector3 move = rb.position + transform.forward * adjustedSpeed * Time.fixedDeltaTime;
        rb.MovePosition(move);

        if (direction.sqrMagnitude > 0.001f)
        {
            // Follow the road's slope (hills, ramps): tilt the heading onto the ground under the car.
            // On flat ground this is the same as before.
            Vector3 groundNormal = GroundNormal();
            Vector3 heading = Vector3.ProjectOnPlane(direction, groundNormal);
            if (heading.sqrMagnitude < 0.0001f) heading = direction;
            Quaternion targetRotation = Quaternion.LookRotation(heading.normalized, groundNormal);
            if (hasToBeRotated)
                targetRotation *= Quaternion.Euler(0, 90f, 0);

            Quaternion smoothedRotation = Quaternion.RotateTowards(rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime * 100f);
            rb.MoveRotation(smoothedRotation);
        }

        Unstick(direction);

        Vector3 flatPos = rb.position; flatPos.y = 0;
        Vector3 flatTarget = targetPos; flatTarget.y = 0;

        if (Vector3.Distance(flatPos, flatTarget) <= arrivalThreshold)
            PickNextNode();
    }


    // A car that should be driving but hasn't got anywhere for a while (its nose caught where a
    // sloped road meets a flat one, on the DelDedria bank) is lifted a little and pushed on; after
    // longer it is put back on the road at the waypoint it was heading for.
    private Vector3 stuckFrom;
    private float stuckFor;

    private void Unstick(Vector3 direction)
    {
        if (moveSpeed < 0.5f)
        {
            stuckFor = 0f;
            return;
        }
        if ((rb.position - stuckFrom).sqrMagnitude > 1f)
        {
            stuckFrom = rb.position;
            stuckFor = 0f;
            return;
        }
        stuckFor += Time.fixedDeltaTime;
        if (stuckFor > 8f && currentNode != null && SpawnVisibility.IsHidden(currentNode.transform.position, 2f, 5f, transform))
        {
            rb.position = currentNode.transform.position + Vector3.up * 0.5f;
            if (direction.sqrMagnitude > 0.001f) rb.rotation = Quaternion.LookRotation(direction) * (hasToBeRotated ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity);
            rb.linearVelocity = Vector3.zero;
            stuckFrom = rb.position;
            stuckFor = 0f;
        }
        else if (stuckFor > 2.5f && Mathf.Repeat(stuckFor, 1f) < Time.fixedDeltaTime)
        {
            rb.position += Vector3.up * 0.35f + direction * 0.6f; // over the lip
            rb.linearVelocity = Vector3.zero;
        }
    }

    // Steepest road the traffic will tilt onto; anything steeper is treated as a wall/kerb
    private const float MaxDriveSlope = 35f;
    private static readonly RaycastHit[] groundHits = new RaycastHit[8];

    /// <summary>Up direction of the road under the car (Vector3.up when flat or nothing is found).</summary>
    private Vector3 GroundNormal()
    {
        Vector3 origin = rb.position + Vector3.up * 2f;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 5f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Vector3 normal = Vector3.up;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.rigidbody == rb || hit.collider.transform.IsChildOf(transform))
                continue;
            if (hit.distance < best)
            {
                best = hit.distance;
                normal = hit.normal;
            }
        }
        return Vector3.Angle(normal, Vector3.up) <= MaxDriveSlope ? normal : Vector3.up;
    }

    private IEnumerator RespawnAfterCrash(float delay)
    {
        yield return new WaitForSeconds(delay);

        // The wreck stays until nobody's looking at it, then quietly goes
        var check = new WaitForSeconds(1f);
        while (!SpawnVisibility.IsHidden(transform.position, 2f, 5f, transform))
            yield return check;

        // Replace it so traffic doesn't slowly disappear over a long session (out of sight too)
        if (npcCarSpawner != null)
            npcCarSpawner.SpawnOneMoreCar();

        Destroy(gameObject);
    }

    void PickNextNode()
    {
        if (currentNode.neighbors == null || currentNode.neighbors.Length == 0)
        {
            Debug.LogWarning("Current node has no neighbors.");
            return;
        }

        WaypointNode nextNode;
        do
        {
            nextNode = currentNode.neighbors[Random.Range(0, currentNode.neighbors.Length)];
        } while (nextNode == previousNode && currentNode.neighbors.Length > 1);

        previousNode = currentNode;
        currentNode = nextNode;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Cop") && !isPulledOver && !isPullingOver && enterCarScript.isInCar && enterCarScript.areLightsOn)
        {
            Vector3 rightOffset = transform.right * pullOverDistance;
            pullOverTarget = transform.position + rightOffset;
            pullOverTarget.y = transform.position.y;

            pullOverRotation = transform.rotation * Quaternion.Euler(0, pullOverTurnAngle, 0);

            isPullingOver = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Cop"))
        {
            isPulledOver = false;
            isPullingOver = false;
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        // Only crash once (the old code could stack several respawn timers)
        if (hasCrashed)
            return;

        if (!collision.gameObject.CompareTag("NPCCar") && !collision.gameObject.CompareTag("Cop"))
            return;

        moveSpeed = 0;
        hasCrashed = true;

        if (crashSFX != null)
            crashSFX.Play();

        if (smoke != null && smokePosition != null)
            Instantiate(smoke, smokePosition.position, Quaternion.Euler(-90f, 0f, 0f), transform);

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;

        StartCoroutine(RespawnAfterCrash(15f));
    }


}
