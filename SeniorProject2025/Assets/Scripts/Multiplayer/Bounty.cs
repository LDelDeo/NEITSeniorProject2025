using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Co-op bounty. Once someone has 3 PvP kills (teammates killed since they last died), the player
/// with the most has a bounty: a big red BOUNTY over their head and their name at the top of everyone's screen. On a
/// tie, whoever reached that number first keeps it; anyone who passes them takes it over.
///
/// Killing the bounty holder pays the killer the holder's balance x a multiplier: 1.3x for 3 kills,
/// 1.4x for 4, 1.5x for 5... up to 2x. The holder loses their whole balance, and the game adds the
/// rest on top (money out of thin air). Claiming a bounty doesn't count as a PvP kill, and any death
/// resets your streak.
/// </summary>
public class Bounty : MonoBehaviour
{
    private static Bounty instance;

    private Canvas canvas;
    private TextMeshProUGUI banner;
    private NetworkPlayer shownHolder;
    private string shownText;

    /// <summary>PvP kills needed before you get a bounty.</summary>
    public const int MinKills = 3;

    /// <summary>Who has the bounty right now (null if nobody has <see cref="MinKills"/> PvP kills).</summary>
    public static NetworkPlayer Holder
    {
        get
        {
            NetworkPlayer best = null;
            foreach (NetworkPlayer p in NetworkPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.PvpKills.Value < MinKills)
                    continue;
                if (best == null || p.PvpKills.Value > best.PvpKills.Value
                    || (p.PvpKills.Value == best.PvpKills.Value && p.PvpKillsSince.Value < best.PvpKillsSince.Value))
                    best = p;
            }
            return best;
        }
    }

    private const float BaseMultiplier = 1.3f;   // at MinKills
    private const float MultiplierPerKill = 0.1f;
    private const float MaxMultiplier = 2f;

    /// <summary>1.3x for 3 kills, 1.4x for 4, ... capped at 2x.</summary>
    public static float Multiplier(int kills) =>
        Mathf.Min(MaxMultiplier, BaseMultiplier + MultiplierPerKill * (Mathf.Max(MinKills, kills) - MinKills));

    /// <summary>What killing this player pays while they hold the bounty (shown on the banner).</summary>
    public static int Payout(NetworkPlayer holder) => holder == null ? 0 : Payout(holder, holder.Credits.Value);

    /// <summary>The payout for a given balance (the holder's own machine uses its exact balance).</summary>
    public static int Payout(NetworkPlayer holder, int balance)
    {
        if (holder == null)
            return 0;
        double amount = System.Math.Max(0, balance) * (double)Multiplier(holder.PvpKills.Value);
        return (int)System.Math.Min(System.Math.Round(amount), int.MaxValue);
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
        banner = RuntimeUI.Text("Banner", canvas.transform, "", 40, new Vector2(0.5f, 1f), new Vector2(0f, -101f), new Vector2(1400f, 60f));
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
        kills += ", x" + Multiplier(holder.PvpKills.Value).ToString("0.0");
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
