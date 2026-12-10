using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared crimes for online co-op (Phase 3).
///
/// - The host decides when and where crimes spawn (its CrimeSpawner runs as usual). Each spawn gets
///   an id and is sent to everyone, and every machine builds the same crime at the same spot.
///   Clients' own CrimeSpawners don't spawn anything.
/// - When a crime ends on any machine (cleared, failed, bomb went off), it ends for the whole team.
///   Whoever cleared it gets the reward as usual. Teammates are paid too, but only if they helped
///   (hit one of that crime's enemies). Each player is paid at most once per crime.
/// - The fighting enemies in a crime are run by the host (see <see cref="EnemySync"/>).
///
/// Messages go through each player's own <see cref="NetworkPlayer"/> (see NetworkPlayer.World.cs).
/// </summary>
public static class CrimeNet
{
    public static bool Online => MultiplayerSession.IsOnline;
    public static bool IsHost => MultiplayerSession.IsHost;
    public static bool IsClient => Online && !IsHost;

    private static int nextId = 1;
    private static readonly Dictionary<int, CrimeInstance> active = new Dictionary<int, CrimeInstance>();
    private static readonly HashSet<int> ended = new HashSet<int>();
    private static readonly List<(int id, string prefab, int location)> pending = new List<(int, string, int)>();

    public static bool TryGet(int id, out CrimeInstance crime) => active.TryGetValue(id, out crime) && crime != null;

    /// <summary>The highest level of anyone in the room (it decides which crimes can spawn).</summary>
    public static int HighestLevel(int ownLevel)
    {
        int best = ownLevel;
        foreach (NetworkPlayer p in NetworkPlayer.All)
            if (p != null && p.IsSpawned)
                best = Mathf.Max(best, p.Level.Value);
        return best;
    }

    private static int LocalLevel => LocalPlayer.Data != null ? LocalPlayer.Data.level : 1;

    /// <summary>Online: true if you're below the level this crime needs (no pay for it yet).</summary>
    public static bool IsUnderLevel(GameObject crimeObject, out int needed)
    {
        needed = 1;
        if (!Online || crimeObject == null)
            return false;
        CrimeInstance crime = crimeObject.GetComponentInParent<CrimeInstance>();
        if (crime == null)
            return false;
        needed = CrimeSpawner.RequiredLevel(crime.PrefabName);
        return LocalLevel < needed;
    }

    /// <summary>Forget everything (left the session).</summary>
    public static void Reset()
    {
        nextId = 1;
        active.Clear();
        ended.Clear();
        pending.Clear();
    }

    // ---------------------------------------------------------------- Spawning

    /// <summary>Host: a crime was just spawned. Gives it an id and tells everyone.</summary>
    public static void HostSpawned(GameObject crime, string prefabName, int location)
    {
        if (!IsHost || crime == null)
            return;

        int id = nextId++;
        Attach(crime, id, prefabName, location);
        if (NetworkPlayer.Local != null)
            NetworkPlayer.Local.CrimeSpawnedRpc(id, prefabName, location);
    }

    /// <summary>Client: the host spawned a crime.</summary>
    public static void OnCrimeSpawned(int id, string prefabName, int location)
    {
        if (!IsClient || active.ContainsKey(id) || ended.Contains(id))
            return;

        CrimeSpawner spawner = CrimeSpawner.Instance;
        if (spawner == null)
        {
            // Not in the city right now; build it when we get there
            if (!pending.Exists(p => p.id == id))
                pending.Add((id, prefabName, location));
            return;
        }
        Build(spawner, id, prefabName, location);
    }

    /// <summary>Client's CrimeSpawner has started: build what was missed and ask the host for the rest.</summary>
    public static void ClientCityReady(CrimeSpawner spawner)
    {
        if (!IsClient)
            return;

        foreach (var p in pending.ToArray())
            if (!active.ContainsKey(p.id) && !ended.Contains(p.id))
                Build(spawner, p.id, p.prefab, p.location);
        pending.Clear();

        if (NetworkPlayer.Local != null)
            NetworkPlayer.Local.RequestCrimesRpc();
    }

