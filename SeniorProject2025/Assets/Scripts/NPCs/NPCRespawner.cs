using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Brings the walking pedestrians back after they die, so the streets don't empty out over a long
/// session. A while after one dies, a fresh copy appears at its starting spot or at one of its
/// waypoints, but only where no player can see it (see <see cref="SpawnVisibility"/>), and walks its
/// usual route from there.
///
/// Set up by itself when a scene loads: every pedestrian in the scene with a route (NPCWaypoints) is
/// remembered as it was at the start.
/// </summary>
public class NPCRespawner : MonoBehaviour
{
    private const float RespawnDelay = 30f;   // after a pedestrian dies
    private const float RetryInterval = 2f;   // while every spot is in view
    private const int ExtraPerRoute = 1;      // extra walkers on each pedestrian's route

    private class Walker
    {
        public GameObject template;           // an inactive copy from the start of the scene
        public GameObject current;
        public NPCRagdoll currentRagdoll;
        public List<Vector3> spots = new List<Vector3>();
        public Quaternion rotation;
        public float respawnAt = -1f;
    }

    private readonly List<Walker> walkers = new List<Walker>();

    /// <summary>The city's pedestrians (one per scene, while the city is loaded).</summary>
    public static NPCRespawner Instance { get; private set; }
    public int Count => walkers.Count;

    /// <summary>Pedestrian <paramref name="i"/> as it is now (null while dead and not back yet).</summary>
    public GameObject Current(int i)
    {
        Walker w = walkers[i];
        if (w.current == null || (w.currentRagdoll != null && w.currentRagdoll.IsDead))
            return null;
        return w.current;
    }

    /// <summary>Which pedestrian this is, or -1.</summary>
    public int IndexOf(GameObject npc)
    {
        for (int i = 0; i < walkers.Count; i++)
            if (walkers[i].current == npc) return i;
        return -1;
    }

