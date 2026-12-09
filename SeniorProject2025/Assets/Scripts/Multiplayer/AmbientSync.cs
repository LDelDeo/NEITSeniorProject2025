using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Online co-op: the city's pedestrians and traffic are the same for everyone.
///
/// The host runs them as normal and sends where each one is ten times a second. On teammates'
/// machines they're puppets that follow: the pedestrians placed in the city have their walking AI
/// switched off, and the traffic is copies of the host's cars (same model, same paint) instead of
/// their own random ones. A pedestrian killed on any machine dies on every machine.
/// </summary>
public class AmbientSync : MonoBehaviour
{
    private const float SendInterval = 0.1f;
    private const int Chunk = 28;                 // per message, to stay under the packet size
    private const float Sharpness = 10f;
    private const float SnapDistance = 15f;
    private const float StaleSeconds = 2.5f;      // not heard of for this long: gone on the host

    private static AmbientSync instance;
    private static bool applyingRemoteDeath;

    // ---------------------------------------------------------------- Shared

    private class Puppet
    {
        public GameObject go;
        public Vector3 target;
        public float yaw;
        public float heard;
    }

    private readonly Dictionary<int, Puppet> peds = new Dictionary<int, Puppet>();
    private readonly Dictionary<int, Puppet> cars = new Dictionary<int, Puppet>();

    // Host: an id per car
    private readonly Dictionary<NPCCarRoute, int> carIds = new Dictionary<NPCCarRoute, int>();
    private int nextCarId = 1;
    private float sendTimer;

