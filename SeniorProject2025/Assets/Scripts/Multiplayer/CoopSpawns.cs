using UnityEngine;

/// <summary>
/// Where each co-op player and their car start: four spots side by side at the station, each player
/// right by their own car, far enough apart that the cars can't overlap.
///
/// To place them by hand, add empty GameObjects to MainScene named CoopSpawn_1 to CoopSpawn_4
/// (players) and CoopCarSpawn_1 to CoopCarSpawn_4 (cars; their rotation is used too). Any that
/// exist are used instead of the built-in spots.
/// </summary>
public static class CoopSpawns
{
    // Built-in spots: the single-player spawn and car spot, repeated along the street
    private static readonly Vector3 FirstPlayer = new Vector3(-0.53f, 0.13f, -11.45f);
    private static readonly Vector3 FirstCar = new Vector3(2.5f, -1f, -3f);
    private static readonly Vector3 Step = new Vector3(7f, 0f, 0f);

    /// <summary>
    /// 0-3: this player's spot, from their client id (host 0, then 1, 2, 3; same as their nameplate
    /// colour). Not from the players already in the city: when the city loads, the other players
    /// usually haven't appeared yet, so everyone used to count only themselves and took spot 1.
    /// </summary>
    public static int LocalSlot => MultiplayerSession.LocalSlot;

    public static Vector3 PlayerSpot(int slot)
    {
        GameObject marker = GameObject.Find("CoopSpawn_" + (slot + 1));
        return marker != null ? marker.transform.position : FirstPlayer + Step * slot;
    }

    public static void CarSpot(int slot, out Vector3 position, out Quaternion rotation)
    {
        GameObject marker = GameObject.Find("CoopCarSpawn_" + (slot + 1));
        if (marker != null)
        {
            position = marker.transform.position;
            rotation = marker.transform.rotation;
            return;
        }
        position = FirstCar + Step * slot;
        rotation = Quaternion.identity;
    }
}
