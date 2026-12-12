using UnityEngine;
using UnityEngine.AI;

public class NPCWaypoints : MonoBehaviour
{
    [Header("Waypoints")]
    public GameObject[] waypoints;
    private int currentWaypointIndex = 0;
    /// <summary>The waypoint to head for first (extra walkers start partway along the route).</summary>
    [HideInInspector] public int startIndex;
    private NavMeshAgent agent;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = true;
        if (waypoints.Length > 0)
            currentWaypointIndex = ((startIndex % waypoints.Length) + waypoints.Length) % waypoints.Length;

        if (waypoints.Length > 0 && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.SetDestination(waypoints[currentWaypointIndex].transform.position);
        }
    }

    void Update()
    {
        if (waypoints.Length == 0) return;
        // The agent can be off the NavMesh or switched off (knocked down, ragdolled, moved by the
        // co-op host, or spawned just off the mesh): asking for its distance then throws every frame
        if (agent == null || !agent.isActiveAndEnabled) return;
        if (!agent.isOnNavMesh)
        {
            TrySnapToNavMesh();
            return;
        }

        if (!agent.pathPending && agent.remainingDistance < 0.5f)
        {
            currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Length;
            agent.SetDestination(waypoints[currentWaypointIndex].transform.position);
        }

        Vector3 direction = agent.velocity.normalized;
        if (direction != Vector3.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation * Quaternion.Euler(0, -100f, 0), Time.deltaTime * 5f);
        }
    }

    // Now and then, put a pedestrian that ended up just off the NavMesh back onto it and on its route
    private float nextSnap;

    private void TrySnapToNavMesh()
    {
        if (Time.time < nextSnap)
            return;
        nextSnap = Time.time + 1f;
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas) && agent.Warp(hit.position))
            agent.SetDestination(waypoints[currentWaypointIndex].transform.position);
    }
}
