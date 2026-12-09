using UnityEngine;

/// <summary>
/// Playable races, picked in the character customiser (RACE tab). Each has its own skin tones and
/// stats. Saved with your look and seen by teammates in co-op. The stat boosts only count online
/// (co-op): in single player every race plays like a human.
///   Human:  balanced.
///   Elf:    -10% health, +10% speed, better casino odds.
///   Orc:    +30% health, -10% speed, +25% baton damage.
///   Goblin: -25% health, +20% speed, 15% faster reloads.
/// </summary>
public static class Races
{
    public enum Race { Human, Elf, Orc, Goblin }

    public static readonly string[] Names = { "Human", "Elf", "Orc", "Goblin" };
    public static readonly string[] Blurbs =
    {
        "Balanced",
        "-10% health, +10% speed, better casino odds",
        "+30% health, -10% speed, harder baton hits",
        "-25% health, +20% speed, faster reloads",
    };

    public const string Key = "LookRace";

    public static Race Current
    {
        get => (Race)Mathf.Clamp(GameSave.GetInt(Key, 0), 0, Names.Length - 1);
        set { GameSave.SetInt(Key, (int)value); GameSave.Save(); }
    }

    // ---------------------------------------------------------------- Stats

    public static float HealthMultiplier(Race r) =>
        r == Race.Orc ? 1.3f : r == Race.Elf ? 0.9f : r == Race.Goblin ? 0.75f : 1f;

    public static float SpeedMultiplier(Race r) =>
        r == Race.Orc ? 0.9f : r == Race.Elf ? 1.1f : r == Race.Goblin ? 1.2f : 1f;

    public static float ReloadMultiplier(Race r) => r == Race.Goblin ? 1.15f : 1f;
    public static float BatonMultiplier(Race r) => r == Race.Orc ? 1.25f : 1f;
    public static bool HasCasinoLuck(Race r) => r == Race.Elf;

    /// <summary>Race stats only apply online; single player is the same for every race.</summary>
    public static bool StatsActive => MultiplayerSession.IsOnline;

    // What the game actually uses (1 / no luck in single player)
    public static float ActiveHealthMultiplier => StatsActive ? HealthMultiplier(Current) : 1f;
    public static float ActiveSpeedMultiplier => StatsActive ? SpeedMultiplier(Current) : 1f;
    public static float ReloadSpeedMultiplier => StatsActive ? ReloadMultiplier(Current) : 1f;
    public static float BatonDamageMultiplier => StatsActive ? BatonMultiplier(Current) : 1f;
    public static bool CasinoLuck => StatsActive && HasCasinoLuck(Current);

    // ---------------------------------------------------------------- Skin tones (per race)

    private static readonly Color[] OrcSkins = { default, new Color(0.60f, 0.12f, 0.10f), new Color(0.25f, 0.10f, 0.32f) };
    private static readonly string[] OrcSkinNames = { "Green", "Red", "Dark Purple" };

    // Goblins are the elf model painted green; Standard is the goblin enemies' green
    public static readonly Color GoblinStandard = new Color(0.083f, 0.464f, 0.038f);
    private static readonly Color[] GoblinSkins =
    {
        default, new Color(0.35f, 0.70f, 0.10f), new Color(0.25f, 0.38f, 0.12f), new Color(0.40f, 0.45f, 0.15f),
        new Color(0.12f, 0.30f, 0.18f), new Color(0.55f, 0.75f, 0.45f), new Color(0.05f, 0.22f, 0.05f),
    };
    private static readonly string[] GoblinSkinNames = { "Goblin Green", "Lime", "Moss", "Olive", "Swamp", "Pale", "Dark" };

    /// <summary>The skin tones for a race (entry 0 is that race's standard look).</summary>
    public static Color[] Skins(Race r) =>
        r == Race.Orc ? OrcSkins : r == Race.Goblin ? GoblinSkins : OfficerLook.Skins;

    public static string[] SkinNames(Race r) =>
        r == Race.Orc ? OrcSkinNames : r == Race.Goblin ? GoblinSkinNames : OfficerLook.SkinNames;

    /// <summary>A colour for the race in lists (its standard skin).</summary>
    public static Color Swatch(Race r) =>
        r == Race.Orc ? new Color(0.26f, 0.32f, 0.26f) : r == Race.Goblin ? GoblinStandard :
        r == Race.Elf ? new Color(0.93f, 0.85f, 0.78f) : new Color(0.80f, 0.58f, 0.43f);

}
