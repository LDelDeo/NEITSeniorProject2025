using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Co-op bounty. The player with the most PvP kills (teammates killed since they last died) has a
/// bounty: a big red BOUNTY over their head and their name at the top of everyone's screen. On a
/// tie, whoever reached that number first keeps it; anyone who passes them takes it over.
///
/// Killing the bounty holder pays the killer the holder's balance x (their PvP kills + 1): 1 kill
/// pays 2x, 2 kills 3x, and so on. That money comes from the city, not from the holder. Claiming a
/// bounty doesn't count as a PvP kill, and any death resets your streak.
/// </summary>
public class Bounty : MonoBehaviour
{
    private static Bounty instance;

    private Canvas canvas;
    private TextMeshProUGUI banner;
    private NetworkPlayer shownHolder;
    private string shownText;

    /// <summary>Who has the bounty right now (null if nobody has a PvP kill).</summary>
    public static NetworkPlayer Holder
    {
        get
        {
            NetworkPlayer best = null;
            foreach (NetworkPlayer p in NetworkPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.PvpKills.Value <= 0)
                    continue;
                if (best == null || p.PvpKills.Value > best.PvpKills.Value
                    || (p.PvpKills.Value == best.PvpKills.Value && p.PvpKillsSince.Value < best.PvpKillsSince.Value))
                    best = p;
            }
            return best;
        }
    }

    /// <summary>What killing this player pays while they hold the bounty.</summary>
    public static int Payout(NetworkPlayer holder)
    {
        if (holder == null)
            return 0;
        long amount = (long)Mathf.Max(0, holder.Credits.Value) * (holder.PvpKills.Value + 1);
        return (int)System.Math.Min(amount, int.MaxValue);
    }

    public static void Ensure()
    {
        if (instance != null)
            return;
        var go = new GameObject("Bounty");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<Bounty>();
    }

    /// <summary>A bounty was claimed: big pop-up for everyone.</summary>
    public static void ShowClaimed(string message)
    {
        MultiplayerToast.Show(message);
    }

    void Awake()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("BountyCanvas", 850);
        canvas.transform.SetParent(transform, false);
        banner = RuntimeUI.Text("Banner", canvas.transform, "", 40, new Vector2(0.5f, 1f), new Vector2(0f, -45f), new Vector2(1400f, 60f));
        banner.fontStyle = FontStyles.Bold;
        banner.color = new Color(1f, 0.15f, 0.1f);
        banner.outlineWidth = 0.25f;
        banner.outlineColor = new Color32(0, 0, 0, 220);
        canvas.enabled = false;
    }

    void Update()
    {
        if (!MultiplayerSession.IsOnline)
        {
            instance = null;
            Destroy(gameObject);
            return;
        }

        NetworkPlayer holder = Holder;
        bool inCity = SceneManager.GetActiveScene().name == MultiplayerSession.GameScene;

        // A new bounty holder: tell everyone
        if (holder != shownHolder)
        {
            if (holder != null)
                MultiplayerToast.Show(holder.IsOwner ? "You have a BOUNTY on you!" : holder.DisplayName + " has a BOUNTY!");
            shownHolder = holder;
        }

        bool show = holder != null && inCity && !OnlineOverlay.IsOpen;
        canvas.enabled = show;
        if (!show)
            return;

        string kills = holder.PvpKills.Value == 1 ? "1 kill" : holder.PvpKills.Value + " kills";
        string text = holder.IsOwner
            ? "BOUNTY ON YOU  (" + kills + ", worth $" + Payout(holder).ToString("N0") + ")"
            : "BOUNTY: " + holder.DisplayName + "  (" + kills + ", worth $" + Payout(holder).ToString("N0") + ")";
        if (text != shownText)
        {
            shownText = text;
            banner.text = text;
        }
    }
}
