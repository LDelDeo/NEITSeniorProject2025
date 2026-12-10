using UnityEngine;

/// <summary>
/// Where a new game (and a respawn) puts the player and their car: the PlayerSpawn and CarSpawn
/// objects in MainScene, so they follow the ground when the city is reshaped (rolling hills). The old
/// fixed spots are the fallback when those objects aren't there.
/// </summary>
public static class WorldSpawns
{
    public static readonly Vector3 FlatPlayer = new Vector3(-0.53f, 0.13f, -11.45f);
    public static readonly Vector3 FlatCar = new Vector3(2.5f, -1f, -3f);

    /// <summary>Saved positions from before this number came from the flat city and can be under the
    /// ground now, so they're not used.</summary>
    public const int PositionVersion = 2;
    public const string PositionVersionKey = "PositionVersion";

    public static Vector3 Player => Find("PlayerSpawn", FlatPlayer);
    public static Vector3 Car => Find("CarSpawn", FlatCar);

    public static bool SavedPositionsValid => GameSave.GetInt(PositionVersionKey, 1) >= PositionVersion;

    private static Vector3 Find(string name, Vector3 fallback)
    {
        GameObject go = GameObject.Find(name);
        return go != null ? go.transform.position : fallback;
    }
}