    /// <summary>Online teammates: bring pedestrian <paramref name="i"/> back where the host has it.</summary>
    public GameObject SpawnAt(int i, Vector3 at, Quaternion rotation)
    {
        Walker w = walkers[i];
        GameObject npc = Instantiate(w.template, at, rotation);
        npc.name = w.template.name;
        w.current = npc;
        w.currentRagdoll = npc.GetComponent<NPCRagdoll>();
        w.respawnAt = -1f;
        return npc;
    }

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
    private Transform templates;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Runs after the scene's Awakes, before its Starts: only the pedestrians placed in the scene
    // (not ones spawned later by crimes or RespawnManager)
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive)
            return;
        var found = new List<NPCWaypoints>();
        foreach (GameObject root in scene.GetRootGameObjects())
            found.AddRange(root.GetComponentsInChildren<NPCWaypoints>(true));
        if (found.Count == 0)
            return;

        var go = new GameObject("NPCRespawner");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<NPCRespawner>().Remember(found);
    }

    private void Remember(List<NPCWaypoints> found)
    {
        templates = new GameObject("Templates").transform;
        templates.SetParent(transform, false);
        templates.gameObject.SetActive(false);

        foreach (NPCWaypoints npc in found)
        {
            if (npc == null || npc.GetComponentInParent<RespawnManager>() != null)
                continue;
            GameObject original = npc.gameObject;
            var walker = new Walker
            {
                template = Instantiate(original, original.transform.position, original.transform.rotation, templates),
                current = original,
                currentRagdoll = original.GetComponent<NPCRagdoll>(),
                rotation = original.transform.rotation,
            };
            walker.template.name = original.name;
            walker.spots.Add(original.transform.position);
            if (npc.waypoints != null)
                foreach (GameObject w in npc.waypoints)
                    if (w != null)
                        walker.spots.Add(w.transform.position);
            walkers.Add(walker);
        }

        // More people on the streets: each route gets more walkers, starting at other points along
        // it (the same on every machine, so co-op lines them up by number like the others)
        int originals = walkers.Count;
        for (int extra = 0; extra < ExtraPerRoute; extra++)
            for (int i = 0; i < originals; i++)
            {
                Walker src = walkers[i];
                if (src.spots.Count < 2)
                    continue;
                int at = 1 + (i + extra * 2) % (src.spots.Count - 1);
                // A different person (another route's model) on this route: copies of the route's own walker
                // looked like twins walking side by side
                GameObject look = OtherModel(i + extra * 7 + 1, src.template, originals, Districts.Of(src.spots[0]));
                GameObject tpl = Instantiate(look, src.spots[0], src.rotation, templates);
                tpl.name = look.name + " (extra)";
                NPCWaypoints own = src.template.GetComponent<NPCWaypoints>(), copied = tpl.GetComponent<NPCWaypoints>();
                if (own != null && copied != null) copied.waypoints = own.waypoints;
                var walker = new Walker { template = tpl, rotation = src.rotation };
                walker.spots.AddRange(src.spots);
                walkers.Add(walker);
                Vector3 spot = src.spots[at];
                if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                    spot = hit.position;
                GameObject npc = Instantiate(tpl, spot, src.rotation);
                npc.name = tpl.name;
                NPCWaypoints route = npc.GetComponent<NPCWaypoints>();
                if (route != null) route.startIndex = at; // (spot 0 is its start, spot k is waypoint k-1: head for the next one)
                walker.current = npc;
                walker.currentRagdoll = npc.GetComponent<NPCRagdoll>();
            }
    }

    // Who lives where: Hannara humans, DelDedria humans and orcs, Morgatelis elves, Colezaria orcs
    private static bool Belongs(GameObject t, int district)
    {
        string n = t.name;
        bool orc = n.Contains("Orc"), elf = n.Contains("Elf"), human = !orc && !elf;
        switch (district)
        {
            case Districts.Hannara: return human;
            case 1: return human || orc;   // DelDedria
            case 2: return elf;              // Morgatelis
            default: return orc;             // Colezaria
        }
    }

    // Another walker template (from position 'from' on) that belongs in this district: a different
    // body than 'not' if there is one, else another person of the same kind (their colours differ)
    private GameObject OtherModel(int from, GameObject not, int originals, int district)
    {
        Mesh mine = BodyMesh(not);
        GameObject same = null;
        for (int k = 0; k < originals; k++)
        {
            GameObject t = walkers[(from + k) % originals].template;
            if (t == null || t == not || t.GetComponent<NPCWaypoints>() == null || !Belongs(t, district))
                continue;
            if (BodyMesh(t) != mine)
                return t;
            if (same == null) same = t;
        }
        return same != null ? same : not;
    }

    private static Mesh BodyMesh(GameObject g)
    {
        SkinnedMeshRenderer r = g != null ? g.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
        return r != null ? r.sharedMesh : null;
    }

    void Update()
    {
        if (CrimeNet.IsClient)
            return; // online, the host brings them back (AmbientSync)
        foreach (Walker w in walkers)
        {
            bool gone = w.current == null || (w.currentRagdoll != null && w.currentRagdoll.IsDead);
            if (!gone)
                continue;

            if (w.respawnAt < 0f)
                w.respawnAt = Time.time + RespawnDelay;
            if (Time.time < w.respawnAt)
                continue;

            if (!TrySpawn(w))
                w.respawnAt = Time.time + RetryInterval;
        }
    }

    private bool TrySpawn(Walker w)
    {
        // Try the spots in a random order; the first one nobody can see wins
        int start = Random.Range(0, w.spots.Count);
        for (int i = 0; i < w.spots.Count; i++)
        {
            Vector3 spot = w.spots[(start + i) % w.spots.Count];
            if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                spot = hit.position;
            if (!SpawnVisibility.IsHidden(spot, 2f, 1.5f))
                continue;

            GameObject npc = Instantiate(w.template, spot, w.rotation);
            npc.name = w.template.name;
            w.current = npc;
            w.currentRagdoll = npc.GetComponent<NPCRagdoll>();
            w.respawnAt = -1f;
            return true;
        }
        return false;
    }
}
