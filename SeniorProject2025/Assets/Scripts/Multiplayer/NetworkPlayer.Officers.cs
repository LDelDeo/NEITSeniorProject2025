using Unity.Netcode;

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

    /// <summary>Each officer's look, ten bits a tier.</summary>
    public readonly NetworkVariable<int> OfficerLooks = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public bool HasOfficer(int tier) => (Officers.Value & (1 << (tier - 1))) != 0;
    public bool OfficerOnDuty(int tier) => HasOfficer(tier) && (Officers.Value & (1 << (tier + 2))) != 0;
    public int OfficerLookOf(int tier) => PoliceBots.Expand((OfficerLooks.Value >> (10 * (tier - 1))) & 0x3FF);

    // Host -> everyone else: an officer cleared a crime, here's your share
    [Rpc(SendTo.NotServer)]
    public void OfficerPaidRpc(int tier, int credits, int xp, int split, string what, string owner)
    {
        string me = PoliceBots.PlayerName(Local);
        PoliceBots.ReceivePay(tier, credits, xp, split, what, owner == me ? "Your" : owner + "'s");
    }
}
