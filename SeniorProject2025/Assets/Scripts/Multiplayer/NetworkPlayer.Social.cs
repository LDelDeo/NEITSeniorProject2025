using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Network messages for the "every cop for themselves" extras: crime cash dropped on the ground
/// (<see cref="CashBags"/>), coin-flip bets (<see cref="CoinFlip"/>) and text chat (<see cref="ChatBox"/>).
/// </summary>
public partial class NetworkPlayer
{
    public static NetworkPlayer ByClientId(ulong id)
    {
        foreach (NetworkPlayer p in All)
            if (p != null && p.OwnerClientId == id)
                return p;
        return null;
    }

    // ---------------------------------------------------------------- Cash on the ground

    // Owner -> host: "my cut of a crime, put it on the ground here"
    [Rpc(SendTo.Server)]
    public void DropCashRpc(Vector3 position, int amount, RpcParams rpcParams = default)
    {
        CashBags.HostDrop(position, amount, rpcParams.Receive.SenderClientId);
    }

    // Host -> everyone: a cash pile is on the ground
    [Rpc(SendTo.Everyone)]
    public void CashDroppedRpc(int id, Vector3 position, int amount, ulong ownerId)
    {
        CashBags.OnDropped(id, position, amount, ownerId);
    }

    // Anyone -> host: "I'm standing on it"
    [Rpc(SendTo.Server)]
    public void ClaimCashRpc(int id, RpcParams rpcParams = default)
    {
        CashBags.HostClaim(id, rpcParams.Receive.SenderClientId);
    }

    // Host -> everyone: someone got it
    [Rpc(SendTo.Everyone)]
    public void CashTakenRpc(int id, ulong takerId, ulong ownerId, int amount)
    {
        CashBags.OnTaken(id, takerId, ownerId, amount);
    }

    // ---------------------------------------------------------------- Coin flip

    // Challenger -> this player: "coin flip for this much?"
    [Rpc(SendTo.Owner)]
    public void FlipChallengeRpc(int amount, RpcParams rpcParams = default)
    {
        CoinFlip.OnChallenged(rpcParams.Receive.SenderClientId, amount);
    }

    // The challenged player -> this (the challenger's) player: "no thanks" (or can't)
    [Rpc(SendTo.Owner)]
    public void FlipDeclinedRpc(FixedString64Bytes reason)
    {
        CoinFlip.OnDeclined(reason.ToString());
    }

    // The challenged player -> host: "I accept", the host flips the coin
    [Rpc(SendTo.Server)]
    public void FlipAcceptRpc(ulong challengerId, int amount, RpcParams rpcParams = default)
    {
        CoinFlip.HostFlip(challengerId, rpcParams.Receive.SenderClientId, amount);
    }

    // Host -> everyone: how it landed
    [Rpc(SendTo.Everyone)]
    public void FlipResultRpc(ulong challengerId, ulong opponentId, int amount, bool heads, ulong winnerId)
    {
        CoinFlip.OnResult(challengerId, opponentId, amount, heads, winnerId);
    }

    // Loser -> this (the winner's) player: the money
    [Rpc(SendTo.Owner)]
    public void FlipPayRpc(int paid, RpcParams rpcParams = default)
    {
        CoinFlip.OnPaid(rpcParams.Receive.SenderClientId, paid);
    }

    // ---------------------------------------------------------------- Chat

    // This player -> everyone (themselves included)
    [Rpc(SendTo.Everyone)]
    public void ChatRpc(FixedString128Bytes message)
    {
        ChatBox.OnMessage(this, message.ToString());
    }

    // Crime feed: a police department line for everyone (themselves included)
    [Rpc(SendTo.Everyone)]
    public void AnnounceRpc(FixedString128Bytes message)
    {
        ChatBox.Announce(message.ToString());
    }
}
