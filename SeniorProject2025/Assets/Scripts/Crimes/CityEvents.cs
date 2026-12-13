using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dynamic city events: every few minutes something happens across the whole city for a couple
/// of minutes, announced with a banner and shown with a countdown at the top of the screen.
///   Crime Wave: crimes appear much faster.
///   Double XP: every crime stopped gives twice the XP.
///   Payday: crimes pay 50% more credits.
///   Most Wanted: a tier 3 crime starts right away, and tier 3 crimes pay double.
/// Online the host runs the schedule and tells everyone (late joiners get the current event too).
/// </summary>
public static class CityEvents
{
    public enum Kind { None, CrimeWave, DoubleXP, Payday, MostWanted }

    private const float FirstEventMin = 240f, FirstEventMax = 360f;
    private const float GapMin = 360f, GapMax = 540f;

    public static Kind Current { get; private set; }
    public static float SecondsLeft { get; private set; }
    private static float nextEventIn = -1f;

    public static bool Active => Current != Kind.None && SecondsLeft > 0f;

    public static string Title(Kind k)
    {
        switch (k)
        {
            case Kind.CrimeWave: return "CRIME WAVE";
            case Kind.DoubleXP: return "DOUBLE XP";
            case Kind.Payday: return "PAYDAY";
            case Kind.MostWanted: return "MOST WANTED";
            default: return "";
        }
    }

    public static string Description(Kind k)
    {
        switch (k)
        {
            case Kind.CrimeWave: return "Crimes are breaking out all over the city!";
            case Kind.DoubleXP: return "Every crime stopped gives double XP";
            case Kind.Payday: return "Crimes pay 50% more credits";
            case Kind.MostWanted: return "A major crime is in progress. Tier 3 crimes pay double!";
            default: return "";
        }
    }

    public static Color Tint(Kind k)
    {
        switch (k)
        {
            case Kind.CrimeWave: return new Color(1f, 0.3f, 0.25f);
            case Kind.DoubleXP: return new Color(0.4f, 0.75f, 1f);
            case Kind.Payday: return new Color(0.4f, 1f, 0.45f);
            case Kind.MostWanted: return new Color(1f, 0.8f, 0.2f);
            default: return Color.white;
        }
    }

    private static float Duration(Kind k) => k == Kind.CrimeWave ? 150f : 180f;

    // ---------------------------------------------------------------- Effects

    public static float SpawnRate => Active && Current == Kind.CrimeWave ? 2.5f : 1f;
    public static float XPMultiplier => Active && Current == Kind.DoubleXP ? 2f : 1f;
    public static float CreditMultiplier(int tier) =>
        !Active ? 1f :
        Current == Kind.Payday ? 1.5f :
        Current == Kind.MostWanted && tier >= 3 ? 2f : 1f;

    // ---------------------------------------------------------------- Schedule (offline, or the host)

    /// <summary>Called every frame by the city's CrimeSpawner (so it only runs in the city).</summary>
    public static void Tick(CrimeSpawner spawner, float dt)
    {
        // The Final Stand: no city events until it's over (any running one ends, none starts)
        if (StationSiege.AnyActive)
        {
            if (Active)
                Set(Kind.None, 0f, broadcast: true);
            if (nextEventIn < GapMin)
                nextEventIn = GapMin; // a calm while after it, too
            return;
        }
        if (Active)
        {
            SecondsLeft -= dt;
            if (SecondsLeft <= 0f)
                Set(Kind.None, 0f, broadcast: true);
            return;
        }

        if (nextEventIn < 0f)
            nextEventIn = Random.Range(FirstEventMin, FirstEventMax);
        nextEventIn -= dt;
        if (nextEventIn > 0f)
            return;
        nextEventIn = Random.Range(GapMin, GapMax);

        Kind k = (Kind)Random.Range(1, 5);
        if (k == Kind.MostWanted && !spawner.CanSpawnTier(3))
            k = Kind.CrimeWave; // nobody's high enough for tier 3 yet
        Set(k, Duration(k), broadcast: true);
        if (k == Kind.MostWanted)
            spawner.spawnCrime(3);
    }

    /// <summary>Testing: the next event starts on the next frame (ends the current one first).</summary>
    public static void StartNextNow()
    {
        if (Active)
            Set(Kind.None, 0f, broadcast: true);
        nextEventIn = 0.01f;
    }

    /// <summary>Starts (or ends, with None) an event here. Online clients get it from the host.</summary>
    public static void Set(Kind k, float seconds, bool broadcast)
    {
        bool started = k != Kind.None && k != Current;
        Current = k;
        SecondsLeft = seconds;
        if (started)
            CityEventBanner.Announce(k);
        if (broadcast && MultiplayerSession.IsHost && NetworkPlayer.Local != null)
            NetworkPlayer.Local.CityEventRpc((int)k, seconds);
    }

    /// <summary>Host: a player just reached the city, tell them what's going on.</summary>
    public static void HostSendCurrent()
    {
        if (NetworkPlayer.Local != null)
            NetworkPlayer.Local.CityEventRpc((int)(Active ? Current : Kind.None), Active ? SecondsLeft : 0f);
    }

    /// <summary>Clients count down locally between the host's messages.</summary>
    public static void ClientTick(float dt)
    {
        if (Active)
            SecondsLeft = Mathf.Max(0f, SecondsLeft - dt);
    }

