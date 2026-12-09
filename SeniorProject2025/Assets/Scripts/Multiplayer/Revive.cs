using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Online revives. When you'd die and a teammate is in the city and up, you go DOWN instead: no
/// moving or shooting, 15 seconds to bleed out. A teammate who holds E next to you for 3 seconds
/// picks you up with 35% health; otherwise (or if you hold Space to give up) it's the usual
/// respawn and medical bill. Teammates see a pulsing DOWNED marker over you wherever they are.
/// Single player, or with nobody to help, dying works exactly as before.
/// </summary>
public class Revive : MonoBehaviour
{
    public const float BleedOutSeconds = 15f;
    public const float HoldSeconds = 3f;
    public const float Range = 2.6f;
    public const float GetUpHealth = 0.35f;
    private const float GiveUpHold = 1f;
    private const int MarkerKey = 100;

    private static Revive instance;

    // You, downed
    private static PlayerHealth downed;
    private static float bleedLeft, giveUpHeld, progress, progressAt;
    private static string helper = "";

    // You, helping someone up
    private NetworkPlayer target;
    private float held, sendTimer;

    private Canvas canvas;
    private GameObject downedCard, helpBar, prompt;
    private TextMeshProUGUI downedTimer, downedHelp, promptText;
    private Image bleedFill, helpFill, reviveFill, vignette;

    public static bool IsDowned => downed != null;

    private static Revive Ensure()
    {
        if (instance == null)
        {
            var go = new GameObject("Revive");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Revive>();
        }
        return instance;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init() => Ensure();

    // ---------------------------------------------------------------- Going down

    /// <summary>Called instead of dying. Returns false if there's nobody to help (die as normal).</summary>
    public static bool TryGoDown(PlayerHealth health)
    {
        NetworkPlayer me = NetworkPlayer.Local;
        if (!MultiplayerSession.IsOnline || me == null || !me.IsSpawned || health == null)
            return false;
        bool someone = false;
        foreach (NetworkPlayer np in NetworkPlayer.All)
            if (np != null && np != me && np.IsSpawned && np.InCity.Value && !np.IsDead.Value && !np.InShop.Value)
                someone = true;
        if (!someone)
            return false;

        Ensure();
        downed = health;
        bleedLeft = BleedOutSeconds;
        giveUpHeld = 0f;
        progress = 0f;
        helper = "";
        health.GoDown();
        me.Downed.Value = true;
        return true;
    }

    private static void EndDowned()
    {
        downed = null;
        NetworkPlayer me = NetworkPlayer.Local;
        if (me != null && me.IsSpawned && me.Downed.Value)
            me.Downed.Value = false;
    }

    private static void BleedOut()
    {
        PlayerHealth h = downed;
        EndDowned();
        if (h != null)
            h.BleedOut();
    }

    public static void OnProgress(float p, string by)
    {
        if (!IsDowned)
            return;
        progress = Mathf.Clamp01(p);
        progressAt = Time.unscaledTime;
        helper = by;
    }

    public static void OnRevived(string by)
    {
        if (!IsDowned)
            return;
        PlayerHealth h = downed;
        EndDowned();
        h.GetUp(GetUpHealth);
        MultiplayerToast.Show(by + " picked you up!");
        SteamAchievementsManager.Unlock("secondWind");
        AudioClip clip = MultiplayerUIStyle.Current.resultsLevelUp;
        if (clip != null && instance != null)
            instance.GetComponent<AudioSource>().PlayOneShot(clip, 0.7f);
    }

    // ---------------------------------------------------------------- UI

    private void Awake()
    {
        gameObject.AddComponent<AudioSource>().playOnAwake = false;
        canvas = RuntimeUI.CreateOverlayCanvas("ReviveCanvas", 120);
        canvas.transform.SetParent(transform, false);
        canvas.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;

        // Downed: red edges, a card with the bleed-out bar
        vignette = RuntimeUI.Panel("Vignette", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.5f, 0f, 0f, 0.35f));
        RuntimeUI.Stretch(vignette.rectTransform);
        vignette.raycastTarget = false;
        Image card = RuntimeUI.Panel("Downed", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(560f, 210f), RuntimeUI.PanelColor);
        downedCard = card.gameObject;
        RuntimeUI.Panel("Stripe", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(560f, 6f), new Color(1f, 0.25f, 0.25f));
        TextMeshProUGUI title = RuntimeUI.Text("Title", card.transform, "DOWNED", 54, new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(520f, 64f));
        title.color = new Color(1f, 0.35f, 0.35f);
        title.fontStyle = FontStyles.Bold;
        downedTimer = RuntimeUI.Text("Timer", card.transform, "", 22, new Vector2(0.5f, 1f), new Vector2(0f, -94f), new Vector2(520f, 30f));
        Image bleedBack = RuntimeUI.Panel("BleedBack", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(480f, 12f), new Color(1f, 1f, 1f, 0.12f));
        bleedFill = Bar(bleedBack.transform, new Color(1f, 0.3f, 0.3f));
        downedHelp = RuntimeUI.Text("Help", card.transform, "", 20, new Vector2(0.5f, 1f), new Vector2(0f, -156f), new Vector2(520f, 30f));
        downedHelp.richText = true;
        Image helpBack = RuntimeUI.Panel("HelpBack", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -184f), new Vector2(480f, 10f), new Color(1f, 1f, 1f, 0.12f));
        helpBar = helpBack.gameObject;
        helpFill = Bar(helpBack.transform, new Color(0.35f, 0.9f, 0.45f));

