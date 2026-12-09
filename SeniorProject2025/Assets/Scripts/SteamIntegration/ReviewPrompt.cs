using UnityEngine;
#if !DISABLESTEAMWORKS
using Steamworks;
#endif

/// <summary>
/// Asks for a Steam review once, on the crime-stopped card the first time you reach level 3 (a good
/// moment, right after a level up). Never asks again, whatever you pick.
/// </summary>
public static class ReviewPrompt
{
    private const string Url = "https://store.steampowered.com/recommended/recommendgame/3757830";
    private const string AskedKey = "ReviewAsked";
    private const int AskAtLevel = 3;

    public static bool ShouldAsk(int oldLevel, int newLevel) =>
        PlayerPrefs.GetInt(AskedKey, 0) == 0 && newLevel > oldLevel && newLevel >= AskAtLevel;

    public static void MarkAsked()
    {
        PlayerPrefs.SetInt(AskedKey, 1);
        PlayerPrefs.Save();
    }

    /// <summary>Opens the review page (in the Steam overlay when the game runs through Steam).</summary>
    public static void Open()
    {
        MarkAsked();
#if !DISABLESTEAMWORKS
        if (SteamInvites.Available)
        {
            SteamFriends.ActivateGameOverlayToWebPage(Url);
            return;
        }
#endif
        Application.OpenURL(Url);
    }
}
