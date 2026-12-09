using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Shares the host's districts and station with the squad. Packed into one number on the host's
/// NetworkPlayer: 7 bits of Heat per district, which districts are open, and
/// the station level.
/// </summary>
public static class Precinct
{
    /// <summary>A teammate (not the host) in an online game: show the host's precinct.</summary>
    public static bool UseRemote => CrimeNet.IsClient && Host != null;

    private static NetworkPlayer Host
    {
        get
        {
            foreach (NetworkPlayer np in NetworkPlayer.All)
                if (np != null && np.IsSpawned && np.OwnerClientId == NetworkManager.ServerClientId)
                    return np;
            return null;
        }
    }

    private static long Remote => Host != null ? Host.PrecinctState.Value : 0;

    public static float RemoteHeat(int d) => (Remote >> (7 * d)) & 0x7F;
    public static bool RemoteUnlocked(int d) => d == 0 || ((Remote >> (28 + d)) & 1) != 0;
    public static int RemoteStation => Mathf.Clamp((int)((Remote >> 32) & 0x7), 1, Station.MaxLevel);

    /// <summary>Host: put the current precinct on the network (only writes when it changed).</summary>
    public static void PublishLocal()
    {
        if (!MultiplayerSession.IsHost)
            return;
        NetworkPlayer me = NetworkPlayer.Local;
        if (me == null || !me.IsSpawned)
            return;
        long s = 0;
        for (int d = 0; d < Districts.Count; d++)
        {
            s |= (long)Mathf.Clamp(Mathf.RoundToInt(Districts.Heat(d)), 0, 100) << (7 * d);
            if (Districts.IsUnlocked(d)) s |= 1L << (28 + d);
        }
        s |= (long)Station.Level << 32;
        if (me.PrecinctState.Value != s)
            me.PrecinctState.Value = s;
    }
}
