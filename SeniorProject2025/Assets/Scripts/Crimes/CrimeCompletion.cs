using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;

public class CrimeCompletion : MonoBehaviour
{
    [Header("Grabs")]
    public PlayerData playerData;
    public FPShooting fPShooting;
    public FPController fPController;

    [Header("References")]
    public GameObject completionScreenPrefab;
    public Transform canvasTransform;
    public GameObject playerHUD;
    public EnterCarScript enterCarScript;

    [Header("XP & Credits Amounts")]

    public int tierOneXP = 100;
    public int tierTwoXP = 250;
    public int tierThreeXP = 600;

    // Credits are rolled in a range each time (min and max, both included), so no two payouts are the same
    [Header("Credits ranges (min, max)")]
    public Vector2Int tierOneCreditsRange = new Vector2Int(20, 35);
    public Vector2Int tierTwoCreditsRange = new Vector2Int(80, 120);
    public Vector2Int tierThreeCreditsRange = new Vector2Int(600, 900); // big payday: tier 3 is where upgrades get paid for

    // Each read rolls a new amount (the crime scripts read these once when the crime is stopped)
    public int tierOneCredits => Roll(tierOneCreditsRange);
    public int tierTwoCredits => Roll(tierTwoCreditsRange);
    public int tierThreeCredits => Roll(tierThreeCreditsRange);