        // Helping: "E to revive Name" (the HUD turns it into its prompt chip) and a hold bar under it
        promptText = RuntimeUI.Text("Prompt", canvas.transform, "", 26, new Vector2(0.5f, 0.5f), new Vector2(0f, -150f), new Vector2(600f, 40f));
        prompt = promptText.gameObject;
        Image reviveBack = RuntimeUI.Panel("ReviveBar", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -188f), new Vector2(260f, 10f), new Color(0f, 0f, 0f, 0.5f));
        reviveFill = Bar(reviveBack.transform, new Color(0.35f, 0.9f, 0.45f));

        vignette.gameObject.SetActive(false);
        downedCard.SetActive(false);
        prompt.SetActive(false);
        reviveBack.gameObject.SetActive(false);
    }

    private static Image Bar(Transform back, Color c)
    {
        Image fill = RuntimeUI.Panel("Fill", back, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, c);
        RuntimeUI.Stretch(fill.rectTransform);
        fill.raycastTarget = false;
        fill.sprite = RuntimeUI.WhiteSprite;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = 0;
        return fill;
    }

    // ---------------------------------------------------------------- Update

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        UpdateDowned(dt);
        UpdateHelping(dt);
        MarkDownedTeammates();
    }

    private void UpdateDowned(float dt)
    {
        bool on = IsDowned;
        if (vignette.gameObject.activeSelf != on) vignette.gameObject.SetActive(on);
        if (downedCard.activeSelf != on) downedCard.SetActive(on);
        if (!on)
            return;

        // Left the session or the city: nobody can come
        if (!MultiplayerSession.IsOnline || downed == null)
        {
            BleedOut();
            return;
        }

        // A teammate stopped holding E: their progress fades
        bool helping = Time.unscaledTime - progressAt < 0.4f;
        if (!helping)
            progress = Mathf.MoveTowards(progress, 0f, dt);
        else
            bleedLeft += dt; // the clock stops while someone is picking you up

        bleedLeft -= dt;
        Keyboard kb = Keyboard.current;
        giveUpHeld = kb != null && kb.spaceKey.isPressed ? giveUpHeld + dt : 0f;
        if (bleedLeft <= 0f || giveUpHeld >= GiveUpHold)
        {
            BleedOut();
            return;
        }

        downedTimer.text = "Bleeding out in " + Mathf.CeilToInt(bleedLeft) + "s  |  hold SPACE to give up";
        bleedFill.fillAmount = bleedLeft / BleedOutSeconds;
        vignette.color = new Color(0.5f, 0f, 0f, 0.28f + 0.1f * Mathf.Sin(Time.unscaledTime * 3f));
        helpBar.SetActive(progress > 0f);
        helpFill.fillAmount = progress;
        downedHelp.text = progress > 0f && helper.Length > 0
            ? "<color=#66E080>" + helper + " is picking you up...</color>"
            : "Waiting for a teammate";
    }

    private void UpdateHelping(float dt)
    {
        NetworkPlayer me = NetworkPlayer.Local;
        Transform self = LocalPlayer.Transform;
        NetworkPlayer nearest = null;
        if (!IsDowned && MultiplayerSession.IsOnline && me != null && self != null && !LocalPlayer.IsInCar
            && !PauseMenu.IsPausedNow && !OnlineOverlay.IsOpen)
        {
            float best = Range * Range;
            foreach (NetworkPlayer np in NetworkPlayer.All)
            {
                if (np == null || np == me || !np.IsSpawned || !np.Downed.Value)
                    continue;
                float d = (np.transform.position - self.position).sqrMagnitude;
                if (d < best) { best = d; nearest = np; }
            }
        }

        if (nearest != target)
        {
            target = nearest;
            held = 0f;
        }
        bool show = target != null;
        if (prompt.activeSelf != show) prompt.SetActive(show);
        GameObject bar = reviveFill.transform.parent.gameObject;
        if (!show)
        {
            if (bar.activeSelf) bar.SetActive(false);
            return;
        }

        string name = PoliceBots.PlayerName(target);
        promptText.text = "E to revive " + name + " (hold)";
        bool holding = Input.GetKey(KeyCode.E) && !ChatBox.BlocksKeys;
        held = holding ? held + dt : Mathf.MoveTowards(held, 0f, dt * 2f);
        if (bar.activeSelf != held > 0f) bar.SetActive(held > 0f);
        reviveFill.fillAmount = held / HoldSeconds;

        string mine = PoliceBots.PlayerName(me);
        if (holding && (sendTimer -= dt) <= 0f)
        {
            sendTimer = 0.1f;
            target.ReviveProgressRpc(held / HoldSeconds, mine);
        }
        if (held >= HoldSeconds)
        {
            target.ReviveRpc(mine);
            MultiplayerToast.Show("You picked up " + name + "!");
            SteamAchievementsManager.Count("Revives", 1, 10, "guardianAngel");
            held = 0f;
            target = null;
        }
    }

    // A pulsing DOWNED marker over every downed teammate, so you can find them
    private void MarkDownedTeammates()
    {
        if (!MultiplayerSession.IsOnline || LocalPlayer.Transform == null)
            return;
        NetworkPlayer me = NetworkPlayer.Local;
        for (int i = 0; i < NetworkPlayer.All.Count; i++)
        {
            NetworkPlayer np = NetworkPlayer.All[i];
            if (np == null || np == me || !np.IsSpawned || !np.Downed.Value || !np.InCity.Value)
                continue;
            Pings.Mark(MarkerKey + i, np.transform.position, "DOWNED: " + PoliceBots.PlayerName(np).ToUpperInvariant(), new Color(1f, 0.3f, 0.3f));
        }
    }
}
