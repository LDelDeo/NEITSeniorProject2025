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
    public Vector2Int tierOneCreditsRange = new Vector2Int(35, 55); // was 20-35
    public Vector2Int tierTwoCreditsRange = new Vector2Int(130, 180); // was 80-120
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
            Credits = Mathf.RoundToInt(Credits * CityEvents.CreditMultiplier(tier) * Station.PayMultiplier); // holding cells
            float twist = CrimeModifier.PayMultiplier(crime); // Rush Job, Armored, Clean Sweep...
            XP = Mathf.RoundToInt(XP * twist);
            Credits = Mathf.RoundToInt(Credits * twist);
        }
        if (Incorrect)
            Districts.MarkIncorrect(crime); // only cools the district half as much

        recentStop = new Stop { xp = XP, credits = Credits, incorrect = Incorrect, tier = tier, frame = Time.frameCount };
        hasRecentStop = true;

        // Crime feed in the chat, from the police department (only the one who stopped it sends it)
        if (applyCityEvent)
            Announce(XP, Credits, Incorrect, tier, crime);

        // Online: a crime unlocked by a higher-level teammate only pays you once you reach its level
        // (your helpers still get the reward recorded above)
        if (crime != null && CrimeNet.IsUnderLevel(crime, out int needed))
        {
            MultiplayerToast.Show("You need level " + needed + " to get paid for this crime");
            return;
        }

        if (!Incorrect && crime != null) Completion.MarkCleared(CrimeName(crime, tier)); // save completion: every crime type once
        ShiftStats.Crimes++;
        if (!Incorrect && tier <= 2)
            ShiftStats.Arrests++;
        ShiftStats.Credits += Credits;
        ShiftStats.XP += XP;

        // The moment it's over: a "case closed" sting (the results card brings its own jingle after)
        Juice.CrimeCleared(Incorrect);

        // You just took down the last enemy (or cuffed the suspect): a moment of slow motion before
        // the results. Single player only, so time never runs differently for teammates.
        bool arrest = Time.unscaledTime - Juice.LastArrestTime < 0.75f;
        if (!MultiplayerSession.IsOnline && !Incorrect && !PauseMenu.IsPausedNow
            && (arrest || tier >= 2 && Time.unscaledTime - ShiftStats.LastKillTime < 0.75f))
        {
            FreezeControls();
            StartCoroutine(SlowMotionThen(arrest ? 0.5f : SlowSeconds, () => ShowStop(XP, Credits, Incorrect, tier, crime)));
            return;
        }
        ShowStop(XP, Credits, Incorrect, tier, crime);
    }

    private const float SlowScale = 0.25f;
    private const float SlowSeconds = 1.1f;  // real seconds
    private const float RecoverSeconds = 0.35f;

    private IEnumerator SlowMotionThen(float seconds, System.Action then)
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
        yield return new WaitForSecondsRealtime(seconds);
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
        // In the car you stay in the car; it rolls to a stop behind the card (CarController.HoldCars)
        fPShooting.CancelReload();
        fPShooting.enabled = false;
        fPController.enabled = false;
        playerHUD.SetActive(false);
    }

    private void ShowStop(int XP, int Credits, bool Incorrect, int tier, GameObject crime)
    {
        // In the car you stay in the car; it rolls to a stop behind the card (CarController.HoldCars)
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

        int oldLevel = playerData.level;
        int oldXP = playerData.xp;

        bool dropped = MultiplayerSession.IsOnline && Credits > 0;
        // Coins (unless they dropped as a cash bag) and XP fly to the PROFILE card after the card
        rewardFrom = crime != null ? crime.transform.position : (Vector3?)null;
        rewardCredits = dropped || Incorrect ? 0 : Credits;
        rewardXP = XP;
        if (dropped)
            CashBags.Drop(Credits, CashBags.TakeDropPoint(crime)); // online: your cut drops at the scene, anyone can grab it
        else
            playerData.AddCredits(Credits);
        playerData.AddXP(XP);

        // The results, as a card in the HUD style
        CrimeStoppedCard.Show(new CrimeStoppedCard.Info
        {
            crime = CrimeName(crime, tier) + (Incorrect ? "" : CrimeModifier.Suffix(crime)),
            tier = tier,
            xp = XP,
            credits = Credits,
            creditsDropped = dropped,
            totalCredits = playerData.credits,
            incorrect = Incorrect,
            hint = Incorrect ? GetIncorrectHint(tier) : "",
            oldLevel = oldLevel,
            oldXP = oldXP,
            newLevel = playerData.level,
            newXP = playerData.xp,
            xpForLevel = playerData.GetXPRequiredForLevel,
            onClose = HandBackControls,
            pop = ScreenClip(false),
            levelUp = ScreenClip(true),
        });
    }

    // What the crime was called, for the results card
    private static string CrimeName(GameObject crime, int tier)
    {
        if (crime != null)
        {
            if (crime.GetComponent<PursuitCrime>() != null) return "Reckless Driving";
            if (crime.GetComponent<CasinoHeist>() != null) return crime.GetComponent<CasinoHeist>().Title;
            if (crime.GetComponent<StationSiege>() != null) return "Final Stand";
            string n = CrimesHud.NameForTag(crime.tag);
            if (n != "a crime") return n;
        }
        return "Tier " + CrimesHud.TierLabel(tier) + " Crime";
    }

    // The old results screen's sounds: its level-up jingle, and the pop its lines made
    private AudioClip ScreenClip(bool levelUp)
    {
        if (completionScreenPrefab == null)
            return null;
        foreach (AudioSource a in completionScreenPrefab.GetComponentsInChildren<AudioSource>(true))
            if (a.clip != null && a.gameObject.name.Contains("LevelUp") == levelUp)
                return a.clip;
        return null;
    }


    private Vector3? rewardFrom;
    private int rewardCredits, rewardXP;

    private void Announce(int xp, int credits, bool incorrect, int tier, GameObject crime)
    {
        string who = MultiplayerSession.IsOnline ? PoliceBots.PlayerName(NetworkPlayer.Local) : "You";
        if (who.Length == 0) who = "An officer";
        string what = CrimeName(crime, tier);
        what = ("AEIOU".IndexOf(char.ToUpperInvariant(what[0])) >= 0 ? "an " : "a ") + what;
        string line = incorrect
            ? who + " botched " + what + " (wrong force)"
            : who + " cleared " + what + CrimeModifier.Suffix(crime) + "  +$" + credits + "  +" + xp + " XP";
        ChatBox.AnnounceToAll(line);
    }

    // Closing the results: controls and HUD back, cursor locked again
    private void HandBackControls()
    {
        if (this == null)
            return;
        Juice.Reward(rewardFrom, rewardCredits, rewardXP);
        rewardCredits = rewardXP = 0;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        if (enterCarScript != null && enterCarScript.isInCar)
        {
            // Still driving: the car gets its controls back, the on-foot ones stay off
            if (enterCarScript.carControllerScript != null) enterCarScript.carControllerScript.enabled = true;
            return;
        }
        if (fPShooting != null) fPShooting.enabled = true;
        if (fPController != null) fPController.enabled = true;
        if (playerHUD != null) playerHUD.SetActive(true);
    }

    private static string GetIncorrectHint(int tier)
    {
        switch (tier)
        {
            case 1: return "Tier 1 Crimes Are Completed Correctly Without the Use of Weapons, Try Catching Up to Your Target and Pressing [" + GameInput.Label(GameAction.Interact) + "] to Handcuff!";
            case 2: return "Tier 2 Crimes Are Completed Correctly by Using a Non Lethal Weapon, Try Using Your Baton Instead of your Lethal Pistol!";
            default: return "";
        }
    }
}
