using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Coin-flip bets between teammates. Pause (the room panel shows), press FLIP next to a teammate and
/// pick how much. They get a prompt (Y to accept, N to decline, 15 seconds). The host flips the
/// coin; the loser pays the winner. You can only bet what both of you have.
/// </summary>
public class CoinFlip : MonoBehaviour
{
    private const float AnswerSeconds = 15f;
    private static readonly int[] Amounts = { 100, 500, 1000, 5000, 10000, 50000 };

    private static CoinFlip instance;

    private Canvas canvas;
    private GameObject picker;
    private TextMeshProUGUI pickerTitle;
    private readonly List<(Button button, int amount)> amountButtons = new List<(Button, int)>();
    private NetworkPlayer pickTarget;

    private GameObject prompt;
    private TextMeshProUGUI promptText;
    private ulong challenger;
    private int challengeAmount;
    private float answerBy = -1f;

    private GameObject result;
    private TextMeshProUGUI resultText;
    private float hideResultAt;

    public static void Ensure()
    {
        if (instance != null)
            return;
        var go = new GameObject("CoinFlip");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<CoinFlip>();
    }

    void Awake()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("CoinFlipCanvas", 950);
        canvas.transform.SetParent(transform, false);
        RuntimeUI.EnsureEventSystem();
        Vector2 center = new Vector2(0.5f, 0.5f);

        // Amount picker (opened from the room panel while paused)
        picker = RuntimeUI.Panel("Picker", canvas.transform, center, new Vector2(0f, 40f), new Vector2(620f, 360f), RuntimeUI.PanelColor).gameObject;
        pickerTitle = RuntimeUI.Text("Title", picker.transform, "", 34, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(580f, 50f));
        for (int i = 0; i < Amounts.Length; i++)
        {
            int amount = Amounts[i];
            float x = (i % 3 - 1) * 190f;
            float y = 40f - (i / 3) * 80f;
            Button b = RuntimeUI.Button("Bet " + amount, picker.transform, "$" + amount.ToString("N0"), center, new Vector2(x, y), new Vector2(175f, 64f), () => SendChallenge(amount));
            amountButtons.Add((b, amount));
        }
        RuntimeUI.Button("Cancel", picker.transform, "Cancel", new Vector2(0.5f, 0f), new Vector2(0f, 45f), new Vector2(200f, 56f), ClosePicker);
        picker.SetActive(false);

        // Incoming challenge
        prompt = RuntimeUI.Panel("Prompt", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(820f, 110f), RuntimeUI.PanelColor).gameObject;
        promptText = RuntimeUI.Text("Text", prompt.transform, "", 30, center, Vector2.zero, new Vector2(790f, 100f));
        prompt.SetActive(false);

