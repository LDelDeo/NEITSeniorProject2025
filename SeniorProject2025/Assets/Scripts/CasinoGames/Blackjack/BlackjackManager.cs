using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BlackjackManager : MonoBehaviour
{
    [Header("UI References")]
    public TMP_Text resultText;
    public TMP_Text matchResultText;
    public TMP_Text playerCreditsText;
    public TMP_Text playerPointsText;
    public TMP_Text dealerPointsText;

    public Button hitButton;
    public Button standButton;
    public Button restartButton;
    public Button placeBetButton;
    public Button exitButton;

    public TMP_InputField betInputField;
    public TMP_InputField matchBetInputField;

    public Transform playerHandArea;
    public Transform dealerHandArea;

    public PlayerData playerData;

    private List<Card> deck;
    private List<Card> playerHand;
    private List<Card> dealerHand;

    private bool gameOver = false;
    private bool isResolvingHit = false;
    private bool isDealerTurn = false;
    private bool dealerHasHiddenCard = false;
    private Card hiddenDealerCard;
    private bool hasHiddenDealerCard = false;

    private int currentBet = 0;
    private int matchBet = 0;

    public AudioSource audioSource;
    public AudioClip placeBetSFX;
    public AudioClip cardFlipSFX;
    public AudioClip winMoneySFX;

    void Start()
    {
        placeBetButton.onClick.AddListener(PlaceBet);
        hitButton.onClick.AddListener(OnHit);
        standButton.onClick.AddListener(OnStand);
        restartButton.onClick.AddListener(OnRestart);
        exitButton.onClick.AddListener(OnExit);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        restartButton.interactable = false;
        DisableMainButtons();
        resultText.text = "Place your bets to begin.";
        
        StartCoroutine(DelayedUIRefresh());

    }

    void PlaceBet()
    {
        if (!int.TryParse(betInputField.text, out currentBet) || currentBet <= 0)
        {
            resultText.text = "Invalid main bet.";
            return;
        }

        if (!int.TryParse(matchBetInputField.text, out matchBet) || matchBet < 0)
        {
            matchBet = 0;
        }

        if (currentBet + matchBet > playerData.credits)
        {
            resultText.text = "Not enough credits.";
            return;
        }

        int handsPlayed = GameSave.GetInt("HandsPlayedBJ", 0);
        handsPlayed++;
        GameSave.SetInt("HandsPlayedBJ", handsPlayed);
        GameSave.Save();

        placeBetButton.interactable = false;
        betInputField.interactable = false;
        matchBetInputField.interactable = false;

        playerData.SpendCredits(currentBet + matchBet);
        audioSource.PlayOneShot(placeBetSFX);
        UpdateCreditsUI();
        StartCoroutine(DealInitialCards());
    }

    IEnumerator DealInitialCards()
    {
        deck = GenerateDeck();
        ShuffleDeck();
        ClearHandArea(playerHandArea);
        ClearHandArea(dealerHandArea);

        playerHand = new List<Card>();
        dealerHand = new List<Card>();

        dealerPointsText.text = "Dealer: ?";
        playerPointsText.text = "Player: 0";

        yield return DealCard(playerHand, playerHandArea);
        yield return DealCard(dealerHand, dealerHandArea);
        yield return DealCard(playerHand, playerHandArea);
        hiddenDealerCard = DrawCard();
        hasHiddenDealerCard = true;
        yield return DealCard(null, dealerHandArea, faceDown: true);
        dealerHasHiddenCard = true;

        gameOver = false;
        isResolvingHit = false;
        isDealerTurn = false;
        resultText.text = "";
        matchResultText.text = "";

        placeBetButton.interactable = false;
        betInputField.interactable = false;
        matchBetInputField.interactable = false;

        UpdatePointsUI();
        CheckMatchDealer();

        // Natural blackjack: resolve straight away without letting the player hit
        if (GetHandValue(playerHand) == 21)
        {
            HighlightPlayerCards(Color.green);
            yield return new WaitForSeconds(0.5f);

            // If the dealer also has blackjack it's a push
            bool dealerAlsoHas21 = Mathf.Min(dealerHand[0].value, 10) + Mathf.Min(hiddenDealerCard.value, 10) == 11 &&
                                   (dealerHand[0].value == 1 || hiddenDealerCard.value == 1);
            yield return StartCoroutine(EndGame(!dealerAlsoHas21, tie: dealerAlsoHas21, natural: true));
            yield break;
        }

        hitButton.interactable = true;
        standButton.interactable = true;
    }

    IEnumerator DealCard(List<Card> hand, Transform area, bool faceDown = false)
    {
        audioSource.PlayOneShot(cardFlipSFX);
        Card card = faceDown && hand == null ? hiddenDealerCard : DrawCard();
        if (hand != null)
        {
            hand.Add(card);
        }

        GameObject cardPrefab = null;
        if (faceDown)
        {
            string[] backs = { "Card_Back_Red", "Card_Back_Blue" };
            string selectedBack = backs[Random.Range(0, backs.Length)];
            cardPrefab = Resources.Load<GameObject>("Cards/Backs/" + selectedBack);
        }
        else
        {
            string face = CardFace(card.value);
            string prefabName = $"Card_{face}_{card.suit}";
            cardPrefab = Resources.Load<GameObject>("Cards/Sprites/" + prefabName);
        }

        if (cardPrefab != null)
        {
            GameObject cardGO = Instantiate(cardPrefab, area);
            cardGO.transform.localScale = Vector3.zero;
            float time = 0.2f;
            Vector3 targetScale = Vector3.one;
            while (time > 0)
            {
                cardGO.transform.localScale = Vector3.Lerp(Vector3.zero, targetScale, 1 - time / 0.2f);
                time -= Time.deltaTime;
                yield return null;
            }
            cardGO.transform.localScale = targetScale;

            if (faceDown)
            {
                CardVisual cv = cardGO.GetComponent<CardVisual>();
                if (cv != null)
                    cv.SetHiddenCard(card);
            }
        }

        UpdatePointsUI();
        yield return new WaitForSeconds(0.1f);
    }



    string CardFace(int value)
    {
        return Card.FaceNameFor(value);
    }

    public void AddDebugCredits()
    {
        playerData.AddCredits(1000);
        UpdateCreditsUI();
    }

    IEnumerator EndGame(bool playerWon, bool tie = false, bool natural = false)
    {
        gameOver = true;
        DisableMainButtons();

        yield return StartCoroutine(FlipAllDealerCards());

        if (tie)
        {
            resultText.text = "It's a tie! Bet returned.";
            playerData.AddCredits(currentBet);
        }
        else if (playerWon && natural)
        {
            // Blackjack (21 on the first two cards) pays 3:2: your bet back plus one and a half times it
            int paid = currentBet + Mathf.FloorToInt(currentBet * 1.5f);
            resultText.text = "BLACKJACK! Pays 3:2  +" + paid;
            playerData.AddCredits(paid);
            audioSource.PlayOneShot(winMoneySFX);
            audioSource.PlayOneShot(placeBetSFX);
        }
        else if (playerWon)
        {
            resultText.text = "You win! +" + (currentBet * 2);
            playerData.AddCredits(currentBet * 2);
            audioSource.PlayOneShot(winMoneySFX);
            audioSource.PlayOneShot(placeBetSFX);
        }
        else
        {
            resultText.text = "You lose.";
        }

        UpdatePointsUI();
        UpdateCreditsUI();
        yield return new WaitForSeconds(2f);

        restartButton.interactable = true;
        placeBetButton.interactable = true;
        betInputField.interactable = true;
        matchBetInputField.interactable = true;
    }

    void CheckMatchDealer()
    {
        if (matchBet <= 0) return;

        int playerFirst = playerHand[0].value;
        int playerSecond = playerHand[1].value;
        int dealerUp = dealerHand[0].value;

        if (playerFirst == dealerUp && playerSecond != dealerUp || playerSecond == dealerUp && playerFirst != dealerUp)
        {
            matchResultText.text = "Match Dealer! +" + (matchBet * 11);
            playerData.AddCredits(matchBet * 11);
            audioSource.PlayOneShot(winMoneySFX);
            audioSource.PlayOneShot(placeBetSFX);
        }
        else if (playerFirst == dealerUp && playerSecond == dealerUp)
        {
            matchResultText.text = "TRIPS!!! +" + (matchBet * 100);
            playerData.AddCredits(matchBet * 100);
            audioSource.PlayOneShot(winMoneySFX);
            audioSource.PlayOneShot(placeBetSFX);
        }
        else
        {
            matchResultText.text = "No match.";
        }

        UpdateCreditsUI();
    }

    public void OnHit()
    {
        // Ignore clicks while the last card is still being dealt; spamming Hit
        // used to resolve the same hand several times and pay out more than once
        if (gameOver || isResolvingHit || isDealerTurn) return;
        StartCoroutine(HitRoutine());
    }

    IEnumerator HitRoutine()
    {
        isResolvingHit = true;
        DisableMainButtons();

        yield return DealCard(playerHand, playerHandArea);
        yield return new WaitForSeconds(0.1f);

        int total = GetHandValue(playerHand);

        if (total == 21)
        {
            HighlightPlayerCards(Color.green);
            yield return StartCoroutine(EndGame(true));
        }
        else if (total > 21)
        {
            HighlightPlayerCards(Color.red); // bust
            yield return StartCoroutine(EndGame(false));
        }
        else
        {
            hitButton.interactable = true;
            standButton.interactable = true;
        }

        isResolvingHit = false;
    }

    public void OnStand()
    {
        if (gameOver || isResolvingHit || isDealerTurn) return;
        isDealerTurn = true; // Stops a second Stand/Hit click while the dealer plays
        DisableMainButtons();
        StartCoroutine(DealerPlay());
    }

    IEnumerator DealerPlay()
    {
        // Reveal hidden card
        if (hasHiddenDealerCard)
        {
            dealerHand.Add(hiddenDealerCard);
            hasHiddenDealerCard = false;

            // Flip visual card
            if (dealerHandArea.childCount >= 2)
            {
                Transform secondCard = dealerHandArea.GetChild(1);
                CardVisual cv = secondCard.GetComponent<CardVisual>();
                if (cv != null)
                {
                    cv.FlipToFront(dealerHand[1]);
                    yield return new WaitForSeconds(0.4f);
                }
            }

            dealerHasHiddenCard = false;
            UpdatePointsUI();
            yield return new WaitForSeconds(0.1f);
        }

        int playerTotal = GetHandValue(playerHand);
        int dealerTotal = GetHandValue(dealerHand);

        // Dealer has blackjack
        if (dealerHand.Count == 2 && dealerTotal == 21)
        {
            HighlightDealerCards(Color.green);
            yield return new WaitForSeconds(0.4f);
            yield return StartCoroutine(EndGame(false));
            yield break;
        }

        // No early stand when ahead: the dealer always draws to 17 (house rules), even if that
        // risks busting. Standing on e.g. 15 just because it beat the player's 14 was unfair.
        yield return new WaitForSeconds(2f);
        // Dealer hits on soft 17 or if under 17
        while (GetHandValue(dealerHand) < 17 || IsSoft17(dealerHand))
        {
            yield return DealCard(dealerHand, dealerHandArea);
            UpdatePointsUI();
            yield return new WaitForSeconds(0.2f);
        }

        dealerTotal = GetHandValue(dealerHand);

        if (dealerTotal > 21)
        {
            HighlightDealerCards(Color.red); // dealer bust
            yield return new WaitForSeconds(0.4f);
            yield return StartCoroutine(EndGame(true));
        }
        else if (dealerTotal == playerTotal)
        {
            yield return StartCoroutine(EndGame(false, true));
        }
        else if (playerTotal > dealerTotal)
        {
            yield return StartCoroutine(EndGame(true));
        }
        else
        {
            yield return StartCoroutine(EndGame(false));
        }
    }


    bool IsSoft17(List<Card> hand)
    {
        int total = 0;
        bool hasAce = false;

        foreach (Card card in hand)
        {
            int value = Mathf.Min(card.value, 10);
            total += value;
            if (card.value == 1)
            {
                hasAce = true;
            }
        }

        // If there's an Ace and counting it as 11 makes total == 17
        return hasAce && (total + 10 == 17);
    }



    public void OnRestart()
    {
        resultText.text = "Place your bets to begin.";
        matchResultText.text = "";
        currentBet = 0;
        matchBet = 0;

        placeBetButton.interactable = true;
        betInputField.text = "";
        matchBetInputField.text = "";
        betInputField.interactable = true;
        matchBetInputField.interactable = true;

        ClearHandArea(playerHandArea);
        ClearHandArea(dealerHandArea);

        DisableMainButtons();
        UpdatePointsUI();
        UpdateCreditsUI();
        restartButton.interactable = false;
    }

    public void OnExit()
    {
        SceneHelper.SaveAndLoadScene("MainScene");
        //LoadingScreenManager.Instance.LoadSceneWithLoadingScreen("MainScene");
    }

    void DisableMainButtons()
    {
        hitButton.interactable = false;
        standButton.interactable = false;
    }

    void ClearHandArea(Transform area)
    {
        foreach (Transform child in area)
        {
            Destroy(child.gameObject, 0.1f);
        }
    }

    List<Card> GenerateDeck()
    {
        List<Card> newDeck = new();
        string[] suits = { "Hearts", "Diamonds", "Clubs", "Spades" };
        foreach (string suit in suits)
            for (int i = 1; i <= 13; i++)
                newDeck.Add(new Card(i, suit));
        return newDeck;
    }

    // Fisher-Yates shuffle (the old version was slightly biased)
    void ShuffleDeck()
    {
        for (int i = deck.Count - 1; i > 0; i--)
        {
            int r = Random.Range(0, i + 1);
            (deck[i], deck[r]) = (deck[r], deck[i]);
        }
    }

    Card DrawCard()
    {
        Card card = deck[deck.Count - 1];
        deck.RemoveAt(deck.Count - 1);
        return card;
    }

    void HighlightPlayerCards(Color color)
    {
        HighlightCards(playerHandArea, color);
    }

    void HighlightDealerCards(Color color)
    {
        HighlightCards(dealerHandArea, color);
    }

    static void HighlightCards(Transform area, Color color)
    {
        foreach (Transform card in area)
        {
            if (card.TryGetComponent(out Image img))
                img.color = color;
        }
    }


    int GetHandValue(List<Card> hand)
    {
        int total = 0, aces = 0;
        foreach (Card card in hand)
        {
            total += Mathf.Min(card.value, 10);
            if (card.value == 1) aces++;
        }
        while (aces > 0 && total + 10 <= 21)
        {
            total += 10;
            aces--;
        }
        return total;
    }

    void UpdatePointsUI()
    {
        if (playerPointsText != null)
            playerPointsText.text = "Player: " + GetHandValue(playerHand);

        if (dealerPointsText != null)
        {
            if (gameOver || !dealerHasHiddenCard)
            {
                dealerPointsText.text = "Dealer: " + GetHandValue(dealerHand);
            }
            else if (dealerHand.Count > 0)
            {
                int visible = Mathf.Min(dealerHand[0].value, 10);
                if (dealerHand[0].value == 1) visible = 11;
                dealerPointsText.text = "Dealer: " + visible + " + ?";
            }
            else
            {
                dealerPointsText.text = "Dealer: ?";
            }
        }
    }

    void UpdateCreditsUI()
    {
        if (playerCreditsText != null && playerData != null)
        {
            playerCreditsText.text = "" + playerData.credits;
        }
    }

    IEnumerator FlipAllDealerCards()
    {
        audioSource.PlayOneShot(cardFlipSFX);
        dealerHasHiddenCard = false;

        if (hasHiddenDealerCard)
        {
            dealerHand.Add(hiddenDealerCard);
            hasHiddenDealerCard = false;
        }

        for (int i = 0; i < dealerHandArea.childCount && i < dealerHand.Count; i++)
        {
            Transform cardObj = dealerHandArea.GetChild(i);
            CardVisual cv = cardObj.GetComponent<CardVisual>();

            if (cv != null)
            {
                cv.FlipToFront(dealerHand[i]);
                yield return new WaitForSeconds(0.3f);
            }
        }

        UpdatePointsUI();
    }
    IEnumerator DelayedUIRefresh()
    {
        yield return new WaitForSeconds(0.1f);
        UpdateCreditsUI();
    }


}
