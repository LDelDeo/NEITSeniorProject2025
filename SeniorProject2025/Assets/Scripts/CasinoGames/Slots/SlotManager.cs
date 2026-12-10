using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SlotMachineManager : MonoBehaviour
{
    [Header("UI")]
    public TMP_Text creditsText;
    public TMP_Text betText;
    public TMP_Text winText;

    public Button spinButton;
    public Button maxBetButton;
    public Button resetBetButton;
    public Button increaseBetButton;
    public Button decreaseBetButton;

    [Header("Reels")]
    public Image[] reelImages; // 4 Images for reels
    public Sprite[] symbolSprites; // Clear symbol sprites
    public Sprite[] blurredSprites; // Blurred versions (same order/length)
    public int[] payouts; // Multipliers for each symbol index

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip spinClip;
    public AudioClip winClip;
    public AudioClip jackpotClip;

    [Header("Player")]
    public PlayerData playerData;

    private int currentBet = 10;
    private Coroutine currentSpinRoutine;
    private Coroutine creditAnimationRoutine;
    private bool isSpinning = false;

    private const int MinBet = 10;
    private const int BetStep = 10;
    private const int ReelCount = 4;

    void Start()
    {
        spinButton.onClick.AddListener(Spin);
        maxBetButton.onClick.AddListener(() => SetMaxBet());
        resetBetButton.onClick.AddListener(() => SetResetBet());
        increaseBetButton.onClick.AddListener(() => AdjustBet(+BetStep));
        decreaseBetButton.onClick.AddListener(() => AdjustBet(-BetStep));

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // PlayerData reads the save in its own Start, which can run after this one: the machine
        // then showed CREDITS: 0 until the first bet
        if (playerData != null)
            playerData.credits = GameSave.GetInt("Credits", playerData.credits);

        // The reels started as blank white boxes until the first spin
        if (reelImages != null && symbolSprites != null && symbolSprites.Length > 0)
            foreach (Image reel in reelImages)
                if (reel != null && reel.sprite == null)
                    reel.sprite = symbolSprites[Random.Range(0, symbolSprites.Length)];
        UpdateUI();
    }

    public void ExitGame()
    {
        SceneHelper.SaveAndLoadScene("MainScene");
        //LoadingScreenManager.Instance.LoadSceneWithLoadingScreen("MainScene");
    }

    void AdjustBet(int delta)
    {
        currentBet = Mathf.Clamp(currentBet + delta, MinBet, Mathf.Max(MinBet, playerData.credits));
        UpdateUI();
    }

    void SetMaxBet()
    {
        currentBet = Mathf.Max(MinBet, playerData.credits);
        UpdateUI();
    }

    void SetResetBet()
    {
        currentBet = MinBet;
        UpdateUI();
    }

    void Spin()
    {
        // Check before disabling the button, otherwise a failed spin locked it forever
        if (isSpinning || currentBet <= 0 || playerData.credits < currentBet)
        {
            if (!isSpinning)
                winText.text = "NOT ENOUGH CREDITS";
            return;
        }

        spinButton.interactable = false;
        playerData.SpendCredits(currentBet);
        winText.text = "WIN: 0";
        isSpinning = true;

        audioSource.Stop();
        audioSource.clip = spinClip;
        audioSource.loop = true;
        audioSource.Play();

        currentSpinRoutine = StartCoroutine(SpinAllReels());
        UpdateUI();
    }

    IEnumerator SpinAllReels()
    {
        int[] rollResult = new int[ReelCount];
        Coroutine[] spinCoroutines = new Coroutine[ReelCount];

        for (int i = 0; i < ReelCount; i++)
            spinCoroutines[i] = StartCoroutine(SpinReel(i, 1f + i * 0.2f, rollResult));

        for (int i = 0; i < ReelCount; i++)
            yield return spinCoroutines[i];

        yield return new WaitForSeconds(0.2f);

        audioSource.Stop();
        audioSource.loop = false;


        bool allMatch = true;
        for (int i = 1; i < ReelCount; i++)
        {
            if (rollResult[i] != rollResult[0])
            {
                allMatch = false;
                break;
            }
        }

        int winAmount = 0;
        if (allMatch)
        {
            int matchedIndex = rollResult[0];
            bool isJackpot = matchedIndex == payouts.Length - 1;
            winAmount = currentBet * payouts[matchedIndex];

            // Add (and save) the winnings right away; the counter animation is just visual.
            // Previously the win only went into memory, so it was lost when leaving the casino.
            int creditsBefore = playerData.credits;
            playerData.AddCredits(winAmount);

            if (creditAnimationRoutine != null)
                StopCoroutine(creditAnimationRoutine);
            creditAnimationRoutine = StartCoroutine(AnimateCreditGain(creditsBefore, playerData.credits));

            winText.text = $"WIN: {winAmount}";
            audioSource.PlayOneShot(isJackpot ? jackpotClip : winClip);

            if (isJackpot)
                SteamAchievementsManager.Unlock("jackpot");
        }
        else
        {
            winText.text = "WIN: 0";
        }
        spinButton.interactable = true;
        UpdateUI();
        isSpinning = false;
        currentSpinRoutine = null;
    }

    IEnumerator SpinReel(int reelIndex, float spinDuration, int[] resultArray)
    {
        float time = 0f;
        float speed = 0.05f;

        while (time < spinDuration)
        {
            int randIndex = Random.Range(0, blurredSprites.Length);
            reelImages[reelIndex].sprite = blurredSprites[randIndex];
            yield return new WaitForSeconds(speed);
            time += speed;
        }

        int finalIndex = Random.Range(0, symbolSprites.Length);
        // Chief perk: when every earlier reel matched, the last one sometimes lands on the match too
        if (Ranks.CasinoLuck && reelIndex == ReelCount - 1 && reelIndex > 0 && Random.value < Ranks.ChiefSlotsBonusChance)
        {
            bool earlierMatch = true;
            for (int i = 1; i < reelIndex; i++)
                earlierMatch &= resultArray[i] == resultArray[0];
            if (earlierMatch)
                finalIndex = resultArray[0];
        }
        reelImages[reelIndex].sprite = symbolSprites[finalIndex];
        resultArray[reelIndex] = finalIndex;
    }

    IEnumerator AnimateCreditGain(int startCredits, int targetCredits)
    {
        float duration = 0.75f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            int current = Mathf.RoundToInt(Mathf.Lerp(startCredits, targetCredits, t));
            creditsText.text = $"CREDITS: {current}";
            yield return null;
        }

        // Clear this first so UpdateUI shows the real balance again
        creditAnimationRoutine = null;
        UpdateUI();
    }

    void UpdateUI()
    {
        if (creditAnimationRoutine == null)
            creditsText.text = $"CREDITS: {playerData.credits}";

        betText.text = $"TOTAL BET: {currentBet}";
    }
}
