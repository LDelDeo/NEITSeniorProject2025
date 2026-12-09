using UnityEngine;

/// <summary>
/// Who an enemy goes after. Offline that's always you. Online the host runs the enemies, and they
/// go after the nearest player who's on foot and alive: the host or any teammate.
/// Damage to a teammate is sent to that teammate's machine.
/// </summary>
public static class EnemyTargets
{
    // A new target has to be this much closer before an enemy switches, so it doesn't flip-flop
    private const float SwitchMargin = 2f;
    // Teammates' body objects stand at their feet; aim at their chest
    private const float ChestHeight = 1.2f;

    /// <summary>The player this enemy should go after right now.</summary>
    public static GameObject Pick(Vector3 from, GameObject current)
    {
        if (!MultiplayerSession.IsOnline)
            return current != null ? current : LocalPlayer.GameObject;

        GameObject best = null;
        float bestDistance = float.MaxValue;
        float currentDistance = float.MaxValue;

        GameObject local = LocalPlayer.GameObject;
        PlayerStats stats = LocalPlayer.Stats;
        if (local != null && (stats == null || !stats.isRespawning) && !LocalPlayer.IsInCar && !OnlineOverlay.IsOpen)
            Consider(local, from, current, ref best, ref bestDistance, ref currentDistance);

        foreach (NetworkPlayer p in NetworkPlayer.All)
        {
            if (p == null || p.IsOwner || !p.InCity.Value || p.InCar.Value || p.IsDead.Value || p.InShop.Value)
                continue;
            Consider(p.gameObject, from, current, ref best, ref bestDistance, ref currentDistance);
        }

        if (best == null)
            return current != null ? current : local;
        if (currentDistance <= bestDistance + SwitchMargin)
            return current;
        return best;
    }

    private static void Consider(GameObject candidate, Vector3 from, GameObject current,
        ref GameObject best, ref float bestDistance, ref float currentDistance)
    {
        float d = (candidate.transform.position - from).sqrMagnitude;
        d = Mathf.Sqrt(d);
        if (candidate == current)
            currentDistance = d;
        if (d < bestDistance)
        {
            bestDistance = d;
            best = candidate;
        }
    }

    /// <summary>The teammate this collider belongs to, if it's one of the other players' bodies.</summary>
    public static GameObject RemotePlayerOf(Collider col)
    {
        if (col == null || !MultiplayerSession.IsOnline)
            return null;
        NetworkPlayer p = col.GetComponentInParent<NetworkPlayer>();
        return p != null && !p.IsOwner ? p.gameObject : null;
    }

    /// <summary>Where to aim at this target.</summary>
    public static Vector3 AimPoint(GameObject target)
    {
        if (target == null)
            return Vector3.zero;
        NetworkPlayer p = target.GetComponent<NetworkPlayer>();
        return p != null ? target.transform.position + Vector3.up * ChestHeight : target.transform.position;
    }

    /// <summary>Hurts the target: a teammate on their own machine, otherwise you.</summary>
    /// <param name="from">Where the attacker is, for the red damage arc on the victim's screen.</param>
    public static void Damage(GameObject target, float damage, PlayerHealth local, Vector3 from)
    {
        NetworkPlayer p = target != null ? target.GetComponent<NetworkPlayer>() : null;
        if (p != null && !p.IsOwner)
        {
            if (p.Combat != null)
                p.Combat.TakeEnemyDamageRpc(damage, from);
            return;
        }
        if (local != null)
        {
            Juice.DamageFrom(from);
            local.TakeDamage(damage);
        }
    }
}
