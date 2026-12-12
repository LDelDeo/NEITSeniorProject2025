using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The four districts as a progression. You start with Hannara on your beat; crimes only spawn in
/// districts you've unlocked. Each district has Heat (0-100): clearing crimes there cools it, crimes
/// left sitting warm it, and with no officers assigned it slowly drifts back up towards 60. Get a
/// district under 40 Heat and the station to the next level, and the next district opens up.
/// At 0 a district is Cleaned Up (one-time bonus).
///
/// The host (or single player) owns this state and saves it; online teammates see the host's
/// (NetworkPlayer.Precinct).
/// </summary>
public static class Districts
{
    public const int Count = 4;
    public const int Hannara = 0, DelDedria = 1, Morgatelis = 2, Colezaria = 3;

    public static readonly string[] Names = { "Hannara", "DelDedria", "Morgatelis", "Colezaria" };
    public static readonly string[] Themes = { "Suburbs", "Gang turf", "Uptown money", "Industrial" };
    // The trigger zones that already mark each district (music, co-op spawns)
    private static readonly string[] TriggerTags = { "suburbsTrigger", "hoodTrigger", "richTrigger", "industrialTrigger" };
    /// <summary>Highest crime tier that spawns in each district.</summary>
    public static readonly int[] MaxTier = { 2, 2, 3, 3 };
    public static readonly Color[] Colors =
    {
        new Color(0.45f, 0.80f, 0.45f), new Color(0.95f, 0.55f, 0.30f),
        new Color(0.55f, 0.65f, 1f), new Color(0.85f, 0.75f, 0.35f),
    };

    public const float StartHeat = 80f;
    public const float UnlockHeat = 40f;     // the previous district must be below this
    public const float DriftTarget = 60f;    // unattended districts creep back up to this
    public const float DriftPerMinute = 1f;
    public const float OpenCrimeGrace = 180f; // after this long, a crime left sitting starts adding Heat
    public const float OpenCrimePerMinute = 1f;
    public static readonly float[] ClearHeat = { 0f, 4f, 7f, 12f }; // by tier (was 6/10/16: Hannara cleaned up in about 6 minutes)
    public static readonly int[] CleanedUpBonus = { 400, 800, 1500, 2500 };

    // ---------------------------------------------------------------- State (host / single player)

    private static readonly float[] heat = new float[Count];
    private static readonly bool[] unlocked = new bool[Count];
    private static readonly bool[] cleaned = new bool[Count];
    private static bool loaded;

    public static bool IsUnlocked(int d)
    {
        if (d < 0 || d >= Count) return false;
        if (Precinct.UseRemote) return Precinct.RemoteUnlocked(d);
        Load();
        return unlocked[d];
    }

    public static float Heat(int d)
    {
        if (d < 0 || d >= Count) return 0f;
        if (Precinct.UseRemote) return Precinct.RemoteHeat(d);
        Load();
        return heat[d];
    }

    public static bool IsCleanedUp(int d)
    {
        if (d < 0 || d >= Count) return false;
        if (Precinct.UseRemote) return Precinct.RemoteHeat(d) <= 0.5f && Precinct.RemoteUnlocked(d);
        Load();
        return cleaned[d];
    }

    /// <summary>"Hannara Heat under 40 and Station level 2", or "" if it's open.</summary>
    public static string UnlockRequirement(int d)
    {
        if (d <= 0 || IsUnlocked(d)) return "";
        var parts = new List<string>();
        if (Heat(d - 1) >= UnlockHeat || !IsUnlocked(d - 1))
            parts.Add(Names[d - 1] + " Heat under " + UnlockHeat.ToString("0"));
        if (Station.Level < Station.LevelForDistrict(d))
            parts.Add("Station level " + Station.LevelForDistrict(d));
        return string.Join(" and ", parts);
    }

    private static bool CanUnlock(int d) =>
        d > 0 && d < Count && !unlocked[d] && unlocked[d - 1] && heat[d - 1] < UnlockHeat && Station.Level >= Station.LevelForDistrict(d);

