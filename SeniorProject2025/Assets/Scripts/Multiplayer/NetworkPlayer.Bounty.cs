using Unity.Netcode;
using UnityEngine;

/// <summary>Each player's PvP kill streak, for the bounty (see <see cref="Bounty"/>).</summary>
public partial class NetworkPlayer
{
    /// <summary>Teammates killed since you last died (claiming a bounty doesn't count).</summary>
    public readonly NetworkVariable<int> PvpKills = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    /// <summary>When the streak reached its current number (shared network time). Breaks ties: first there keeps the bounty.</summary>
    public readonly NetworkVariable<double> PvpKillsSince = new NetworkVariable<double>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    /// <summary>Owner: you killed a teammate.</summary>
    public void AddPvpKill()
    {
        if (!IsOwner)
            return;
        PvpKills.Value = PvpKills.Value + 1;
        PvpKillsSince.Value = NetworkManager.ServerTime.Time;
    }

    /// <summary>Owner: you died, so the streak is over.</summary>
    public void ResetPvpKills()
    {
        if (!IsOwner || PvpKills.Value == 0)
            return;
        PvpKills.Value = 0;
        PvpKillsSince.Value = 0;
    }
}
