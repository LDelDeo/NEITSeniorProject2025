using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Tier 4: Casino Heist (level 10). A gang hits the casino in three waves of orcs, each bigger than
/// the last; the next wave storms in when the last one is down. Built for the whole team: big pay
/// (2.5x tier 3 XP, 2x credits).
///
/// No prefab: the orcs are copies of the armed robbery's orcs, placed around the casino. Every
/// wave is built at the start (hidden), so online the host's enemy sync covers all of them; each
/// machine sends the next wave in when it sees the last one die.
/// </summary>
public class CasinoHeist : MonoBehaviour
{
    public const string Key = "CasinoHeist";
    public const int RequiredLevel = 10;

    private static readonly int[,] WaveMakeup = { { 3, 1 }, { 3, 3 }, { 4, 4 } }; // melee, ranged
    private const float EngageDistance = 40f;
    private const float XPMultiplier = 2.5f;
    private const float CreditMultiplier = 2f;

    private static readonly List<CasinoHeist> active = new List<CasinoHeist>();
    public static bool AnyActive => active.Count > 0;
    public static CasinoHeist Current => active.Count > 0 ? active[0] : null;

    private readonly List<List<GameObject>> waves = new List<List<GameObject>>();
    private int wave;
    private bool engaged, done;
    private CrimeCompletion completion;

    public int Wave => wave + 1;
    public int WaveCount => waves.Count;

    /// <summary>Where the casino is (the middle of its game tables), or null if this city has none.</summary>
    public static Vector3? CasinoPosition()
    {
        EnterCasinoGame[] games = FindObjectsByType<EnterCasinoGame>(FindObjectsSortMode.None);
        if (games.Length == 0)
            return null;
        Vector3 sum = Vector3.zero;
        foreach (EnterCasinoGame g in games)
            sum += g.transform.position;
        return sum / games.Length;
    }

    /// <summary>Builds the heist. The seed places the orcs the same way on every machine.</summary>
    public static GameObject Build(int seed, CrimeSpawner spawner)
    {
        Vector3? at = CasinoPosition();
        if (at == null || spawner == null || spawner.armedRobberyPrefab == null)
            return null;

        GameObject melee = null, ranged = null;
        foreach (MeleeOrcEnemy m in spawner.armedRobberyPrefab.GetComponentsInChildren<MeleeOrcEnemy>(true)) { melee = m.gameObject; break; }
        foreach (RangedOrcEnemy r in spawner.armedRobberyPrefab.GetComponentsInChildren<RangedOrcEnemy>(true)) { ranged = r.gameObject; break; }
        if (melee == null && ranged == null)
            return null;

        GameObject root = new GameObject("CasinoHeist");
        root.transform.position = at.Value;
        CasinoHeist heist = root.AddComponent<CasinoHeist>();
        System.Random rng = new System.Random(seed);

        for (int w = 0; w < WaveMakeup.GetLength(0); w++)
        {
            GameObject group = new GameObject("Wave" + (w + 1));
            group.transform.SetParent(root.transform, false);
            List<GameObject> list = new List<GameObject>();
            for (int kind = 0; kind < 2; kind++)
            {
                GameObject source = kind == 0 ? (melee != null ? melee : ranged) : (ranged != null ? ranged : melee);
                for (int i = 0; i < WaveMakeup[w, kind]; i++)
                {
                    // Waves come from further out each time, from all sides
                    float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float dist = 8f + w * 6f + (float)rng.NextDouble() * 8f;
                    Vector3 p = at.Value + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
                    if (NavMesh.SamplePosition(p, out NavMeshHit hit, 10f, NavMesh.AllAreas))
                        p = hit.position;
                    else if (NavMesh.SamplePosition(at.Value, out hit, 15f, NavMesh.AllAreas))
                        p = hit.position;
                    GameObject orc = Instantiate(source, p, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), group.transform);
                    orc.SetActive(true);
                    list.Add(orc);
                }
            }
            group.SetActive(w == 0);
            heist.waves.Add(list);
        }
        heist.AddMapMarker(spawner);
        return root;
    }

    private void AddMapMarker(CrimeSpawner spawner)
    {
        ColorLoop loop = spawner.armedRobberyPrefab.GetComponentInChildren<ColorLoop>(true);
        if (loop == null && spawner.vandalismPrefab != null)
            loop = spawner.vandalismPrefab.GetComponentInChildren<ColorLoop>(true);
        if (loop == null)
            return;
        GameObject marker = Instantiate(loop.gameObject);
        marker.transform.localScale = loop.transform.lossyScale * 1.3f; // a bit bigger: it's a big one
        marker.transform.position = transform.position + Vector3.up * loop.transform.position.y;
        marker.transform.SetParent(transform, true);
        marker.SetActive(true);
    }

    private void Awake() => active.Add(this);
    private void OnDestroy() => active.Remove(this);

    private void Start()
    {
        completion = FindFirstObjectByType<CrimeCompletion>();
    }

    private static bool Alive(GameObject orc) =>
        orc != null && (orc.CompareTag("MeleeOrcEnemy") || orc.CompareTag("RangedOrcEnemy"));

    private void Update()
    {
        if (done || waves.Count == 0)
            return;

        if (!engaged && PoliceDispatch.PlayerNear(transform.position) || !engaged && Near(EngageDistance))
        {
            engaged = true;
            Engage(wave);
            Announce("CASINO HEIST! Wave 1 of " + waves.Count);
        }

        foreach (GameObject orc in waves[wave])
            if (Alive(orc))
                return;

        // This wave is down
        if (wave + 1 < waves.Count)
        {
            wave++;
            waves[wave][0].transform.parent.gameObject.SetActive(true);
            Engage(wave);
            Announce(wave + 1 == waves.Count ? "FINAL WAVE!" : "Wave " + (wave + 1) + " of " + waves.Count + " incoming!");
            return;
        }

        done = true;
        if (completion != null)
            completion.CrimeStopped(Mathf.RoundToInt(completion.tierThreeXP * XPMultiplier),
                Mathf.RoundToInt(completion.tierThreeCredits * CreditMultiplier), false, 3, gameObject);
        Destroy(gameObject);
    }

    private bool Near(float distance)
    {
        Transform me = LocalPlayer.Transform;
        return me != null && (me.position - transform.position).sqrMagnitude < distance * distance;
    }

    // Host / single player: this wave comes straight for you
    private void Engage(int w)
    {
        if (!engaged || CrimeNet.IsClient)
            return;
        foreach (GameObject orc in waves[w])
            if (Alive(orc))
                orc.SendMessage("BecomeHostile", SendMessageOptions.DontRequireReceiver);
    }

    private void Announce(string text)
    {
        if (Near(250f))
            MultiplayerToast.Show(text);
    }
}
