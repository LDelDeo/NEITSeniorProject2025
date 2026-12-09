using Unity.Netcode;

/// <summary>
/// The host's precinct (district Heat, which districts are open, station level), so teammates see the
/// same map and HUD. Only the host's player writes it; see Precinct.
/// </summary>
public partial class NetworkPlayer
{
    public readonly NetworkVariable<long> PrecinctState = new NetworkVariable<long>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
}
