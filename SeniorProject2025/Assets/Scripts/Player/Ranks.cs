using UnityEngine;

/// <summary>
/// Police ranks from your level, each with a passive perk that stays once you reach it:
///   Officer (1), Detective (5): half-price medical bills, Sergeant (10): faster reloads (the gun only
///   matters once tier 3 crimes open, so reloads were a wasted first perk),
///   Chief (15): better casino odds (roulette and slots).
/// Every rank and perk is on the CAREER screen (C, or the pause menu).
/// </summary>
public static class Ranks
{
    public enum Rank { Officer, Detective, Sergeant, Chief }

    public const int DetectiveLevel = 5;
    public const int SergeantLevel = 10;
    public const int ChiefLevel = 15;

    public const float SergeantReloadSpeed = 1.35f;
    public const float DetectiveMedicalDiscount = 0.5f;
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
            case Rank.Detective: return "Medical bills half price";
            case Rank.Sergeant: return "Faster reloads";
            case Rank.Chief: return "Better casino odds";
            default: return "";
        }
    }

    public static bool FastReload => Current >= Rank.Sergeant;
    public static bool MedicalDiscount => Current >= Rank.Detective;
    public static bool CasinoLuck => Current >= Rank.Chief || Races.CasinoLuck; // elves get it too

    public static int MedicalBillCost(int baseCost) =>
        MedicalDiscount ? Mathf.RoundToInt(baseCost * (1f - DetectiveMedicalDiscount)) : baseCost;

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