    private NPCCarSpawner spawner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (s, m) => { if (m == LoadSceneMode.Single) Make(s); };
        Make(SceneManager.GetActiveScene());
    }

    private static void Make(Scene scene)
    {
        if (scene.name != MultiplayerSession.GameScene || instance != null)
            return;
        var go = new GameObject("AmbientSync");
        SceneManager.MoveGameObjectToScene(go, scene);
        instance = go.AddComponent<AmbientSync>();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        foreach (Puppet p in cars.Values)
            if (p.go != null) Destroy(p.go);
    }

    private static NetworkPlayer Sender
    {
        get
        {
            NetworkPlayer me = NetworkPlayer.Local;
            return MultiplayerSession.IsOnline && me != null && me.IsSpawned ? me : null;
        }
    }

    private void Update()
    {
        if (!MultiplayerSession.IsOnline)
            return;
        if (CrimeNet.IsClient)
            FollowHost();
        else if ((sendTimer -= Time.deltaTime) <= 0f)
        {
            sendTimer = SendInterval;
            SendAll();
        }
    }

    // ---------------------------------------------------------------- Host

    private void SendAll()
    {
        NetworkPlayer me = Sender;
        if (me == null)
            return;

        // Pedestrians that are alive
        NPCRespawner walkers = NPCRespawner.Instance;
        if (walkers != null)
        {
            var idx = new List<byte>();
            var pos = new List<Vector3>();
            var yaw = new List<float>();
            for (int i = 0; i < walkers.Count && i < 255; i++)
            {
                GameObject npc = walkers.Current(i);
                if (npc == null)
                    continue;
                idx.Add((byte)i);
                pos.Add(npc.transform.position);
                yaw.Add(npc.transform.eulerAngles.y);
                if (idx.Count == Chunk)
                {
                    me.AmbientPedsRpc(idx.ToArray(), pos.ToArray(), yaw.ToArray());
                    idx.Clear(); pos.Clear(); yaw.Clear();
                }
            }
            if (idx.Count > 0)
                me.AmbientPedsRpc(idx.ToArray(), pos.ToArray(), yaw.ToArray());
        }

        // Traffic
        if (spawner == null)
            spawner = FindFirstObjectByType<NPCCarSpawner>();
        var ids = new List<int>();
        var models = new List<byte>();
        var paints = new List<sbyte>();
        var cpos = new List<Vector3>();
        var cyaw = new List<float>();
        foreach (NPCCarRoute car in NPCCarRoute.All)
        {
            if (car == null || !car.gameObject.activeInHierarchy)
                continue;
            if (!carIds.TryGetValue(car, out int id))
            {
                id = nextCarId++;
                carIds[car] = id;
            }
            ids.Add(id);
            models.Add((byte)Mathf.Max(0, ModelIndex(car.gameObject)));
            paints.Add((sbyte)Mathf.Clamp(car.PaintIndex, -1, 127));
            cpos.Add(car.transform.position);
            cyaw.Add(car.transform.eulerAngles.y);
            if (ids.Count == Chunk)
            {
                me.AmbientCarsRpc(ids.ToArray(), models.ToArray(), paints.ToArray(), cpos.ToArray(), cyaw.ToArray());
                ids.Clear(); models.Clear(); paints.Clear(); cpos.Clear(); cyaw.Clear();
            }
        }
        if (ids.Count > 0)
            me.AmbientCarsRpc(ids.ToArray(), models.ToArray(), paints.ToArray(), cpos.ToArray(), cyaw.ToArray());

        // Forget cars that are gone
        if (carIds.Count > NPCCarRoute.All.Count + 8)
        {
            var dead = new List<NPCCarRoute>();
            foreach (NPCCarRoute c in carIds.Keys) if (c == null) dead.Add(c);
            foreach (NPCCarRoute c in dead) carIds.Remove(c);
        }
    }

    private int ModelIndex(GameObject car)
    {
        if (spawner == null || spawner.carPrefabs == null)
            return 0;
        string name = car.name.Replace("(Clone)", "").Trim();
        for (int i = 0; i < spawner.carPrefabs.Length; i++)
            if (spawner.carPrefabs[i] != null && spawner.carPrefabs[i].name == name)
                return i;
        return 0;
    }

    // ---------------------------------------------------------------- Teammates

    public static void ReceivePeds(byte[] idx, Vector3[] pos, float[] yaw)
    {
        if (instance == null || !CrimeNet.IsClient || idx == null)
            return;
        NPCRespawner walkers = NPCRespawner.Instance;
        if (walkers == null)
            return;
        for (int k = 0; k < idx.Length && k < pos.Length && k < yaw.Length; k++)
        {
            int i = idx[k];
            if (i >= walkers.Count)
                continue;
            GameObject npc = walkers.Current(i);
            if (npc == null)
                npc = walkers.SpawnAt(i, pos[k], Quaternion.Euler(0f, yaw[k], 0f)); // back on the host
            if (!instance.peds.TryGetValue(i, out Puppet p) || p.go != npc)
            {
                p = new Puppet { go = npc, target = pos[k], yaw = yaw[k] };
                instance.peds[i] = p;
                MakePuppet(npc);
            }
            p.target = pos[k];
            p.yaw = yaw[k];
            p.heard = Time.time;
        }
    }

    // Walks where the host says, not where its own AI wants
    private static void MakePuppet(GameObject npc)
    {
        NPCWaypoints walk = npc.GetComponent<NPCWaypoints>();
        if (walk != null) walk.enabled = false;
        NavMeshAgent agent = npc.GetComponent<NavMeshAgent>();
        if (agent != null) agent.enabled = false;
    }

    public static void ReceiveCars(int[] ids, byte[] models, sbyte[] paints, Vector3[] pos, float[] yaw)
    {
        if (instance == null || !CrimeNet.IsClient || ids == null)
            return;
        for (int k = 0; k < ids.Length && k < models.Length && k < paints.Length && k < pos.Length && k < yaw.Length; k++)
        {
            if (!instance.cars.TryGetValue(ids[k], out Puppet p) || p.go == null)
            {
                GameObject car = instance.BuildCar(models[k], paints[k], pos[k], yaw[k]);
                if (car == null)
                    continue;
                p = new Puppet { go = car };
                instance.cars[ids[k]] = p;
            }
            p.target = pos[k];
            p.yaw = yaw[k];
            p.heard = Time.time;
        }
    }

    // A copy of the host's car: same model and paint, solid but moved only by the host
    private GameObject BuildCar(int model, int paint, Vector3 at, float yaw)
    {
        if (spawner == null)
            spawner = FindFirstObjectByType<NPCCarSpawner>();
        if (spawner == null || spawner.carPrefabs == null || spawner.carPrefabs.Length == 0)
            return null;
        GameObject prefab = spawner.carPrefabs[Mathf.Clamp(model, 0, spawner.carPrefabs.Length - 1)];
        if (prefab == null)
            return null;

        var holder = new GameObject("TrafficHolder");
        holder.SetActive(false);
        GameObject car = Instantiate(prefab, at, Quaternion.Euler(0f, yaw, 0f), holder.transform);
        NPCCarRoute route = car.GetComponent<NPCCarRoute>();
        List<Material> paintsList = route != null ? route.possibleMaterials : null;
        foreach (NPCCarRoute r in car.GetComponentsInChildren<NPCCarRoute>(true))
            DestroyImmediate(r);
        foreach (StickToGround s in car.GetComponentsInChildren<StickToGround>(true))
            DestroyImmediate(s); // the host already keeps it on the road
        foreach (Rigidbody rb in car.GetComponentsInChildren<Rigidbody>(true))
        {
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
        }
        if (paintsList != null && paint >= 0 && paint < paintsList.Count && paintsList[paint] != null)
            foreach (MeshRenderer mr in car.GetComponentsInChildren<MeshRenderer>(true))
                mr.sharedMaterial = paintsList[paint];
        car.name = prefab.name + " (host)";
        car.transform.SetParent(null, true);
        Destroy(holder);
        return car;
    }

    private void FollowHost()
    {
        float k = 1f - Mathf.Exp(-Sharpness * Time.deltaTime);
        float now = Time.time;
        Follow(peds, k, now, false);
        Follow(cars, k, now, true);
    }

    private static readonly List<int> stale = new List<int>();

    private static void Follow(Dictionary<int, Puppet> set, float k, float now, bool destroyStale)
    {
        stale.Clear();
        foreach (KeyValuePair<int, Puppet> kv in set)
        {
            Puppet p = kv.Value;
            if (p.go == null)
            {
                stale.Add(kv.Key);
                continue;
            }
            if (now - p.heard > StaleSeconds)
            {
                // Gone on the host (crashed car taken away, or a pedestrian it no longer has)
                stale.Add(kv.Key);
                if (destroyStale)
                    Destroy(p.go);
                else
                {
                    NPCRagdoll r = p.go.GetComponent<NPCRagdoll>();
                    if (r == null || !r.IsDead)
                        Destroy(p.go);
                }
                continue;
            }
            NPCRagdoll ragdoll = destroyStale ? null : p.go.GetComponent<NPCRagdoll>();
            if (ragdoll != null && ragdoll.IsDead)
                continue; // falling: leave it to physics
            Transform t = p.go.transform;
            if ((t.position - p.target).sqrMagnitude > SnapDistance * SnapDistance)
                t.position = p.target;
            else
                t.position = Vector3.Lerp(t.position, p.target, k);
            t.rotation = Quaternion.Slerp(t.rotation, Quaternion.Euler(0f, p.yaw, 0f), k);
        }
        foreach (int key in stale)
            set.Remove(key);
    }

    // ---------------------------------------------------------------- Deaths

    /// <summary>A pedestrian died here: online, it dies on every machine.</summary>
    public static void PedestrianDied(GameObject npc)
    {
        if (applyingRemoteDeath || instance == null || NPCRespawner.Instance == null)
            return;
        NetworkPlayer me = Sender;
        if (me == null)
            return;
        int index = NPCRespawner.Instance.IndexOf(npc);
        if (index >= 0)
            me.PedestrianDiedRpc(index);
    }

    public static void ReceiveDeath(int index)
    {
        NPCRespawner walkers = NPCRespawner.Instance;
        if (walkers == null || index < 0 || index >= walkers.Count)
            return;
        GameObject npc = walkers.Current(index);
        NPCRagdoll ragdoll = npc != null ? npc.GetComponent<NPCRagdoll>() : null;
        if (ragdoll == null)
            return;
        applyingRemoteDeath = true;
        try { ragdoll.Die(); }
        finally { applyingRemoteDeath = false; }
    }
}