    public static void Reset()
    {
        Current = Kind.None;
        SecondsLeft = 0f;
        nextEventIn = -1f;
    }
}

/// <summary>The banner when an event starts, and the countdown pill at the top of the screen.</summary>
public class CityEventBanner : MonoBehaviour
{
    private static CityEventBanner instance;

    private Canvas canvas;
    private RectTransform banner;
    private CanvasGroup bannerGroup;
    private TextMeshProUGUI bannerTitle, bannerBody;
    private RectTransform pill;
    private TextMeshProUGUI pillText;
    private Image pillBg;
    private float bannerTime = -1f;

    private const float BannerSeconds = 4.5f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) =>
        {
            if (scene.name == MultiplayerSession.MenuScene)
                CityEvents.Reset();
        };
    }

    private static CityEventBanner Get()
    {
        if (instance == null)
        {
            GameObject go = new GameObject("CityEvents");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CityEventBanner>();
            instance.Build();
        }
        return instance;
    }

    public static void Announce(CityEvents.Kind k)
    {
        CityEventBanner b = Get();
        b.bannerTitle.text = CityEvents.Title(k);
        b.bannerTitle.color = CityEvents.Tint(k);
        b.bannerBody.text = CityEvents.Description(k);
        b.bannerTime = 0f;
    }

    /// <summary>Makes sure the countdown shows up even if no event started on this machine yet.</summary>
    public static void EnsureExists() => Get();

    private void Build()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("CityEventsCanvas", 150);
        canvas.transform.SetParent(transform, false);

        Image bg = RuntimeUI.Panel("Banner", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -246f),
            new Vector2(820f, 130f), RuntimeUI.PanelColor);
        banner = bg.rectTransform;
        bannerGroup = bg.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.blocksRaycasts = false;
        bannerTitle = RuntimeUI.Text("Title", banner, "", 54, new Vector2(0.5f, 1f), new Vector2(0f, -42f), new Vector2(800f, 70f));
        bannerBody = RuntimeUI.Text("Body", banner, "", 26, new Vector2(0.5f, 0f), new Vector2(0f, 32f), new Vector2(780f, 44f));
        bg.gameObject.SetActive(false);

        pillBg = RuntimeUI.Panel("Countdown", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -132f), // under the compass and its crime names
            new Vector2(360f, 40f), RuntimeUI.PanelColor);
        pill = pillBg.rectTransform;
        pillText = RuntimeUI.Text("Text", pill, "", 24, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(350f, 40f));
        pillText.richText = true;
        pill.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (MultiplayerSession.IsOnline && !MultiplayerSession.IsHost)
            CityEvents.ClientTick(Time.deltaTime);

        // Hidden in a shop or casino game, on any full-screen menu and on the map. A new event's banner
        // waits and plays once you're back.
        bool inCity = CrimeSpawner.Instance != null && !OnlineOverlay.IsOpen && !PauseMenu.IsPausedNow
                      && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == MultiplayerSession.GameScene
                      && !CrimeStoppedCard.AnyOpen && !ProgressScreen.IsOpen && !OfficersScreen.IsOpen
                      && !StationScreen.IsOpen && !SettingsScreen.IsOpen
                      && !(LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen);
        canvas.gameObject.SetActive(inCity);
        if (!inCity)
            return;

        // Banner: drops in, holds, fades out
        if (bannerTime >= 0f)
        {
            if (bannerTime == 0f)
                Juice.EventAlert(); // as it drops in (it waits while you're in a shop or menu)
            bannerTime += Time.unscaledDeltaTime;
            float t = bannerTime;
            float drop = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.4f), 3f);
            float scale = t < 0.4f ? Mathf.Lerp(1.25f, 1f, drop) : 1f;
            banner.anchoredPosition = new Vector2(0f, Mathf.Lerp(80f, -246f, drop));
            banner.localScale = Vector3.one * scale;
            bannerGroup.alpha = t < BannerSeconds - 0.6f ? 1f : Mathf.Clamp01((BannerSeconds - t) / 0.6f);
            banner.gameObject.SetActive(true);
            if (t >= BannerSeconds)
            {
                bannerTime = -1f;
                banner.gameObject.SetActive(false);
            }
        }

        // Countdown
        bool showPill = CityEvents.Active;
        if (pill.gameObject.activeSelf != showPill)
            pill.gameObject.SetActive(showPill);
        if (showPill)
        {
            int s = Mathf.CeilToInt(CityEvents.SecondsLeft);
            Color c = CityEvents.Tint(CityEvents.Current);
            pillText.text = "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + CityEvents.Title(CityEvents.Current)
                            + "</color>  " + (s / 60) + ":" + (s % 60).ToString("00");
            // Below the bounty banner when there is one
            float y = MultiplayerSession.IsOnline && Bounty.Holder != null ? -199f : -132f;
            // Slides down out of the way while an ENTERING district sign shows (they overlapped),
            // and back up after; the sign's own fade drives it, so it moves with the sign
            float clash = Mathf.Max(0f, y + 20f - (DistrictBanner.Bottom - 10f));
            pill.anchoredPosition = new Vector2(0f, y - clash * DistrictBanner.Room);
            // Pulses in the last 10 seconds
            float pulse = s <= 10 ? 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 10f) : 1f;
            pill.localScale = Vector3.one * pulse;
        }
    }
}