    private static int Roll(Vector2Int range) =>
        Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y) + 1);

    public int failedXP = 5;
    public int failedCredits = 0;

    /// <summary>The last reward handed out, so online it can be shared with the team (see CrimeNet).</summary>
    public struct Stop
    {
        public int xp, credits, tier, frame;
        public bool incorrect;
    }

    private static Stop recentStop;
    private static bool hasRecentStop;

    /// <summary>True (once) if a reward was handed out this frame, i.e. the crime ending now paid out.</summary>
    public static bool TryGetRecentStop(out Stop stop)
    {
        stop = recentStop;
        bool recent = hasRecentStop && recentStop.frame == Time.frameCount;
        hasRecentStop = false;
        return recent;
    }

    public void CrimeStopped(int XP, int Credits, bool Incorrect, int tier, GameObject crime = null, bool applyCityEvent = true)
    {
        // Double XP / Payday / Most Wanted (a teammate's share arrives already boosted)
        if (applyCityEvent && !Incorrect)
        {
            XP = Mathf.RoundToInt(XP * CityEvents.XPMultiplier);
            Credits = Mathf.RoundToInt(Credits * CityEvents.CreditMultiplier(tier));
        }

        recentStop = new Stop { xp = XP, credits = Credits, incorrect = Incorrect, tier = tier, frame = Time.frameCount };
        hasRecentStop = true;

        // Online: a crime unlocked by a higher-level teammate only pays you once you reach its level
        // (your helpers still get the reward recorded above)
        if (crime != null && CrimeNet.IsUnderLevel(crime, out int needed))
        {
            MultiplayerToast.Show("You need level " + needed + " to get paid for this crime");
            return;
        }

        ShiftStats.Crimes++;
        if (!Incorrect && tier <= 2)
            ShiftStats.Arrests++;
        ShiftStats.Credits += Credits;
        ShiftStats.XP += XP;

        // You just took down the last enemy: a moment of slow motion before the results
        if (!MultiplayerSession.IsOnline && !Incorrect && tier >= 2
            && Time.unscaledTime - ShiftStats.LastKillTime < 0.75f && !PauseMenu.IsPausedNow)
        {
            FreezeControls();
            StartCoroutine(SlowMotionThen(() => ShowStop(XP, Credits, Incorrect, tier, crime)));
            return;
        }
        ShowStop(XP, Credits, Incorrect, tier, crime);
    }

    private const float SlowScale = 0.25f;
    private const float SlowSeconds = 1.1f;  // real seconds
    private const float RecoverSeconds = 0.35f;

    private IEnumerator SlowMotionThen(System.Action then)
    {
        float baseFixed = Time.fixedDeltaTime;
        void SetScale(float scale)
        {
            if (PauseMenu.IsPausedNow)
                return; // the pause menu owns time while it's open
            Time.timeScale = scale;
            Time.fixedDeltaTime = baseFixed * scale;
        }

        SetScale(SlowScale);
        yield return new WaitForSecondsRealtime(SlowSeconds);
        for (float t = 0f; t < RecoverSeconds; t += Time.unscaledDeltaTime)
        {
            SetScale(Mathf.Lerp(SlowScale, 1f, t / RecoverSeconds));
            yield return null;
        }
        Time.fixedDeltaTime = baseFixed;
        if (!PauseMenu.IsPausedNow)
            Time.timeScale = 1f;
        then();
    }

    private void FreezeControls()
    {
        if (enterCarScript.isInCar)
            enterCarScript.ExitCar();
        fPShooting.CancelReload();
        fPShooting.enabled = false;
        fPController.enabled = false;
        playerHUD.SetActive(false);
    }

    private void ShowStop(int XP, int Credits, bool Incorrect, int tier, GameObject crime)
    {
        if (enterCarScript.isInCar)
        {
            enterCarScript.ExitCar();
        }
        fPShooting.CancelReload();

        // Hide the stim "stunned" overlay in case the crime ended mid-stim
        GameObject stimStunObj = GameObject.Find("StimStun");
        if (stimStunObj != null && stimStunObj.TryGetComponent(out Image stimStunImg))
        {
            Color color = stimStunImg.color;
            color.a = 0f;
            stimStunImg.color = color;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        fPShooting.enabled = false;
        fPController.enabled = false;

        playerHUD.SetActive(false);

        GameObject screen = Instantiate(completionScreenPrefab, canvasTransform);

        // Run the screen's animations on the screen itself, so they stop cleanly
        // if the player closes it early instead of erroring on destroyed UI
        MonoBehaviour screenRunner = screen.GetComponent<DestroyOnClick>();
        if (screenRunner == null)
            screenRunner = this;

        TMP_Text xpGained = screen.transform.Find("XPText").GetComponent<TMP_Text>();
        TMP_Text creditsGained = screen.transform.Find("CreditsText").GetComponent<TMP_Text>();
        TMP_Text totalCredits = screen.transform.Find("CompletionCreditsText").GetComponent<TMP_Text>();

        xpGained.text = "You Gained " + XP + " XP";
        creditsGained.text = "You Gained " + Credits + " Credits";


        int oldLevel = playerData.level;
        int oldXP = playerData.xp;

        if (MultiplayerSession.IsOnline && Credits > 0)
        {
            // Online: your cut drops at the scene, and anyone can grab it (see CashBags)
            CashBags.Drop(Credits, CashBags.TakeDropPoint(crime));
            creditsGained.text = "Grab Your " + Credits + " Credits!"; // same length as the usual line, so it fits
        }
        else
            playerData.AddCredits(Credits);
        playerData.AddXP(XP);

        totalCredits.text = playerData.credits.ToString();

        int newLevel = playerData.level;
        int newXP = playerData.xp;

        // Update completion screen UI
        Slider xpBar = screen.transform.Find("CompletionXPBar").GetComponent<Slider>();
        TMP_Text completionLevelText = screen.transform.Find("CompletionLevelText").GetComponent<TMP_Text>();
        TMP_Text levelUpText = screen.transform.Find("LevelUpText").GetComponent<TMP_Text>();

        if (xpBar != null)
        {
            xpBar.maxValue = playerData.xpToNextLevel;
            xpBar.value = 0;
            screenRunner.StartCoroutine(AnimateXPBar(xpBar, oldXP, newXP, playerData.xpToNextLevel, oldLevel, newLevel));
        }

        if (completionLevelText != null)
            completionLevelText.text = "Level " + playerData.level;

        if (levelUpText != null)
        {
            if (playerData.level > oldLevel)
                screenRunner.StartCoroutine(ShowLevelUpMessage(levelUpText));
        }

        TMP_Text incorrectText = screen.transform.Find("IncorrectText").GetComponent<TMP_Text>();
        incorrectText.text = Incorrect ? GetIncorrectHint(tier) : "";
    }

    private static string GetIncorrectHint(int tier)
    {
        switch (tier)
        {
            case 1: return "Tier 1 Crimes Are Completed Correctly Without the Use of Weapons, Try Catching Up to Your Target and Pressing [E] to Handcuff!";
            case 2: return "Tier 2 Crimes Are Completed Correctly by Using a Non Lethal Weapon, Try Using Your Baton Instead of your Lethal Pistol!";
            default: return "";
        }
    }

    private IEnumerator AnimateXPBar(Slider xpBar, int oldXP, int newXP, int finalMaxXP, int oldLevel, int newLevel)
    {
        float xpBarBecomesActiveAt = 5.5f;
        float waitBeforeStart = 8.0f;
        float duration = 3.75f;

        yield return new WaitForSeconds(xpBarBecomesActiveAt);

        while (!xpBar.gameObject.activeInHierarchy)
            yield return null;

        yield return null;

        xpBar.maxValue = playerData.GetXPRequiredForLevel(oldLevel);
        xpBar.value = oldXP;

        yield return new WaitForSeconds(waitBeforeStart - xpBarBecomesActiveAt);

        if (newLevel == oldLevel)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                xpBar.value = Mathf.Lerp(oldXP, newXP, t / duration);
                yield return null;
            }
            xpBar.value = newXP;
        }
        else
        {
            int currentXP = oldXP;

            for (int level = oldLevel; level < newLevel; level++)
            {
                int levelXPRequired = playerData.GetXPRequiredForLevel(level);
                xpBar.maxValue = levelXPRequired;
                xpBar.value = currentXP;

                float t = 0f;
                while (t < duration)
                {
                    t += Time.deltaTime;
                    xpBar.value = Mathf.Lerp(currentXP, levelXPRequired, t / duration);
                    yield return null;
                }

                xpBar.value = levelXPRequired;
                yield return new WaitForSeconds(0.2f);

                float resetDuration = 0.5f;
                float tReset = 0f;
                while (tReset < resetDuration)
                {
                    tReset += Time.deltaTime;
                    xpBar.value = Mathf.Lerp(levelXPRequired, 0, tReset / resetDuration);
                    yield return null;
                }

                xpBar.value = 0;
                currentXP = 0;
            }

            int finalLevelXPRequired = playerData.GetXPRequiredForLevel(newLevel);
            xpBar.maxValue = finalLevelXPRequired;
            xpBar.value = 0;

            float finalT = 0f;
            while (finalT < duration)
            {
                finalT += Time.deltaTime;
                xpBar.value = Mathf.Lerp(0, newXP, finalT / duration);
                yield return null;
            }

            xpBar.value = newXP;
        }
    }

    private IEnumerator ShowLevelUpMessage(TMP_Text levelUpText)
    {
        yield return new WaitForSeconds(11.75f);
        levelUpText.gameObject.SetActive(true);
    }

}
