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
        "tierThreeCrime"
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
