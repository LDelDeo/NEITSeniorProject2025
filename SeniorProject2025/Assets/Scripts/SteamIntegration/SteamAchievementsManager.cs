using System.Collections.Generic;
using UnityEngine;
using Steamworks;

public class SteamAchievementsManager : MonoBehaviour
{
    private static SteamAchievementsManager instance;

    // Achievements already unlocked this session, so repeated calls are free.
    private static readonly HashSet<string> unlockedThisSession = new HashSet<string>();

    private const string MetaAchievement = "hundredPercent";

    // Every achievement except the meta one.
    private static readonly string[] AllAchievements =
    {
        "tierOneCrime",
        "hitPerson",
        "level15",
        "roulette",
        "oneMillion",
        "paintWeapon",
        "vick",
        "maxLethal",
        "truck",
        "jackpot",
        "tierTwoCrime",
        "tierThreeCrime",
        // Co-op, officers, upgrades and the silly ones (create these in Steamworks with these IDs)
        "secondWind",      // get revived by a teammate
        "guardianAngel",   // revive 10 teammates
        "lookHere",        // ping 100 things for your squad
        "badBeat",         // lose $10,000 at blackjack (in total)
        "frequentFlyer",   // pay 10 medical bills
        "fullSquad",       // hire all three officers
        "dressCode",       // change an officer's look
        "splitTheBill",    // get a share of a teammate's officer's pay
        "fullyLoaded",     // max every branch of the skill tree
        "pursuitBust",     // bust a getaway car
        "heistStopped"     // stop the casino heist
    };

    void Awake()
    {
        if (instance == null)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else if (instance != this)
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Safe to call from anywhere, as often as you like. Does nothing if Steam isn't running
    /// (e.g. in the editor) and skips achievements that are already unlocked.
    /// </summary>
    public static void Unlock(string achievementID)
    {
        if (unlockedThisSession.Contains(achievementID))
            return;

        if (!SteamManager.Initialized)
            return;

        if (SteamUserStats.GetAchievement(achievementID, out bool alreadyAchieved) && alreadyAchieved)
        {
            unlockedThisSession.Add(achievementID);
            return;
        }

        if (!SteamUserStats.SetAchievement(achievementID))
        {
            Debug.LogWarning("Failed to unlock achievement: " + achievementID);
            return;
        }

        unlockedThisSession.Add(achievementID);
        SteamUserStats.StoreStats();
        Debug.Log("Achievement unlocked: " + achievementID);

        if (achievementID != MetaAchievement)
            CheckForMetaAchievement();
    }

    /// <summary>
    /// Adds to a saved counter (e.g. revives, money lost at blackjack) and unlocks the achievement
    /// once it reaches the goal. The counter is kept even without Steam, so it unlocks later.
    /// </summary>
    public static void Count(string counter, int amount, int goal, string achievementID)
    {
        string key = "Stat_" + counter;
        int total = GameSave.GetInt(key, 0) + amount;
        GameSave.SetInt(key, total);
        GameSave.Save();
        if (total >= goal)
            Unlock(achievementID);
    }

    // Kept so existing callers and inspector events keep working.
    public void UnlockAchievement(string achievementID)
    {
        Unlock(achievementID);
    }

    private static void CheckForMetaAchievement()
    {
        foreach (string ach in AllAchievements)
        {
            SteamUserStats.GetAchievement(ach, out bool achieved);
            if (!achieved)
                return;
        }

        Unlock(MetaAchievement);
    }
}
