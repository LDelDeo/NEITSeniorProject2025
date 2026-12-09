using UnityEngine;

/// <summary>
/// Police ranks from your level, each with a passive perk that stays once you reach it:
///   Officer (1), Detective (5): faster reloads, Sergeant (10): half-price medical bills,
///   Chief (15): better casino odds (roulette and slots).
/// Promotions pop up as a message when you level into a new rank.
/// </summary>
public static class Ranks
{
    public enum Rank { Officer, Detective, Sergeant, Chief }

    public const int DetectiveLevel = 5;
    public const int SergeantLevel = 10;
    public const int ChiefLevel = 15;

    public const float DetectiveReloadSpeed = 1.35f;
    public const float SergeantMedicalDiscount = 0.5f;
    public const float ChiefRouletteWinChance = 0.55f;
    public const float ChiefSlotsBonusChance = 0.15f;

    public static Rank For(int level) =>
        level >= ChiefLevel ? Rank.Chief :
        level >= SergeantLevel ? Rank.Sergeant :
        level >= DetectiveLevel ? Rank.Detective : Rank.Officer;

    public static int Level => Mathf.Max(1, GameSave.GetInt("Level", 1));
    public static Rank Current => For(Level);

    public static string Name(Rank r) => r.ToString();

    public static string PerkText(Rank r)
    {
        switch (r)
        {
            case Rank.Detective: return "Faster reloads";
            case Rank.Sergeant: return "Medical bills half price";
            case Rank.Chief: return "Better casino odds";
            default: return "";
        }
    }

    public static bool FastReload => Current >= Rank.Detective;
    public static bool MedicalDiscount => Current >= Rank.Sergeant;
    public static bool CasinoLuck => Current >= Rank.Chief || Races.CasinoLuck; // goblins get it too

    public static int MedicalBillCost(int baseCost) =>
        MedicalDiscount ? Mathf.RoundToInt(baseCost * (1f - SergeantMedicalDiscount)) : baseCost;

    /// <summary>Called after a level up: announces a promotion if you reached a new rank.</summary>
    public static void CheckPromotion(int oldLevel, int newLevel)
    {
        Rank before = For(oldLevel), after = For(newLevel);
        if (after > before)
            MultiplayerToast.Show("PROMOTED TO " + Name(after).ToUpper() + "!  Perk: " + PerkText(after));
    }

    /// <summary>Your rank and every perk you have, for the pause menu.</summary>
    public static string Summary()
    {
        Rank r = Current;
        string s = "<b>" + Name(r).ToUpper() + "</b>";
        for (Rank p = Rank.Detective; p <= r; p++)
            s += "\n<size=80%>+ " + PerkText(p) + "</size>";
        if (r < Rank.Chief)
        {
            int next = r == Rank.Officer ? DetectiveLevel : r == Rank.Detective ? SergeantLevel : ChiefLevel;
            s += "\n<size=70%><color=#BBBBBB>Next: " + Name(r + 1) + " at level " + next + "</color></size>";
        }
        return s;
    }
}
