using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Shared helpers for the enemy scripts
public static class EnemyUtils
{
    public static void PlayRandom(AudioSource source, AudioClip[] clips)
    {
        if (source != null && clips != null && clips.Length > 0)
            source.PlayOneShot(clips[Random.Range(0, clips.Length)], 1.0f);
    }

    // Plays a random clip as the source's main clip (so a newer hit sound replaces an older one)
    public static void PlayRandomReplacing(AudioSource source, AudioClip[] clips)
    {
        if (source == null || clips == null || clips.Length == 0)
            return;

        source.clip = clips[Random.Range(0, clips.Length)];
        source.Play();
    }

    public static void FaceTowards(Transform self, Vector3 target, float turnSpeed, float yawOffset = 0f)
    {
        Vector3 lookDir = target - self.position;
        lookDir.y = 0f;
        if (lookDir == Vector3.zero)
            return;

        Quaternion rotation = Quaternion.LookRotation(lookDir) * Quaternion.Euler(0f, yawOffset, 0f);
        self.rotation = Quaternion.Slerp(self.rotation, rotation, Time.deltaTime * turnSpeed);
    }

    public static GameObject SpawnAlertIcon(GameObject prefab, Transform owner)
    {
        if (prefab == null)
            return null;

        GameObject icon = Object.Instantiate(prefab, owner.position + Vector3.up * 4f, Quaternion.identity);
        icon.transform.SetParent(owner);
        return icon;
    }

    /// <summary>
    /// Pushes the enemy away from the player. Moves through the NavMeshAgent when possible so
    /// knockback can't shove enemies through walls or off the navmesh.
    /// </summary>
    public static IEnumerator Knockback(Transform self, NavMeshAgent agent, Vector3 awayFrom, float force, float duration)
    {
        bool useAgent = agent != null && agent.enabled && agent.isOnNavMesh;
        if (useAgent)
            agent.isStopped = true;

        Vector3 dir = self.position - awayFrom;
        dir.y = 0f;
        dir.Normalize();

        float timer = 0f;
        while (timer < duration)
        {
            Vector3 step = dir * force * Time.deltaTime;
            if (useAgent && agent != null && agent.enabled && agent.isOnNavMesh)
                agent.Move(step);
            else
                self.position += step;

            timer += Time.deltaTime;
            yield return null;
        }

        if (useAgent && agent != null && agent.enabled && agent.isOnNavMesh)
            agent.isStopped = false;
    }

    private static readonly RaycastHit[] sightHits = new RaycastHit[16];

    /// <summary>
    /// True if nothing solid (a wall, a building, a car) is between this enemy and the target.
    /// Other enemies and bodies don't block.
    /// </summary>
    public static bool CanSee(Transform self, Vector3 from, GameObject target, Vector3 to)
    {
        if (target == null)
            return false;
        Vector3 d = to - from;
        float length = d.magnitude;
        if (length < 0.01f)
            return true;
        int n = Physics.RaycastNonAlloc(from, d / length, sightHits, length, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (Blocks(sightHits[i].collider, self, target.transform))
                return false;
        return true;
    }

    /// <summary>Is this collider something a bullet stops at? (Not the shooter, a player, an enemy or a body.)</summary>
    public static bool Blocks(Collider c, Transform shooter, Transform target = null)
    {
        if (c == null || c.isTrigger)
            return false;
        Transform t = c.transform;
        if (shooter != null && t.IsChildOf(shooter))
            return false;
        if (target != null && t.IsChildOf(target))
            return false;
        if (c.CompareTag("Player") || EnemyTargets.RemotePlayerOf(c) != null)
            return false;
        int layer = c.gameObject.layer;
        if (layer == EnemyLayer || layer == DeadLayer)
            return false;
        if (c.attachedRigidbody != null && c.attachedRigidbody.GetComponent<BulletProjectile>() != null)
            return false;
        return true;
    }

    private static readonly int EnemyLayer = LayerMask.NameToLayer("Enemy");
    private static readonly int DeadLayer = LayerMask.NameToLayer("DeadNpc");
}
