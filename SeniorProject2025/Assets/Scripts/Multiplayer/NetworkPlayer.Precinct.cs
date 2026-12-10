using Unity.Netcode;

/// <summary>
/// The host's precinct (district Heat, which districts are open, station level), so teammates see the
/// same map and HUD. Only the host's player writes it; see Precinct.
///
/// Anyone in the squad can upgrade the station: a teammate pays from their own credits and asks the
/// host's game to raise it (StationUpgradeRpc). If two people buy the same level at once, the
/// second gets their money back.
/// </summary>
public partial class NetworkPlayer
{
    public readonly NetworkVariable<long> PrecinctState = new NetworkVariable<long>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    /// <summary>A teammate paid for station level toLevel (runs on the host).</summary>
    [Rpc(SendTo.Server)]
    public void StationUpgradeRpc(int toLevel, int paid)
    {
        if (Station.ApplyRemoteUpgrade(toLevel))
            StationUpgradedRpc(toLevel, DisplayName);
        else
            StationRefundRpc(paid);
    }

    /// <summary>Everyone: who upgraded the station and to what.</summary>
    [Rpc(SendTo.Everyone)]
    public void StationUpgradedRpc(int level, string byName)
    {
        string station = Station.Names[UnityEngine.Mathf.Clamp(level, 1, Station.MaxLevel)];
        MultiplayerToast.Show(string.IsNullOrEmpty(byName)
            ? "Station upgraded to " + station + "!"
            : byName + " upgraded the station to " + station + "!");
    }

    /// <summary>The upgrade you paid for was already bought: your money back.</summary>
    [Rpc(SendTo.Owner)]
    public void StationRefundRpc(int amount)
    {
        PlayerData data = LocalPlayer.Data;
        if (data != null)
            data.AddCredits(amount);
        GameSave.Save();
        MultiplayerToast.Show("Someone already upgraded the station. $" + amount.ToString("N0") + " refunded.");
    }
}
