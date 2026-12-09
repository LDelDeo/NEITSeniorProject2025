using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Where each co-op player and their car start. The host starts at the station like single player;
/// everyone else starts in a different town (Hannara, Morgatelis, DelDedria, Colezaria), on a clear
/// stretch of road with their car, standing beside it. If the towns can't be found the old spots
/// side by side at the station are used.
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
        if (marker != null)
            return marker.transform.position;
        if (TownSpot(slot, out Vector3 car, out Quaternion facing))
        {
            // Beside the driver's door, on the ground
            Vector3 side = car + facing * Vector3.left * 3f;
            return Ground(side) + Vector3.up * (FirstPlayer.y - StationGround(FirstPlayer));
        }
        return FirstPlayer + Step * slot;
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
        if (TownSpot(slot, out Vector3 car, out rotation))
        {
            position = car + Vector3.up * (FirstCar.y - StationGround(FirstCar)); // same height off the road as at the station
            return;
        }
        position = FirstCar + Step * slot;
        rotation = Quaternion.identity;
    }

    // ---------------------------------------------------------------- One town each

    // The towns are the music/name trigger areas (PlayerMusic)
    private static readonly string[] TownTags = { "suburbsTrigger", "richTrigger", "hoodTrigger", "industrialTrigger" };
    private const float ClearRadius = 5f; // nothing solid but the road within this of the car

    private static string cachedScene;
    private static readonly Dictionary<int, (Vector3 position, Quaternion rotation)> townSpots =
        new Dictionary<int, (Vector3, Quaternion)>();

    // Slot 0 (the host) keeps the station. Slots 1-3 get the towns that aren't the station's own,
    // nearest first, each on the road node nearest the middle of town with clear space around it.
    private static bool TownSpot(int slot, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (slot <= 0)
            return false;

        string scene = SceneManager.GetActiveScene().name;
        if (cachedScene != scene)
        {
            cachedScene = scene;
            townSpots.Clear();
            FindTownSpots();
        }
        if (!townSpots.TryGetValue(slot, out var spot))
            return false;
        position = spot.position;
        rotation = spot.rotation;
        return true;
    }

    private static void FindTownSpots()
    {
        var towns = new List<Bounds>();
        foreach (string tag in TownTags)
        {
            GameObject[] zones;
            try { zones = GameObject.FindGameObjectsWithTag(tag); }
            catch (UnityException) { continue; } // tag not set up
            bool found = false;
            Bounds b = default;
            foreach (GameObject zone in zones)
                foreach (Collider c in zone.GetComponents<Collider>())
                {
                    if (!found) { b = c.bounds; found = true; }
                    else b.Encapsulate(c.bounds);
                }
            if (found)
                towns.Add(b);
        }
        if (towns.Count == 0)
            return;

        // Leave out the station's own town, then nearest first
        towns.RemoveAll(t => Contains2D(t, FirstCar));
        towns.Sort((a, b) => Dist2D(a.center, FirstCar).CompareTo(Dist2D(b.center, FirstCar)));

        WaypointNode[] nodes = Object.FindObjectsByType<WaypointNode>(FindObjectsSortMode.None);
        var used = new List<Vector3>();
        for (int i = 0; i < towns.Count && i < 3; i++)
        {
            Bounds town = towns[i];
            WaypointNode best = null;
            float bestDist = float.MaxValue;
            foreach (WaypointNode node in nodes)
            {
                Vector3 p = node.transform.position;
                if (!Contains2D(town, p) || node.neighbors == null || node.neighbors.Length == 0)
                    continue;
                float d = Dist2D(p, town.center);
                if (d >= bestDist || !IsClear(p))
                    continue;
                bool tooClose = false;
                foreach (Vector3 u in used)
                    if (Dist2D(u, p) < 30f) { tooClose = true; break; }
                if (tooClose)
                    continue;
                best = node;
                bestDist = d;
            }
            if (best == null)
                continue;

            Vector3 road = Ground(best.transform.position);
            Vector3 ahead = best.neighbors[0].transform.position - best.transform.position;
            ahead.y = 0f;
            Quaternion facing = ahead.sqrMagnitude > 0.01f ? Quaternion.LookRotation(ahead) : Quaternion.identity;
            townSpots[i + 1] = (road, facing);
            used.Add(road);
        }
    }

    // Open space: nothing solid around the spot apart from the ground under it (cars, walls, poles)
    private static bool IsClear(Vector3 p)
    {
        // A box from knee height up, so the road and curbs under it don't count
        Vector3 centre = Ground(p) + Vector3.up * 2.1f;
        return Physics.OverlapBox(centre, new Vector3(ClearRadius, 1.6f, ClearRadius), Quaternion.identity,
            ~0, QueryTriggerInteraction.Ignore).Length == 0;
    }

    private static Vector3 Ground(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return p;
    }

    // The ground under a station spot (from just above it: the station has a roof)
    private static float StationGround(Vector3 spot) =>
        Physics.Raycast(spot + Vector3.up * 1f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point.y : spot.y;

    private static bool Contains2D(Bounds b, Vector3 p) =>
        p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z;

    private static float Dist2D(Vector3 a, Vector3 b) =>
        Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
}