    private static void Load()
    {
        if (loaded) return;
        loaded = true;
        for (int d = 0; d < Count; d++)
        {
            heat[d] = Mathf.Clamp(GameSave.GetFloat("DistrictHeat" + d, StartHeat), 0f, 100f);
            unlocked[d] = d == Hannara || GameSave.GetInt("DistrictUnlocked" + d, 0) == 1;
            cleaned[d] = GameSave.GetInt("DistrictCleaned" + d, 0) == 1;
        }
        MigrateOldSave();
    }

    // Saves from before districts: open what the player's level already reached (and give the
    // station levels to match), so nobody loses crimes they already had
    private static void MigrateOldSave()
    {
        if (GameSave.GetInt("DistrictsVersion", 0) >= 1)
            return;
        GameSave.SetInt("DistrictsVersion", 1);
        int level = GameSave.GetInt("Level", 1);
        if (GameSave.GetInt("HasStarted", 0) == 1 || level > 1)
        {
            int open = level >= 7 ? 4 : level >= 6 ? 3 : level >= 3 ? 2 : 1;
            for (int d = 1; d < open; d++)
                unlocked[d] = true;
            Station.GrantAtLeast(open);
        }
        SaveNow();
    }

    private static void SaveNow()
    {
        for (int d = 0; d < Count; d++)
        {
            GameSave.SetFloat("DistrictHeat" + d, heat[d]);
            GameSave.SetInt("DistrictUnlocked" + d, unlocked[d] ? 1 : 0);
            GameSave.SetInt("DistrictCleaned" + d, cleaned[d] ? 1 : 0);
        }
        GameSave.Save();
    }

    public static void ForgetSave()
    {
        for (int d = 0; d < Count; d++)
        {
            GameSave.DeleteKey("DistrictHeat" + d);
            GameSave.DeleteKey("DistrictUnlocked" + d);
            GameSave.DeleteKey("DistrictCleaned" + d);
        }
        GameSave.DeleteKey("DistrictsVersion");
        GameSave.SetInt("DistrictsVersion", 1); // a fresh career starts at the beginning
        loaded = false;
        Station.ForgetSave();
    }

    // ---------------------------------------------------------------- Where things are

    private static Bounds[] boxes;
    // Each district's trigger boxes on their own (a district can be an L of two boxes)
    private static List<Bounds>[] parts;