    /// <summary>Host: a client wants the list of running crimes (sent to all clients; they skip known ones).</summary>
    public static void HostSendAll()
    {
        if (!IsHost || NetworkPlayer.Local == null)
            return;
        foreach (var pair in active)
        {
            CrimeInstance crime = pair.Value;
            if (crime == null)
                continue;
            NetworkPlayer.Local.CrimeSpawnedRpc(pair.Key, crime.PrefabName, crime.Location);

            // Someone joining late shouldn't see enemies that are already down standing around
            foreach (EnemySync enemy in crime.Enemies)
                if (enemy != null && enemy.IsDead)
                    NetworkPlayer.Local.EnemyDiedRpc(pair.Key, enemy.Index, !crime.FoughtCorrectly());
        }
    }

    private static void Build(CrimeSpawner spawner, int id, string prefabName, int location)
    {
        GameObject crime = spawner.SpawnFromNetwork(prefabName, location);
        if (crime != null)
            Attach(crime, id, prefabName, location);
    }

    private static void Attach(GameObject crime, int id, string prefabName, int location)
    {
        CrimeModifier.Roll(crime, prefabName, CrimeSpawner.TierOf(prefabName), id * 7919 + location); // same twist for everyone
        CrimeInstance instance = crime.AddComponent<CrimeInstance>();
        instance.Init(id, prefabName, location);
        active[id] = instance;
        EnemySync.SetUp(instance);
    }

    // ---------------------------------------------------------------- Ending

    /// <summary>This machine's copy of a crime ended by itself (cleared, failed...). Tell the team.</summary>
    public static void LocallyEnded(CrimeInstance crime)
    {
        active.Remove(crime.Id);
        if (!ended.Add(crime.Id))
            return;

        bool paid = CrimeCompletion.TryGetRecentStop(out CrimeCompletion.Stop stop);
        Debug.Log("[CrimeNet] crime " + crime.Id + " ended here (paid " + paid + "), telling the team: " + (NetworkPlayer.Local != null));
        if (NetworkPlayer.Local != null)
            NetworkPlayer.Local.CrimeEndedRpc(crime.Id, paid, stop.xp, stop.credits, stop.incorrect, stop.tier);
    }

    /// <summary>A crime that ends itself on every machine (the pursuit): forget it without messages.</summary>
    public static void Forget(int id)
    {
        active.Remove(id);
        ended.Add(id);
        pending.RemoveAll(p => p.id == id);
    }

    /// <summary>A teammate's copy of a crime ended: end ours and pay us too.</summary>
    public static void OnCrimeEnded(int id, bool paid, int xp, int credits, bool incorrect, int tier)
    {
        Debug.Log("[CrimeNet] teammate ended crime " + id + " (paid " + paid + "), have it: " + active.ContainsKey(id));
        pending.RemoveAll(p => p.id == id);
        if (!ended.Add(id))
            return; // already ended (and paid) here

        // Rogue cops: you only get paid if you helped (hit one of its enemies)
        bool helped = false;
        Vector3? scene = null;
        if (active.TryGetValue(id, out CrimeInstance crime) && crime != null)
        {
            helped = crime.LocalHelped;
            scene = crime.transform.position;
            crime.RemoveQuietly();
        }
        active.Remove(id);

        if (!helped)
            return; // didn't help: the crime just quietly ends here

        // Helped, but it's a crime a higher-level teammate unlocked
        int needed = CrimeSpawner.RequiredLevel(crime.PrefabName);
        if (paid && LocalLevel < needed)
        {
            MultiplayerToast.Show("You need level " + needed + " to get paid for this crime");
            return;
        }

        if (paid)
        {
            // In a shop or casino game: show the reward screen when you come back out
            OnlineOverlay.WhenClosed(() =>
            {
                CrimeCompletion completion = Object.FindFirstObjectByType<CrimeCompletion>();
                CashBags.NextDropPoint = scene; // your cut drops at the crime
                if (completion != null && LocalPlayer.Transform != null)
                    completion.CrimeStopped(xp, credits, incorrect, tier, null, false);
                CrimeCompletion.TryGetRecentStop(out _); // that payout was ours, not a crime ending here
            });
        }
    }

    // ---------------------------------------------------------------- Engaging

    /// <summary>Client walked into a crime: the host makes that crime's enemies hostile.</summary>
    public static void OnEngage(int id)
    {
        if (IsHost && TryGet(id, out CrimeInstance crime))
            crime.EngageEnemies();
    }
}
