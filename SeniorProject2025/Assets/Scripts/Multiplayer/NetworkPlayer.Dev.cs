using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The [DEV] tag (dev console: "dev"): shown in front of your name on your nameplate and your chat
/// lines, flashing between blue and red, for everyone in the room.
/// </summary>
public partial class NetworkPlayer
{
    public readonly NetworkVariable<bool> IsDev = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
}

public static class DevTag
{
    /// <summary>The local player wears the tag (until the game closes).</summary>
    public static bool On;

    private const string Blue = "3D8BFF", Red = "FF3B3B";

    /// <summary>Which colour the tag shows right now: it swaps twice a second, the same for everyone.</summary>
    public static bool RedNow => ((int)(Time.unscaledTime * 2f) & 1) == 1;

    public static string Text(bool red) => "<color=#" + (red ? Red : Blue) + "><b>[DEV]</b></color>";

    public static string Now => Text(RedNow);
}
