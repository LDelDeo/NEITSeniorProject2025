using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How much of the game a single player save has done, 0-100%, read straight from the save (so it
/// works on the main menu too). Weighted parts:
///   Rank (level 15, Chief)            20
///   Districts cleaned up (all 4)      20
///   Final Stand survived               5
///   Station fully upgraded            10
///   Skill tree (each branch maxed)    15
///   Every crime type stopped once     10
///   Officers hired (all 3)             5
///   Cars owned (all 5)                 5
///   Weapon camos owned (all 11)        5
///   Shield colours owned (all 8)       5
/// (Districts used to count when opened as well as cleaned up; only cleaning them up counts now.)
/// </summary>
public static class Completion
{
    public struct Part
    {
        public string name;
        public int have, of;
        public float weight;
        public float Fraction => of <= 0 ? 0f : Mathf.Clamp01((float)have / of);
    }

    // Every crime type, by the name the results card uses
    public static readonly string[] CrimeTypes =
    {
        "Illegal Parking", "Graffiti", "Vandalism", "Street Fight", "Drug Deal",
        "Armed Robbery", "Bomb Plant", "Reckless Driving", "Casino Heist",
    };

    private static readonly string[] Cars = { "Law Cruiser", "DelDeau X1", "Hanna-R7", "Morgane GT3", "Colette V9" };
    private static readonly string[] Camos =
    {
        "Default", "Sky Blue", "Matte Lime", "Peony Pink", "Gloss Red", "Magic Purple",
        "Deep Space", "Alien", "Mustafar", "Galaxy", "Dark Vortex",
    };

    private const string ClearedPrefix = "CrimeTypeCleared_";

    /// <summary>Remember that this kind of crime has been stopped at least once.</summary>
    public static void MarkCleared(string crimeName)
    {
        if (System.Array.IndexOf(CrimeTypes, crimeName) < 0) return;
        if (GameSave.GetInt(ClearedPrefix + crimeName, 0) == 1) return;
        GameSave.SetInt(ClearedPrefix + crimeName, 1);
    }

    public static List<Part> Parts()
    {
        var parts = new List<Part>();
        void Add(string name, int have, int of, float weight) => parts.Add(new Part { name = name, have = have, of = of, weight = weight });

        Add("Levels gained", Mathf.Min(GameSave.GetInt("Level", 1), Ranks.ChiefLevel) - 1, Ranks.ChiefLevel - 1, 20f);

        int cleaned = 0;
        for (int d = 0; d < Districts.Count; d++)
            if (Districts.IsCleanedUp(d)) cleaned++;
        Add("Districts cleaned up", cleaned, Districts.Count, 20f);
        Add("Final Stand survived", StationSiege.Won ? 1 : 0, 1, 5f);

        Add("Station", Station.Level - 1, Station.MaxLevel - 1, 10f);

        // Each branch counts the same (ammo has many small levels)
        float tree = (UpgradeLevels.GunLevel / (float)UpgradeLevels.MaxDamageLevel
                      + UpgradeLevels.BatonLevel / (float)UpgradeLevels.MaxDamageLevel
                      + UpgradeLevels.HealthLevel / (float)UpgradeLevels.MaxHealthLevel
                      + UpgradeLevels.AmmoLevel / (float)UpgradeLevels.MaxAmmoLevel) / 4f;
        Add("Skill tree", Mathf.RoundToInt(tree * 100f), 100, 15f);

        int types = 0;
        foreach (string c in CrimeTypes)
            if (GameSave.GetInt(ClearedPrefix + c, 0) == 1) types++;
        Add("Crime types stopped", types, CrimeTypes.Length, 10f);

        int hired = 0;
        for (int t = 1; t <= PoliceBots.Tiers; t++)
            if (PoliceBots.IsHired(t)) hired++;
        Add("Officers hired", hired, PoliceBots.Tiers, 5f);

        int cars = 0;
        foreach (string c in Cars)
            if (GameSave.GetInt("Car_Purchased_" + c, 0) == 1) cars++;
        Add("Cars owned", Mathf.Max(cars, 1), Cars.Length, 5f); // the cruiser is free

        int camos = 0;
        foreach (string c in Camos)
            if (GameSave.GetInt("Camo_Purchased_" + c, 0) == 1) camos++;
        Add("Weapon camos", Mathf.Max(camos, 1), Camos.Length, 5f); // the default is free

        Add("Shield colours", ShieldColors.OwnedCount(), ShieldColors.Count, 5f); // the standard one is free

        return parts;
    }

    /// <summary>Total completion, 0-100.</summary>
    public static int Percent()
    {
        float sum = 0f, weights = 0f;
        foreach (Part p in Parts())
        {
            sum += p.Fraction * p.weight;
            weights += p.weight;
        }
        return weights <= 0f ? 0 : Mathf.FloorToInt(sum / weights * 100f); // 100% only when it's all done
    }
}
