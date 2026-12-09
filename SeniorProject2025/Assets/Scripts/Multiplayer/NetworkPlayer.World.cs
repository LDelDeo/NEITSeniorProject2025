using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Shared crimes and enemies (Phase 3): the network messages. They go through each player's own
/// NetworkPlayer; the real work is in <see cref="CrimeNet"/> and <see cref="EnemySync"/>.
/// </summary>
public partial class NetworkPlayer
{
    // Host -> clients: the host is closing the room on purpose
    [Rpc(SendTo.NotServer)]
    public void HostLeavingRpc()
    {
        MultiplayerSession.HostEndedGame = true;
    }

    // Host -> clients: a crime spawned (or the list of running crimes, one message each)
    [Rpc(SendTo.NotServer)]
    public void CrimeSpawnedRpc(int id, string prefabName, int location)
    {
        CrimeNet.OnCrimeSpawned(id, prefabName, location);
    }

    // Client -> host: "I just reached the city, what's running?"
    [Rpc(SendTo.Server)]
    public void RequestCrimesRpc()
    {
        CrimeNet.HostSendAll();
        CashBags.HostSendAll(); // and any crime cash still lying around
        CityEvents.HostSendCurrent(); // and any city event that's on
    }

    // Host -> clients: where the pursuit's getaway car is (10 times a second while it flees)
    [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
    public void PursuitMoveRpc(int id, Vector3 position, float yaw, float pressure)
    {
        PursuitCrime.OnMove(id, position, yaw, pressure);
    }

    // Host -> clients: the getaway car took off, was busted or escaped
    [Rpc(SendTo.NotServer)]
    public void PursuitStateRpc(int id, int state)
    {
        PursuitCrime.OnState(id, state);
    }

    // Client -> host: I rammed the getaway car
    [Rpc(SendTo.Server)]
    public void PursuitRamRpc(int id)
    {
        PursuitCrime.OnRam(id);
    }

    // Host -> clients: a city event started or ended
    [Rpc(SendTo.NotServer)]
    public void CityEventRpc(int kind, float secondsLeft)
    {
        CityEvents.Set((CityEvents.Kind)kind, secondsLeft, broadcast: false);
    }

    // Anyone -> everyone else: a crime ended here (and whether it paid out)
    [Rpc(SendTo.NotMe)]
    public void CrimeEndedRpc(int id, bool paid, int xp, int credits, bool incorrect, int tier)
    {
        CrimeNet.OnCrimeEnded(id, paid, xp, credits, incorrect, tier);
    }

    // Client -> host: walked into a crime, turn its enemies on
    [Rpc(SendTo.Server)]
    public void CrimeEngageRpc(int id)
    {
        CrimeNet.OnEngage(id);
    }

    // Client -> host: hit a shared enemy
    [Rpc(SendTo.Server)]
    public void EnemyHitRpc(int crimeId, int index, bool baton, float damage, RpcParams rpcParams = default)
    {
        EnemySync.OnHit(crimeId, index, baton, damage, rpcParams.Receive.SenderClientId);
    }

    // Host -> clients: an enemy was hit (blood and a hurt sound on everyone's copy)
    [Rpc(SendTo.NotServer)]
    public void EnemyHurtRpc(int crimeId, int index)
    {
        EnemySync.OnHurt(crimeId, index);
    }

    // Host -> clients, 10 times a second: where the enemies are and what they're doing
    [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
    public void EnemyStatesRpc(int[] crimeIds, byte[] indices, Vector3[] positions, float[] yaws, int[] states, bool[] hostile)
    {
        EnemySync.OnStates(crimeIds, indices, positions, yaws, states, hostile);
    }

    // Host -> clients: an enemy died
    [Rpc(SendTo.NotServer)]
    public void EnemyDiedRpc(int crimeId, int index, bool crimeFailed)
    {
        EnemySync.OnDied(crimeId, index, crimeFailed);
    }

    // Host -> clients: an enemy fired
    [Rpc(SendTo.NotServer)]
    public void EnemyShotRpc(int crimeId, int index, Vector3 origin, Vector3 velocity)
    {
        EnemySync.OnShot(crimeId, index, origin, velocity);
    }
}
