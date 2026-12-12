using UnityEngine;

/// <summary>
/// One place for what each upgrade level does and costs, so the upgrade store and the game agree.
/// Levels are saved in PlayerPrefs ("GunLevel", "BatonLevel", "HealthLevel", "AmmoLevel").
/// The first three levels of gun and baton damage are the same as before; past that they keep
/// scaling. Costs start low (50) and climb so the top levels take tier 3 money.
/// </summary>
public static class UpgradeLevels
{
    public const int MaxDamageLevel = 10;
    public const int MaxHealthLevel = 10;
    public const int MaxAmmoLevel = 50; // was 99 (a 214-round magazine was overkill)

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
        Mathf.Round((BaseMaxHealth + HealthPerLevel * Mathf.Clamp(level, 0, MaxHealthLevel)) * Races.ActiveHealthMultiplier); // co-op: orcs tougher, goblins frailer

    /// <summary>
    /// Cost of buying the next level of a damage or health upgrade. Cheap to get going (a couple of
    /// tier 1 crimes buys the first level), then it climbs so the last few levels take tier 3 money:
    /// 50, 100, 175, 275, 400, 600, 850, 1,200, 1,650, 2,250 (7,550 for a whole branch).
    /// </summary>
    private static readonly int[] Costs = { 50, 100, 175, 275, 400, 600, 850, 1200, 1650, 2250 };

    public static int Cost(int currentLevel) => Costs[Mathf.Clamp(currentLevel, 0, Costs.Length - 1)];

    /// <summary>Ammo has 50 small levels: 50 for the first, then 20 more for each one after.</summary>
    public static int AmmoCost(int currentLevel) => 50 + 20 * Mathf.Max(0, currentLevel);

    /// <summary>The ammo level, capped. A save from when ammo went to 99 is brought down to the new cap
    /// once, and the levels past it are refunded.</summary>
    public static int AmmoLevel
    {
        get
        {
            int saved = GameSave.GetInt("AmmoLevel", 0);
            if (saved > MaxAmmoLevel)
            {
                int refund = 0;
                for (int l = MaxAmmoLevel; l < saved; l++)
                    refund += AmmoCost(l);
                GameSave.SetInt("AmmoLevel", MaxAmmoLevel);
                if (LocalPlayer.Data != null)
                {
                    LocalPlayer.Data.AddCredits(refund);
                    MultiplayerToast.Show("Ammo upgrades now stop at level " + MaxAmmoLevel + ". Refunded $" + refund.ToString("N0") + ".");
                }
                else
                    GameSave.SetInt("Credits", (int)System.Math.Min((long)GameSave.GetInt("Credits", 0) + refund, int.MaxValue));
                GameSave.Save();
                saved = MaxAmmoLevel;
            }
            return Mathf.Clamp(saved, 0, MaxAmmoLevel);
        }
    }
}
