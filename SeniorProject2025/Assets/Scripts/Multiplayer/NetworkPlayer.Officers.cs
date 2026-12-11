using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Hired police officers in co-op: which tiers this player owns (and has on duty) and how they look,
/// so the squad only buys one of each and the host can run everyone's officers. Plus the host's
/// message that an officer cleared a crime, with everyone's even share of the pay.
/// </summary>
public partial class NetworkPlayer
{
    /// <summary>Bits 0-2: hired Tier I-III officers. Bits 3-5: those on duty.</summary>
    public readonly NetworkVariable<int> Officers = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    /// <summary>Each officer's look, 13 bits a tier (skin 3, shirt 5, pants 5).</summary>
    public readonly NetworkVariable<long> OfficerLooks = new NetworkVariable<long>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public bool HasOfficer(int tier) => (Officers.Value & (1 << (tier - 1))) != 0;
    public bool OfficerOnDuty(int tier) => HasOfficer(tier) && (Officers.Value & (1 << (tier + 2))) != 0;
    /// <summary>The names this player gave their officers, "a|b|c".</summary>
    public readonly NetworkVariable<Unity.Collections.FixedString128Bytes> OfficerNames = new NetworkVariable<Unity.Collections.FixedString128Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public string OfficerName(int tier)
    {
        string[] parts = OfficerNames.Value.ToString().Split('|');
        return tier - 1 < parts.Length ? parts[tier - 1] : "";
    }

    public int OfficerDistrict(int tier) => (Officers.Value >> (6 + 2 * (tier - 1))) & 0x3;
    public int OfficerLookOf(int tier) => PoliceBots.Expand((int)((OfficerLooks.Value >> (PoliceBots.LookBits * (tier - 1))) & ((1L << PoliceBots.LookBits) - 1)));

    // Host -> everyone else: an officer cleared a crime, here's your share
    [Rpc(SendTo.NotServer)]
    public void OfficerPaidRpc(int tier, int credits, int xp, int split, string what, string owner)
    {
        string me = PoliceBots.PlayerName(Local);
        PoliceBots.ReceivePay(tier, credits, xp, split, what, owner == me ? "Your" : owner + "'s");
    }

    // Host -> everyone else: where each squad car is, so teammates see the officers too
    [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
    public void OfficerCarMoveRpc(int tier, Vector3 position, float yaw)
    {
        PoliceBotGhost.Move(tier, position, yaw);
    }

    // Host -> everyone else: 0 gone, 1 driving, 2 the officer is out working (standing there)
    [Rpc(SendTo.NotServer)]
    public void OfficerCarStateRpc(int tier, int state, int look, Vector3 officerAt, float officerYaw)
    {
        PoliceBotGhost.State(tier, state, look, officerAt, officerYaw);
    }
}