        // The result, big, for the two players
        result = RuntimeUI.Panel("Result", canvas.transform, center, new Vector2(0f, 120f), new Vector2(760f, 130f), RuntimeUI.PanelColor).gameObject;
        resultText = RuntimeUI.Text("Text", result.transform, "", 44, center, Vector2.zero, new Vector2(740f, 120f));
        result.SetActive(false);
    }

    // ---------------------------------------------------------------- Challenging

    /// <summary>From the room panel: bet against this teammate.</summary>
    public static void OpenPicker(NetworkPlayer target)
    {
        Ensure();
        instance.Open(target);
    }

    private void Open(NetworkPlayer target)
    {
        if (target == null || target.IsOwner)
            return;
        pickTarget = target;
        int mine = LocalPlayer.Data != null ? LocalPlayer.Data.credits : 0;
        int most = Mathf.Min(mine, target.Credits.Value);
        pickerTitle.text = "Coin flip vs <b>" + target.DisplayName + "</b>";
        foreach (var (button, amount) in amountButtons)
            button.interactable = amount <= most;
        if (most < Amounts[0])
            pickerTitle.text += "\n<size=70%>One of you doesn't have $" + Amounts[0] + "</size>";
        picker.SetActive(true);
    }

    private void ClosePicker()
    {
        picker.SetActive(false);
        pickTarget = null;
    }

    private void SendChallenge(int amount)
    {
        NetworkPlayer target = pickTarget;
        ClosePicker();
        if (target == null || !target.IsSpawned)
            return;
        target.FlipChallengeRpc(amount);
        MultiplayerToast.Show("Coin flip for $" + amount.ToString("N0") + " sent to " + target.DisplayName);
    }

    public static void OnDeclined(string reason)
    {
        MultiplayerToast.Show(reason);
    }

    // ---------------------------------------------------------------- Being challenged

    public static void OnChallenged(ulong from, int amount)
    {
        Ensure();
        NetworkPlayer sender = NetworkPlayer.ByClientId(from);
        string me = NetworkPlayer.Local != null ? NetworkPlayer.Local.DisplayName : "They";
        if (sender == null)
            return;
        if (instance.answerBy > 0f)
        {
            sender.FlipDeclinedRpc(new Unity.Collections.FixedString64Bytes(me + " is busy with another bet"));
            return;
        }
        instance.challenger = from;
        instance.challengeAmount = amount;
        instance.answerBy = Time.unscaledTime + AnswerSeconds;
        instance.prompt.SetActive(true);
    }

    private void Answer(bool accept)
    {
        answerBy = -1f;
        prompt.SetActive(false);
        NetworkPlayer sender = NetworkPlayer.ByClientId(challenger);
        NetworkPlayer local = NetworkPlayer.Local;
        if (sender == null || local == null)
            return;

        string me = local.DisplayName;
        if (!accept)
        {
            sender.FlipDeclinedRpc(new Unity.Collections.FixedString64Bytes(me + " declined your coin flip"));
            return;
        }
        if (LocalPlayer.Data == null || LocalPlayer.Data.credits < challengeAmount)
        {
            MultiplayerToast.Show("You don't have $" + challengeAmount.ToString("N0"));
            sender.FlipDeclinedRpc(new Unity.Collections.FixedString64Bytes(me + " can't cover the bet"));
            return;
        }
        local.FlipAcceptRpc(challenger, challengeAmount);
    }

    // ---------------------------------------------------------------- The flip

    public static void HostFlip(ulong challengerId, ulong opponentId, int amount)
    {
        if (NetworkPlayer.Local == null)
            return;
        bool heads = Random.value < 0.5f;
        ulong winner = heads ? challengerId : opponentId; // the challenger calls heads
        NetworkPlayer.Local.FlipResultRpc(challengerId, opponentId, amount, heads, winner);
    }

    public static void OnResult(ulong challengerId, ulong opponentId, int amount, bool heads, ulong winnerId)
    {
        Ensure();
        ulong me = NetworkPlayer.Local != null ? NetworkPlayer.Local.OwnerClientId : ulong.MaxValue;
        ulong loserId = winnerId == challengerId ? opponentId : challengerId;
        string side = heads ? "HEADS" : "TAILS";
        string money = "$" + amount.ToString("N0");
        NetworkPlayer winner = NetworkPlayer.ByClientId(winnerId);
        string winnerName = winner != null ? winner.DisplayName : "Someone";
        NetworkPlayer loser = NetworkPlayer.ByClientId(loserId);
        string loserName = loser != null ? loser.DisplayName : "someone";

        if (me == loserId)
        {
            // Pay what you've got (you may have spent some since)
            int paid = LocalPlayer.Data != null ? Mathf.Min(amount, LocalPlayer.Data.credits) : 0;
            if (paid > 0)
                LocalPlayer.Data.SpendCredits(paid);
            if (winner != null)
                winner.FlipPayRpc(paid);
            instance.ShowResult(side + "!  " + winnerName + " wins <color=#ff7070>-" + money + "</color>");
        }
        else if (me == winnerId)
            instance.ShowResult(side + "!  You win <color=#8cff8c>+" + money + "</color>");
        else
            MultiplayerToast.Show(winnerName + " won " + money + " off " + loserName + " in a coin flip");
    }

    public static void OnPaid(ulong from, int paid)
    {
        if (paid > 0 && LocalPlayer.Data != null)
            LocalPlayer.Data.AddCredits(paid);
    }

    private void ShowResult(string text)
    {
        resultText.text = text;
        result.SetActive(true);
        hideResultAt = Time.unscaledTime + 3.5f;
    }

    void Update()
    {
        if (!MultiplayerSession.IsOnline)
        {
            picker.SetActive(false);
            prompt.SetActive(false);
            answerBy = -1f;
            return;
        }

        if (result.activeSelf && Time.unscaledTime >= hideResultAt)
            result.SetActive(false);

        // The picker only makes sense while paused
        if (picker.activeSelf && !PauseMenu.IsPausedNow)
            ClosePicker();

        if (answerBy > 0f)
        {
            float left = answerBy - Time.unscaledTime;
            if (left <= 0f)
            {
                Answer(false);
                return;
            }
            NetworkPlayer sender = NetworkPlayer.ByClientId(challenger);
            promptText.text = (sender != null ? "<b>" + sender.DisplayName + "</b>" : "Someone")
                + " challenges you to a coin flip for <color=#8cff8c>$" + challengeAmount.ToString("N0") + "</color>\n"
                + "<size=80%>[Y] accept   [N] decline   (" + Mathf.CeilToInt(left) + ")</size>";

            Keyboard kb = Keyboard.current;
            if (kb != null && !ChatBox.IsTyping)
            {
                if (kb.yKey.wasPressedThisFrame) Answer(true);
                else if (kb.nKey.wasPressedThisFrame) Answer(false);
            }
        }
    }
}
