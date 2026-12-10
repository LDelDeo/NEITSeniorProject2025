using UnityEngine;

/// <summary>
/// Your police station's level (1-5). Upgrading costs credits and needs a player level; each level
/// adds officer slots, opens the next district (together with that district's Heat) and adds a perk.
/// Online, the host's station is the squad's station.
/// </summary>
public static class Station
{
    public const int MaxLevel = 5;

    public static readonly string[] Names = { "", "Rookie Office", "Precinct", "Division HQ", "Metro HQ", "City Command" };
    private static readonly int[] Costs = { 0, 0, 600, 2000, 6000, 15000 };
    private static readonly int[] PlayerLevels = { 0, 1, 2, 4, 6, 8 };
    private static readonly int[] Slots = { 0, 1, 2, 3, 4, 6 };
    public static readonly string[] Perks =
    {
        "",
        "1 officer slot. Hannara is your beat.",
        "2 officer slots. Opens DelDedria.",
        "3 officer slots. Opens Morgatelis.",
        "4 officer slots. Opens Colezaria. Holding cells: +20% pay for crimes you stop.",
        "6 officer slots. Officers work twice as fast.",
    };

    /// <summary>The station annex room each level opens (see StationAnnex).</summary>
    public static readonly string[] Rooms = { "", "", "Briefing Room", "Armory", "Holding Cells", "Command Center" };

    /// <summary>Extra pay for crimes you stop yourself (holding cells, level 4).</summary>
    public static float PayMultiplier => Level >= 4 ? 1.2f : 1f;
    /// <summary>How quickly officers finish a scene (level 5 halves it).</summary>
    public static float OfficerWorkMultiplier => Level >= 5 ? 0.5f : 1f;

    public static int Level
    {
        get
        {
            if (Precinct.UseRemote) return Precinct.RemoteStation;
            return Mathf.Clamp(GameSave.GetInt("StationLevel", 1), 1, MaxLevel);
        }
    }

    public static int OfficerSlots => Slots[Level];
    public static int SlotsAt(int level) => Slots[Mathf.Clamp(level, 1, MaxLevel)];
    public static int CostOf(int level) => Costs[Mathf.Clamp(level, 1, MaxLevel)];
    public static int PlayerLevelFor(int level) => PlayerLevels[Mathf.Clamp(level, 1, MaxLevel)];
    /// <summary>The station level a district needs (Hannara 1, DelDedria 2, ...).</summary>
    public static int LevelForDistrict(int district) => district + 1;

    /// <summary>Why the next upgrade can't be bought right now ("" if it can).</summary>
    public static string UpgradeBlocker(PlayerData data)
    {
        if (Level >= MaxLevel) return "Fully upgraded";
        int next = Level + 1;
        if (data == null) return "";
        if (data.level < PlayerLevelFor(next)) return "Needs player level " + PlayerLevelFor(next);
        if (data.credits < CostOf(next)) return "Needs $" + CostOf(next);
        return "";
    }

    public static bool TryUpgrade(PlayerData data)
    {
        if (data == null || UpgradeBlocker(data) != "")
            return false;
        int next = Level + 1;
        data.SpendCredits(CostOf(next));

        // A teammate: pay here, the host's game raises the squad's station (and refunds if someone
        // else beat you to it)
        if (Precinct.UseRemote)
        {
            NetworkPlayer me = NetworkPlayer.Local;
            if (me == null || !me.IsSpawned)
            {
                data.AddCredits(CostOf(next));
                return false;
            }
            me.StationUpgradeRpc(next, CostOf(next));
            GameSave.Save();
            return true;
        }

        GameSave.SetInt("StationLevel", next);
        GameSave.Save();
        Precinct.PublishLocal();
        if (MultiplayerSession.IsOnline && NetworkPlayer.Local != null && NetworkPlayer.Local.IsSpawned)
            NetworkPlayer.Local.StationUpgradedRpc(next, MultiplayerSession.PlayerName);
        else
            MultiplayerToast.Show("Station upgraded to " + Names[next] + "!");
        return true;
    }

    /// <summary>Host: a teammate paid for the next level. False if it's no longer the next one.</summary>
    public static bool ApplyRemoteUpgrade(int toLevel)
    {
        if (toLevel != Level + 1 || toLevel > MaxLevel)
            return false;
        GameSave.SetInt("StationLevel", toLevel);
        GameSave.Save();
        Precinct.PublishLocal();
        return true;
    }

    /// <summary>Old saves: give at least this level for free.</summary>
    public static void GrantAtLeast(int level)
    {
        if (GameSave.GetInt("StationLevel", 1) < level)
            GameSave.SetInt("StationLevel", Mathf.Clamp(level, 1, MaxLevel));
    }

    public static void ForgetSave() => GameSave.DeleteKey("StationLevel");
}
