using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Squad play: pings (middle-click marks something for everyone) and reviving a downed teammate.
/// </summary>
public partial class NetworkPlayer
{
    /// <summary>Down but not out: a teammate can pick this player up before they bleed out.</summary>
    public readonly NetworkVariable<bool> Downed = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // A ping from this player, to everyone else
    [Rpc(SendTo.NotMe)]
    public void PingRpc(int slot, Vector3 position, string label, int kind)
    {
        Pings.Receive(slot, position, label, kind, PoliceBots.PlayerName(this));
    }

    // The thing they pinged moved (an enemy, a car)
    [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable)]
    public void PingMoveRpc(int slot, Vector3 position)
    {
        Pings.ReceiveMove(slot, position);
    }

    // A teammate is holding E over this (downed) player: how far along they are
    [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable)]
    public void ReviveProgressRpc(float progress, string by)
    {
        Revive.OnProgress(progress, by);
    }

    // A teammate finished picking this player up
    [Rpc(SendTo.Owner)]
    public void ReviveRpc(string by)
    {
        Revive.OnRevived(by);
    }
}
