using UnityEngine;

/// <summary>
/// One place for what each upgrade level does and costs, so the upgrade store and the game agree.
/// Levels are saved in PlayerPrefs ("GunLevel", "BatonLevel", "HealthLevel", "AmmoLevel").
/// The first three levels of gun and baton damage are the same as before; past that they keep
/// scaling, with costs that climb steeply so the top levels take tier 3 money.
/// </summary>
public static class UpgradeLevels
{
    public const int MaxDamageLevel = 10;
    public const int MaxHealthLevel = 10;
    public const int MaxAmmoLevel = 99;

    public const float BaseMaxHealth = 200f;
    public const float HealthPerLevel = 30f; // level 10 = 500 HP

    public static int GunLevel => Mathf.Clamp(GameSave.GetInt("GunLevel", 0), 0, MaxDamageLevel);
    public static int BatonLevel => Mathf.Clamp(GameSave.GetInt("BatonLevel", 0), 0, MaxDamageLevel);
    public static int HealthLevel => Mathf.Clamp(GameSave.GetInt("HealthLevel", 0), 0, MaxHealthLevel);

    /// <summary>Gun damage multiplier: 1, 1.5, 2, 2.5 ... 6 at level 10.</summary>
    public static float GunDamage(int level) => 1f + 0.5f * Mathf.Clamp(level, 0, MaxDamageLevel);

    /// <summary>Baton damage multiplier: 1, 2, 3, 4 ... 11 at level 10.</summary>
    public static float BatonDamage(int level) => 1f + Mathf.Clamp(level, 0, MaxDamageLevel);

    /// <summary>Max health: 200, 230, 260 ... 500 at level 10.</summary>
    public static float MaxHealth(int level) =>
        Mathf.Round((BaseMaxHealth + HealthPerLevel * Mathf.Clamp(level, 0, MaxHealthLevel)) * Races.HealthMultiplier(Races.Current)); // orcs tougher, goblins frailer

    /// <summary>
    /// Cost of buying the next level of a damage or health upgrade: 300, 400, 500 like before,
    /// then 750, 1300, 2150, 3300 ... 9900 for the last one.
    /// </summary>
    public static int Cost(int currentLevel)
    {
        int cost = 300 + 100 * currentLevel;
        if (currentLevel >= 3)
        {
            int past = currentLevel - 2;
            cost += 150 * past * past;
        }
        return cost;
    }

    /// <summary>Ammo keeps its old gentle cost, since it has 99 small levels.</summary>
    public static int AmmoCost(int currentLevel) => 300 + 100 * currentLevel;
}