    /// <summary>The district a point is in (the nearest one if it's between the zones).</summary>
    public static int Of(Vector3 p)
    {
        FindBoxes();
        if (boxes == null) return Hannara;
        int best = Hannara;
        float bestDist = float.MaxValue;
        for (int d = 0; d < Count; d++)
        {
            foreach (Bounds b in parts[d])
            {
                float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x);
                float dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z);
                float dist = dx * dx + dz * dz;
                if (dist < bestDist) { bestDist = dist; best = d; }
            }
        }
        return best;
    }

    private static void FindBoxes()
    {
        if (boxes != null) return;
        var found = new Bounds[Count];
        var each = new List<Bounds>[Count];
        bool any = false;
        for (int d = 0; d < Count; d++)
        {
            each[d] = new List<Bounds>();
            GameObject[] zones;
            try { zones = GameObject.FindGameObjectsWithTag(TriggerTags[d]); }
            catch (UnityException) { continue; }
            bool has = false;
            foreach (GameObject z in zones)
                foreach (Collider c in z.GetComponents<Collider>())
                {
                    each[d].Add(c.bounds);
                    if (!has) { found[d] = c.bounds; has = true; }
                    else found[d].Encapsulate(c.bounds);
                }
            any |= has;
        }
        if (any) { boxes = found; parts = each; }
    }

    public static Bounds BoundsOf(int d)
    {
        FindBoxes();
        return boxes != null ? boxes[d] : default;
    }

    /// <summary>The district's boxes one by one (most are a single box).</summary>
    public static IReadOnlyList<Bounds> PartsOf(int d)
    {
        FindBoxes();
        return parts != null && parts[d] != null ? parts[d] : (IReadOnlyList<Bounds>)System.Array.Empty<Bounds>();
    }

    // ---------------------------------------------------------------- Crimes

    private class Open
    {
        public GameObject crime;
        public int district, tier;
        public float since;
        public bool incorrect;
    }
    private static readonly List<Open> open = new List<Open>();

    /// <summary>Called when the host spawns a crime: it's watched until it's dealt with.</summary>
    public static void Track(GameObject crime, int tier)
    {
        if (crime == null || CrimeNet.IsClient) return;
        open.Add(new Open { crime = crime, tier = tier, district = Of(crime.transform.position), since = Time.time });
    }

    /// <summary>The crime was dealt with the wrong way (only cools the district half as much).</summary>
    public static void MarkIncorrect(GameObject crime)
    {
        if (crime == null) return;
        foreach (Open o in open)
            if (o.crime == crime) o.incorrect = true;
    }

    /// <summary>An officer (or anything else) cooled a district directly.</summary>
    public static void Cool(int district, float amount)
    {
        if (CrimeNet.IsClient || district < 0 || district >= Count) return;
        Load();
        SetHeat(district, heat[district] - amount);
    }

    private static void SetHeat(int d, float value)
    {
        heat[d] = Mathf.Clamp(value, 0f, 100f);
        if (heat[d] <= 0f && !cleaned[d] && unlocked[d])
        {
            cleaned[d] = true;
            int bonus = CleanedUpBonus[d];
            if (LocalPlayer.Data != null) LocalPlayer.Data.AddCredits(bonus);
            MultiplayerToast.Show(Names[d] + " is CLEANED UP!  +$" + bonus + "!");
            dirty = true;
        }
    }

    /// <summary>Testing (dev console): every district open and Cleaned Up, with its bonus.</summary>
    public static void DebugCleanAll()
    {
        if (CrimeNet.IsClient) return;
        Load();
        for (int d = 0; d < Count; d++)
        {
            unlocked[d] = true;
            SetHeat(d, 0f);
        }
        dirty = true;
        SaveNow();
    }

    // ---------------------------------------------------------------- Ticking (host)

    private static bool dirty;
    private static float saveTimer;

    /// <summary>On-duty officers assigned to a district (they stop its Heat drifting up).</summary>
    public static System.Func<int, int> OfficersIn = PoliceBots.OnDutyIn;

    public static void Tick(float dt)
    {
        if (CrimeNet.IsClient) return;
        Load();

        // Crimes that are gone were dealt with
        for (int i = open.Count - 1; i >= 0; i--)
        {
            Open o = open[i];
            if (o.crime == null)
            {
                float cool = ClearHeat[Mathf.Clamp(o.tier, 1, 3)] * (o.incorrect ? 0.5f : 1f);
                SetHeat(o.district, heat[o.district] - cool);
                open.RemoveAt(i);
                dirty = true;
                continue;
            }
            if (Time.time - o.since > OpenCrimeGrace)
                SetHeat(o.district, heat[o.district] + OpenCrimePerMinute * dt / 60f);
        }

        for (int d = 0; d < Count; d++)
        {
            if (!unlocked[d]) continue;
            if (heat[d] < DriftTarget && OfficersIn(d) == 0)
                SetHeat(d, Mathf.Min(DriftTarget, heat[d] + DriftPerMinute * dt / 60f));
        }

        // Next district opens up
        for (int d = 1; d < Count; d++)
            if (CanUnlock(d))
            {
                unlocked[d] = true;
                dirty = true;
                MultiplayerToast.Show(Names[d] + " (" + Themes[d] + ") is now on your beat. Expect tougher crimes.");
            }

        saveTimer -= dt;
        if (dirty && saveTimer <= 0f)
        {
            saveTimer = 10f;
            dirty = false;
            SaveNow();
        }
        Precinct.PublishLocal();
    }

    /// <summary>How likely a crime is to pick this district (hotter = busier). 0 if locked.</summary>
    public static float SpawnWeight(int d, int tier)
    {
        if (!IsUnlocked(d) || tier > MaxTier[d]) return 0f;
        return 10f + Heat(d);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) =>
        {
            if (mode == LoadSceneMode.Additive) return;
            boxes = null;
            parts = null;
            open.Clear();
            if (dirty) { dirty = false; SaveNow(); }
            loaded = false; // pick up a reset or a different save
        };
    }
}
