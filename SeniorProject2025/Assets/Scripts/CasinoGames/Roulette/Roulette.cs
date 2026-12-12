using UnityEngine;
using System.Collections;
using TMPro;

public class Roulette : MonoBehaviour
{
    [Header("References")]
    public Animator rouletteWheel;
    public PlayerData playerData;

    [Header("UI")]
    public TMP_Text gameText;
    public TMP_Text currentBalanceDisplay;
    public TMP_InputField betInputField; 

    private int betSize;
    private int wheelColor; // 0 = Black, 1 = Red
    private bool betBlack;
    private bool canPlaceABet = true;

    [Header("Sound Effects")]
    public AudioSource audioSource;
    public AudioClip placeBetSFX;
    public AudioClip winMoneySFX;

    void Start()
    {
        gameText.text = "Place Your Bets!";
        UpdateBalanceDisplay();
        StartCoroutine(BalanceOnStart());

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    public IEnumerator BalanceOnStart()
    {
        yield return new WaitForSeconds(0.5f);
        UpdateBalanceDisplay();
    }

    public void Exit()
    {
        SceneHelper.SaveAndLoadScene("MainScene");
        //LoadingScreenManager.Instance.LoadSceneWithLoadingScreen("MainScene");
    }

    public void BetBlack()
    {
        TryPlaceBet(true);
    }

    public void BetRed()
    {
        TryPlaceBet(false);
    }

    private void TryPlaceBet(bool isBlack)
    {
        if (!canPlaceABet)
        {
            gameText.text = "Currently Spinning, Wait Until Round Is Over!";
            return;
        }

        if (!int.TryParse(betInputField.text, out betSize) || betSize <= 0)
        {
            gameText.text = "Invalid Bet Amount!";
            return;
        }

        if (playerData.credits < betSize)
        {
            gameText.text = "Insufficient Funds";
            return;
        }

        wheelColor = Random.Range(0, 2); // 0 = black, 1 = red
        if (Ranks.CasinoLuck) // Chief perk: the wheel lands on your colour a bit more often
            wheelColor = Random.value < Ranks.ChiefRouletteWinChance ? (isBlack ? 0 : 1) : (isBlack ? 1 : 0);
        betBlack = isBlack;
        canPlaceABet = false;

        audioSource.PlayOneShot(placeBetSFX);

        gameText.text = $"You Bet {betSize} On {(isBlack ? "Black" : "Red")}, Good Luck!";

        // Trigger animation
        if (wheelColor == 0)
            rouletteWheel.SetTrigger("isBlackTrig");
        else
            rouletteWheel.SetTrigger("isRedTrig");

        // The bet goes on the table now; a win is paid when the wheel stops (it used to pay out,
        // or take the money, before the wheel had even started turning)
        playerData.SpendCredits(betSize);
        UpdateBalanceDisplay();
        bool won = (isBlack && wheelColor == 0) || (!isBlack && wheelColor == 1);
        pendingWin = won ? betSize * 2 : 0;

        StartCoroutine(UpdateResultText());
    }

    private int pendingWin;

    private void PayPending()
    {
        if (pendingWin <= 0 || playerData == null)
            return;
        playerData.AddCredits(pendingWin);
        pendingWin = 0;
    }

    // Leaving the table mid-spin still pays a winning bet
    private void OnDisable() => PayPending();

    private void UpdateBalanceDisplay()
    {
        currentBalanceDisplay.text = "" + playerData.credits;
    }

    private IEnumerator UpdateResultText()
    {
        yield return new WaitForSeconds(3f); // Wait for the wheel spin animation

        PayPending();
        bool landedBlack = wheelColor == 0;
        string landedName = landedBlack ? "Black" : "Red";

        if (betBlack == landedBlack)
        {
            gameText.text = landedName + "! You Win!";
            audioSource.PlayOneShot(winMoneySFX);
            audioSource.PlayOneShot(placeBetSFX);
            SteamAchievementsManager.Unlock("roulette");
        }
        else
        {
            gameText.text = landedName + ", You Lose";
        }

        UpdateBalanceDisplay();

        yield return new WaitForSeconds(3f);
        gameText.text = "Place Your Bets!";
        canPlaceABet = true;
    }

}
