using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The on-foot HUD in the same card style as ACTIVE CRIMES: dark cards with an accent stripe and a
/// header, coloured badges and bars.
///   Top left:     PROFILE (level badge, rank, credits, XP bar, key hints), above ACTIVE CRIMES
///   Bottom left:  VITALS (health bar, shield charges and cooldown, stim)
///   Bottom right: WEAPON (ammo, lethal / non-lethal, reload hint)
///
/// The game's own HUD scripts keep running and writing to the original texts and icons; those are
/// just made invisible and this reads from them, so nothing about how health, shields or ammo work
/// changes. Shows and hides with the original HUD (car, map, crime complete screen).
/// </summary>
public class HudTheme : MonoBehaviour
{
    private static HudTheme instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (instance != null)
            return;
        var go = new GameObject("HudTheme");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<HudTheme>();
    }

    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.82f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Dim = new Color(0.8f, 0.83f, 0.88f);
    private static readonly Color HealthGreen = new Color(0.35f, 0.9f, 0.45f);
    private static readonly Color ShieldBlue = new Color(0.35f, 0.65f, 1f);
    private static readonly Color LethalRed = new Color(0.95f, 0.25f, 0.25f);

    // The original HUD we read from
    private PlayerHealth health;
    private FPShooting shooting;
    private PlayerStats stats;
    private PlayerData data;
    private Canvas hudCanvas;

    // Ours
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform profile, vitals, weapon;
    private TextMeshProUGUI levelNum, rankName, credits, xpText;
    private Image levelBadge, xpFill;
    private Image hpFill, hpTrail, vitalsFlash;
    private TextMeshProUGUI hpText;
    private Image[] pips = new Image[3];
    private Image shieldBar;
    private TextMeshProUGUI shieldText, stimText;
    private Image stimFill;
    private TextMeshProUGUI ammo, mode, reload;
    private Image modeBadge;

    private float shownHp = -1f, trailHp = -1f, lastHp = -1f, flash;
    private int shownCredits = -1, shownLevel = -1;
    private float creditsAnim, levelPop, ammoPop;
    private string lastAmmo;

    private const float Pad = 28f, ProfileW = 360f, ProfileH = 168f, VitalsW = 400f, VitalsH = 178f, WeaponW = 300f, WeaponH = 150f;

    // FPS counter (Settings > Show FPS Counter): its own little chip next to PROFILE, so the cards
    // don't cover it. Shown whenever the original would be, HUD or not.
    private Canvas fpsCanvas;
    private TextMeshProUGUI fpsText;
    private FPSDisplay fps;
    private float fpsSearch;

    private void UpdateFps()
    {
        if (fps == null && (fpsSearch -= Time.unscaledDeltaTime) <= 0f)
        {
            fpsSearch = 1f;
            fps = FindFirstObjectByType<FPSDisplay>();
            if (fps != null && fps.fpsDisplayText != null)
                Hide(fps.fpsDisplayText.transform);
        }
        bool show = fps != null && fps.fpsDisplayText != null && fps.isActiveAndEnabled && fps.fpsDisplayText.enabled
            && !OnlineOverlay.IsOpen; // it sat on top of the shop and casino headers
        if (show && fpsCanvas == null)
        {
            fpsCanvas = RuntimeUI.CreateOverlayCanvas("FpsCanvas", 15);
            fpsCanvas.transform.SetParent(transform, false);
            CanvasGroup g = fpsCanvas.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            Image chip = RuntimeUI.Panel("Fps", fpsCanvas.transform, new Vector2(0f, 1f), new Vector2(Pad + ProfileW + 10f, -Pad), new Vector2(110f, 36f), RuntimeUI.PanelColor);
            chip.rectTransform.pivot = new Vector2(0f, 1f);
            fpsText = RuntimeUI.Text("Text", chip.transform, "", 18, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 36f));
            fpsText.textWrappingMode = TextWrappingModes.NoWrap;
        }
        if (fpsCanvas == null)
            return;
        if (fpsCanvas.gameObject.activeSelf != show)
            fpsCanvas.gameObject.SetActive(show);
        if (show)
        {
            fpsText.text = fps.fpsDisplayText.text;
            // Smooth is green, struggling is yellow, then red
            int n = 0;
            int.TryParse(fps.fpsDisplayText.text.Replace("FPS", "").Trim(), out n);
            fpsText.color = n >= 55 ? HealthGreen : n >= 30 ? new Color(1f, 0.85f, 0.25f) : LethalRed;
        }
    }

    // ---------------------------------------------------------------- "E to ..." prompts

    // The game's own "E to Enter", "[E] to Shop", "Press [E] to Handcuff" texts, shown instead as
    // one key chip under the crosshair: a white E key and the action, in the HUD card style
    private Canvas promptCanvas;
    private RectTransform promptCard;
    private TextMeshProUGUI promptText, promptKey;
    private readonly System.Collections.Generic.List<TMP_Text> prompts = new System.Collections.Generic.List<TMP_Text>();
    private float promptScan, promptAge;
    private string shownPrompt;

    private static bool IsPrompt(string t)
    {
        if (string.IsNullOrEmpty(t)) return false;
        string l = t.Trim().ToLowerInvariant();
        return l.StartsWith("e to ") || l.StartsWith("[e] to ") || l.StartsWith("press [e]") || l.StartsWith("press e ");
    }

    private static string Action(string t)
    {
        string l = t.Trim();
        foreach (string cut in new[] { "Press ", "press " }) if (l.StartsWith(cut)) l = l.Substring(cut.Length);
        if (l.StartsWith("[E]")) l = l.Substring(3); else if (l.StartsWith("E ")) l = l.Substring(1);
        l = l.Trim();
        if (l.StartsWith("to ")) l = l.Substring(3);
        return l.Trim().TrimEnd('!', '.').ToUpperInvariant();
    }

    /// <summary>
    /// Hands a prompt text to the HUD chip straight away, even while it's still empty. Without this a
    /// text that only gets its words for a moment (the handcuff prompt while you catch a goblin) can
    /// be missed by the twice-a-second scan and show in the old style.
    /// </summary>
    public static void TrackPrompt(TMP_Text t)
    {
        if (instance == null || t == null || instance.prompts.Contains(t))
            return;
        instance.prompts.Add(t);
        Hide(t.transform);
    }

    private void UpdatePrompt()
    {
        if ((promptScan -= Time.unscaledDeltaTime) <= 0f)
        {
            promptScan = 0.5f;
            foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (prompts.Contains(t) || t.transform.IsChildOf(transform) || !(IsPrompt(t.text) || t.CompareTag("handcuffText")))
                    continue;
                Canvas c = t.GetComponentInParent<Canvas>(true);
                if (c == null || c.rootCanvas.renderMode == RenderMode.WorldSpace)
                    continue; // over an enemy's head: leave it in the world
                prompts.Add(t);
                Hide(t.transform);
            }
            prompts.RemoveAll(t => t == null);
        }

        string action = null;
        foreach (TMP_Text t in prompts)
            if (t != null && t.isActiveAndEnabled && IsPrompt(t.text)) // a shop's prompt is gone once the shop closes
            {
                action = Action(t.text);
                break;
            }
        if (PauseMenu.IsPausedNow || CrimeStoppedCard.AnyOpen || ProgressScreen.IsOpen || (OfficersScreen.IsOpen || StationScreen.IsOpen)
            || OnlineOverlay.IsOpen) // inside a shop: the city prompt you walked in through stays on behind it
            action = null;

        if (action != null && promptCanvas == null)
        {
            promptCanvas = RuntimeUI.CreateOverlayCanvas("PromptCanvas", 13);
            promptCanvas.transform.SetParent(transform, false);
            CanvasGroup g = promptCanvas.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            Image bg = RuntimeUI.Panel("Prompt", promptCanvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -150f), new Vector2(260f, 50f), RowColor);
            promptCard = bg.rectTransform;
            Image stripe = RuntimeUI.Panel("Stripe", bg.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 50f), MultiplayerUIStyle.Current.accentColor);
            stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
            Image key = RuntimeUI.Panel("Key", bg.transform, new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(36f, 34f), new Color(1f, 1f, 1f, 0.95f));
            key.rectTransform.pivot = new Vector2(0f, 0.5f);
            TextMeshProUGUI k = RuntimeUI.Text("E", key.transform, "E", 22, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36f, 34f));
            k.color = new Color(0.08f, 0.08f, 0.1f);
            k.fontStyle = FontStyles.Bold;
            k.enableAutoSizing = true;
            k.fontSizeMin = 10f;
            k.fontSizeMax = 22f;
            promptKey = k;
            promptText = RuntimeUI.Text("Action", bg.transform, "", 22, new Vector2(0f, 0.5f), new Vector2(68f, 0f), new Vector2(400f, 44f), TextAlignmentOptions.Left);
            promptText.rectTransform.pivot = new Vector2(0f, 0.5f);
            promptText.textWrappingMode = TextWrappingModes.NoWrap;
        }
        if (promptCanvas == null)
            return;

        bool on = action != null;
        if (promptCanvas.gameObject.activeSelf != on)
            promptCanvas.gameObject.SetActive(on);
        if (!on)
        {
            shownPrompt = null;
            return;
        }
        if (action != shownPrompt)
        {
            shownPrompt = action;
            promptText.text = action;
            if (promptKey != null) promptKey.text = GameInput.Label(GameAction.Interact);
            promptCard.sizeDelta = new Vector2(68f + promptText.GetPreferredValues(action).x + 22f, 50f);
            promptAge = 0f;
        }
        // Pops up, then breathes gently
        promptAge += Time.unscaledDeltaTime;
        float pop = promptAge < 0.15f ? Mathf.Lerp(0.7f, 1.06f, promptAge / 0.15f) : Mathf.Lerp(1.06f, 1f, Mathf.Clamp01((promptAge - 0.15f) / 0.1f));
        promptCard.localScale = Vector3.one * pop * (1f + 0.02f * Mathf.Sin(Time.unscaledTime * 4f));
    }

    private void Update()
    {
        UpdateFps();
        UpdatePrompt();
        RefreshBoundChips();
        if (LocalPlayer.Health != health || health == null)
        {
            if (!Bind())
            {
                if (canvas != null) canvas.gameObject.SetActive(false);
                return;
            }
        }

        // On foot, in the car, or with the big map open: each has its own set of cards
        PlayerMap map = LocalPlayer.Map;
        HideCarAndMapOriginals(map);
        bool mapOpen = map != null && map.isMapOpen;
        bool carHud = map != null && map.carHUD != null && map.carHUD.activeInHierarchy;
        bool footHud = hudCanvas != null && hudCanvas.gameObject.activeInHierarchy && hudCanvas.enabled;
        bool inCar = LocalPlayer.IsInCar;
        bool show = (footHud || carHud || mapOpen)
                    && !PauseMenu.IsPausedNow && !ProgressScreen.IsOpen && !(OfficersScreen.IsOpen || StationScreen.IsOpen) && !OnlineOverlay.IsOpen && !CrimeStoppedCard.AnyOpen;
        if (canvas.gameObject.activeSelf != show)
            canvas.gameObject.SetActive(show);
        if (!show)
            return;

        bool onFoot = footHud && !inCar && !mapOpen;
        bool driving = inCar && !mapOpen;
        SetActive(profile, !mapOpen);
        SetActive(vitals, onFoot);
        SetActive(weapon, onFoot);
        SetActive(carCard, driving);
        SetActive(controlsCard, driving);
        SetActive(mapCard, mapOpen);

        float dt = Time.unscaledDeltaTime;
        UpdateGains();
        AnimatePops(dt);
        if (!mapOpen)
            UpdateProfile(dt);
        if (onFoot)
        {
            UpdateVitals(dt);
            UpdateWeapon(dt);
        }
        if (driving)
            UpdateCar(dt);
    }

    // ---------------------------------------------------------------- Reward orbs land here

    private float profilePulse;

    /// <summary>Where the PROFILE card is on screen (pixels), if it's showing.</summary>
    public static bool ProfileScreenPoint(out Vector2 point)
    {
        point = Vector2.zero;
        if (instance == null || instance.profile == null || !instance.profile.gameObject.activeInHierarchy)
            return false;
        RectTransform r = instance.profile;
        point = RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
        return true;
    }

    /// <summary>The PROFILE card bumps as the coins and XP land.</summary>
    public static void PulseProfile()
    {
        if (instance != null)
            instance.profilePulse = 1f;
    }

    private static void SetActive(Component c, bool on)
    {
        if (c != null && c.gameObject.activeSelf != on)
            c.gameObject.SetActive(on);
    }

    // ---------------------------------------------------------------- Car and map

    private RectTransform carCard, controlsCard, mapCard;
    private TextMeshProUGUI speedText, sirenText;
    private Image speedFill, sirenBadge;
    private TMP_Text carSpeedSource;
    private GameObject hiddenCarHud, hiddenMapText;
    private float shownSpeed;
    private const float MaxMph = 50f; // the car's speedometer tops out here

    // The car HUD's and the big map's own texts: hidden, the cards show them instead
    private void HideCarAndMapOriginals(PlayerMap map)
    {
        if (map == null)
            return;
        if (map.carHUD != null && map.carHUD != hiddenCarHud)
        {
            hiddenCarHud = map.carHUD;
            Transform root = map.carHUD.transform;
            Transform speed = Find(root, "MPH_Number");
            carSpeedSource = speed != null ? speed.GetComponent<TMP_Text>() : null;
            Hide(speed);
            Hide(Find(root, "MPH_Abreviation"));
            Hide(Find(root, "ControlsText"));
            Hide(Find(root, "ExitCarToPause"));
            Hide(Find(root, "MapIcon"));
        }
        if (map.mapToggleText != null && map.mapToggleText != hiddenMapText)
        {
            hiddenMapText = map.mapToggleText;
            Hide(map.mapToggleText.transform);
        }
    }

    private void BuildCarAndMap()
    {
        // CRUISER, bottom right: speed and the light bar
        carCard = Card("CRUISER", new Vector2(1f, 0f), new Vector2(-Pad, Pad), WeaponW, WeaponH, out _);
        sirenBadge = RuntimeUI.Panel("Siren", carCard, new Vector2(1f, 1f), new Vector2(-8f, -18f), new Vector2(130f, 26f), new Color(1f, 1f, 1f, 0.2f));
        sirenBadge.rectTransform.pivot = new Vector2(1f, 0.5f);
        sirenText = RuntimeUI.Text("SirenText", sirenBadge.transform, "SIREN OFF", 16, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130f, 26f));
        sirenText.fontStyle = FontStyles.Bold;
        speedText = RuntimeUI.Text("Speed", carCard, "0", 58, new Vector2(0f, 1f), new Vector2(20f, -80f), new Vector2(150f, 70f), TextAlignmentOptions.Left);
        speedText.rectTransform.pivot = new Vector2(0f, 0.5f);
        speedText.fontStyle = FontStyles.Bold;
        Label(carCard, "MPH", 20, new Vector2(150f, -88f), 80f).color = Dim;
        speedFill = Bar(carCard, new Vector2(20f, -126f), WeaponW - 40f, 8f, Gold, out _);

        // CONTROLS, bottom left
        controlsCard = Card("DRIVING", new Vector2(0f, 0f), new Vector2(Pad, Pad), VitalsW, VitalsH, out _);
        string K(GameAction a) => GameInput.KeyLabel(GameInput.Key(a));
        string[,] rows = { { K(GameAction.Forward), K(GameAction.Back), "Gas / reverse" }, { K(GameAction.Left), K(GameAction.Right), "Steer" },
            { K(GameAction.Brake), "", "Brake" }, { K(GameAction.Use), "", "Lights and siren" }, { K(GameAction.Interact), "", "Get out" }, { "ESC", "", "Pause" } };
        for (int i = 0; i < rows.GetLength(0); i++)
        {
            float y = -54f - i * 24f;
            float x = 16f;
            KeyChip(controlsCard, rows[i, 0], new Vector2(x, y));
            x += 16f + rows[i, 0].Length * 12f + 6f;
            if (rows[i, 1].Length > 0)
            {
                KeyChip(controlsCard, rows[i, 1], new Vector2(x, y));
                x += 16f + rows[i, 1].Length * 12f + 6f;
            }
            Label(controlsCard, rows[i, 2], 17, new Vector2(Mathf.Max(x, 110f), y), 260f).color = Dim;
        }
        // Space for the rows: the card grows to fit them
        controlsCard.sizeDelta = new Vector2(VitalsW, 54f + rows.GetLength(0) * 24f + 8f);

        // CITY MAP, top left, while the big map is open (just the key to close it)
        mapCard = Card("CITY MAP", new Vector2(0f, 1f), new Vector2(Pad, -Pad), 300f, 300f, out _);
        BoundChip(mapCard, GameAction.Map, new Vector2(16f, -56f));
        Label(mapCard, "Close the map", 17, new Vector2(70f, -56f), 200f).color = Dim;
        mapCard.sizeDelta = new Vector2(300f, 84f);

        carCard.gameObject.SetActive(false);
        controlsCard.gameObject.SetActive(false);
        mapCard.gameObject.SetActive(false);
    }

    private void UpdateCar(float dt)
    {
        float mph = 0f;
        if (carSpeedSource != null)
            float.TryParse(carSpeedSource.text, out mph);
        shownSpeed = Mathf.Lerp(shownSpeed, mph, 1f - Mathf.Exp(-12f * dt));
        speedText.text = Mathf.RoundToInt(shownSpeed).ToString();
        speedFill.rectTransform.sizeDelta = new Vector2((WeaponW - 40f) * Mathf.Clamp01(shownSpeed / MaxMph), 8f);

        EnterCarScript car = LocalPlayer.Car;
        bool on = car != null && car.areLightsOn;
        bool red = Mathf.Repeat(Time.unscaledTime * 3f, 1f) < 0.5f;
        sirenBadge.color = on ? (red ? new Color(0.95f, 0.25f, 0.25f) : new Color(0.3f, 0.5f, 1f)) : new Color(1f, 1f, 1f, 0.2f);
        sirenText.text = on ? "SIREN ON" : "SIREN OFF";
        sirenText.color = on ? new Color(0.06f, 0.06f, 0.08f) : Dim;
    }

    // ---------------------------------------------------------------- Setup

    private bool Bind()
    {
        health = LocalPlayer.Health;
        shooting = LocalPlayer.Shooting;
        stats = LocalPlayer.Stats;
        data = LocalPlayer.Data;
        if (health == null || shooting == null || stats == null || health.HealthText == null)
            return false;
        Canvas c = health.HealthText.GetComponentInParent<Canvas>(true);
        hudCanvas = c != null ? c.rootCanvas : null;
        if (hudCanvas == null)
            return false;

        // Hide the old readouts (their scripts still update them)
        Transform root = hudCanvas.transform;
        Hide(health.HealthText != null ? health.HealthText.transform : null);
        Hide(Find(root, "PlayerValues"));
        Hide(Find(root, "ShieldText"));
        Hide(Find(root, "ShieldCoolDownBar"));
        Hide(Find(root, "ShieldIcons"));
        Hide(shooting.bulletsText != null ? shooting.bulletsText.transform : null);
        Hide(shooting.reloadText != null ? shooting.reloadText.transform : null);
        Hide(Find(root, "StimIcon"));
        Hide(Find(root, "MapIcon"));
        Hide(Find(root, "Lethal/NonLethal Text"));

        if (canvas == null)
            Build();
        shownHp = trailHp = lastHp = -1f;
        shownCredits = shownLevel = -1;
        return true;
    }

    private static Transform Find(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name)
                return t;
        return null;
    }

    private static void Hide(Transform t)
    {
        if (t == null)
            return;
        CanvasGroup g = t.GetComponent<CanvasGroup>();
        if (g == null)
            g = t.gameObject.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        g.blocksRaycasts = false;
        g.interactable = false;
        g.ignoreParentGroups = false;
    }

    private RectTransform Card(string title, Vector2 anchor, Vector2 pos, float w, float h, out TextMeshProUGUI header)
    {
        RectTransform card = RuntimeUI.Rect(title, canvas.transform, anchor, pos, new Vector2(w, h));
        card.pivot = anchor;
        Image bg = RuntimeUI.Panel("Body", card, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, RowColor);
        RuntimeUI.Stretch(bg.rectTransform);
        Image head = RuntimeUI.Panel("Header", card, new Vector2(0f, 1f), Vector2.zero, new Vector2(w, 36f), RuntimeUI.PanelColor);
        head.rectTransform.pivot = new Vector2(0f, 1f);
        Image stripe = RuntimeUI.Panel("Stripe", head.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 36f), MultiplayerUIStyle.Current.accentColor);
        stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
        header = RuntimeUI.Text("Title", head.transform, title, 20, new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(w - 30f, 36f), TextAlignmentOptions.Left);
        header.rectTransform.pivot = new Vector2(0f, 0.5f);
        header.richText = true;
        return card;
    }

    private static Image Bar(Transform parent, Vector2 pos, float w, float h, Color color, out Image back)
    {
        back = RuntimeUI.Panel("BarBack", parent, new Vector2(0f, 1f), pos, new Vector2(w, h), new Color(1f, 1f, 1f, 0.12f));
        back.rectTransform.pivot = new Vector2(0f, 0.5f);
        Image fill = RuntimeUI.Panel("BarFill", back.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(w, h), color);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        return fill;
    }

    private static TextMeshProUGUI Label(Transform parent, string text, float size, Vector2 pos, float w, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        TextMeshProUGUI t = RuntimeUI.Text(text, parent, text, size, new Vector2(0f, 1f), pos, new Vector2(w, 32f), align);
        t.rectTransform.pivot = new Vector2(0f, 0.5f);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        return t;
    }

    // Chips that show a rebindable key (or the controller button), kept up to date
    private readonly System.Collections.Generic.List<(TextMeshProUGUI text, GameAction action)> boundChips =
        new System.Collections.Generic.List<(TextMeshProUGUI, GameAction)>();

    private void BoundChip(Transform parent, GameAction action, Vector2 pos)
    {
        boundChips.Add((KeyChip(parent, GameInput.Label(action), pos), action));
    }

    private void RefreshBoundChips()
    {
        foreach (var (text, action) in boundChips)
        {
            if (text == null) continue;
            string label = GameInput.Label(action);
            if (text.text == label) continue;
            text.text = label;
            RectTransform chip = (RectTransform)text.transform.parent;
            chip.sizeDelta = new Vector2(16f + label.Length * 12f, 26f);
            text.rectTransform.sizeDelta = chip.sizeDelta;
        }
    }

    private static TextMeshProUGUI KeyChip(Transform parent, string key, Vector2 pos)
    {
        Image chip = RuntimeUI.Panel("Key " + key, parent, new Vector2(0f, 1f), pos, new Vector2(16f + key.Length * 12f, 26f), new Color(1f, 1f, 1f, 0.9f));
        chip.rectTransform.pivot = new Vector2(0f, 0.5f);
        TextMeshProUGUI t = RuntimeUI.Text("Key", chip.transform, key, 16, new Vector2(0.5f, 0.5f), Vector2.zero, chip.rectTransform.sizeDelta);
        t.color = new Color(0.08f, 0.08f, 0.1f);
        t.fontStyle = FontStyles.Bold;
        return t;
    }

    private void Build()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("HudThemeCanvas", 13);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // PROFILE, top left, right above ACTIVE CRIMES
        profile = Card("PROFILE", new Vector2(0f, 1f), new Vector2(Pad, -Pad), ProfileW, ProfileH, out _);
        levelBadge = RuntimeUI.Panel("LevelBadge", profile, new Vector2(0f, 1f), new Vector2(14f, -46f), new Vector2(62f, 62f), Gold);
        levelBadge.rectTransform.pivot = new Vector2(0f, 1f);
        levelNum = RuntimeUI.Text("Level", levelBadge.transform, "1", 32, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(62f, 62f));
        levelNum.color = new Color(0.08f, 0.08f, 0.1f);
        levelNum.fontStyle = FontStyles.Bold;
        rankName = Label(profile, "OFFICER", 24, new Vector2(90f, -62f), 250f);
        credits = Label(profile, "$0", 24, new Vector2(90f, -92f), 250f);
        credits.color = new Color(0.45f, 0.95f, 0.55f);
        xpFill = Bar(profile, new Vector2(14f, -122f), ProfileW - 28f, 8f, Gold, out _);
        xpText = Label(profile, "", 15, new Vector2(14f, -138f), ProfileW - 28f, TextAlignmentOptions.Right);
        xpText.color = Dim;
        BoundChip(profile, GameAction.Map, new Vector2(14f, -150f));
        Label(profile, "Map", 16, new Vector2(70f, -150f), 60f).color = Dim;
        BoundChip(profile, GameAction.Progress, new Vector2(120f, -150f));
        Label(profile, "Career", 16, new Vector2(150f, -150f), 80f).color = Dim;

        // VITALS, bottom left
        vitals = Card("VITALS", new Vector2(0f, 0f), new Vector2(Pad, Pad), VitalsW, VitalsH, out _);
        vitalsFlash = RuntimeUI.Panel("Flash", vitals, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(1f, 0.15f, 0.15f, 0f));
        RuntimeUI.Stretch(vitalsFlash.rectTransform);
        Label(vitals, "HP", 20, new Vector2(16f, -60f), 60f).color = Dim;
        hpTrail = Bar(vitals, new Vector2(80f, -60f), 220f, 16f, new Color(1f, 1f, 1f, 0.75f), out Image hpBack);
        hpFill = RuntimeUI.Panel("HpFill", hpBack.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(220f, 16f), HealthGreen);
        hpFill.rectTransform.pivot = new Vector2(0f, 0.5f);
        hpText = Label(vitals, "", 22, new Vector2(310f, -60f), 80f, TextAlignmentOptions.Right);

        Label(vitals, "SHIELD", 18, new Vector2(16f, -102f), 80f).color = Dim;
        for (int i = 0; i < pips.Length; i++)
        {
            pips[i] = RuntimeUI.Panel("Pip" + i, vitals, new Vector2(0f, 1f), new Vector2(96f + i * 32f, -102f), new Vector2(26f, 14f), ShieldBlue);
            pips[i].rectTransform.pivot = new Vector2(0f, 0.5f);
        }
        shieldBar = Bar(vitals, new Vector2(96f, -114f), 90f, 3f, ShieldBlue, out _);
        shieldText = Label(vitals, "", 17, new Vector2(196f, -102f), 190f, TextAlignmentOptions.Right);

        BoundChip(vitals, GameAction.Use, new Vector2(16f, -144f));
        Label(vitals, "STIM", 18, new Vector2(48f, -144f), 70f).color = Dim;
        stimFill = Bar(vitals, new Vector2(110f, -144f), 120f, 8f, HealthGreen, out _);
        stimText = Label(vitals, "", 17, new Vector2(236f, -144f), 150f, TextAlignmentOptions.Right);

        // WEAPON, bottom right
        weapon = Card("WEAPON", new Vector2(1f, 0f), new Vector2(-Pad, Pad), WeaponW, WeaponH, out _);
        modeBadge = RuntimeUI.Panel("Mode", weapon, new Vector2(1f, 1f), new Vector2(-8f, -18f), new Vector2(130f, 26f), LethalRed);
        modeBadge.rectTransform.pivot = new Vector2(1f, 0.5f);
        mode = RuntimeUI.Text("ModeText", modeBadge.transform, "LETHAL", 16, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130f, 26f));
        mode.color = new Color(0.08f, 0.08f, 0.1f);
        mode.fontStyle = FontStyles.Bold;
        ammo = RuntimeUI.Text("Ammo", weapon, "", 58, new Vector2(0f, 1f), new Vector2(20f, -82f), new Vector2(WeaponW - 40f, 70f), TextAlignmentOptions.Left);
        ammo.rectTransform.pivot = new Vector2(0f, 0.5f);
        ammo.fontStyle = FontStyles.Bold;
        reload = Label(weapon, "", 18, new Vector2(20f, -128f), WeaponW - 40f);
        reload.color = Gold;

        BuildCarAndMap();
    }

    // ---------------------------------------------------------------- Gains

    // "+250 XP" and "+$120" pop out of the PROFILE card whenever you earn something (crimes, your
    // officers, cash bags). Anything earned while the HUD was hidden (the crime complete screen)
    // pops as soon as it's back.
    private int seenXP = -1, seenCredits = -1, seenLevel = -1;

    private class Pop
    {
        public RectTransform rect;
        public TextMeshProUGUI text;
        public float age, delay;
        public Vector2 from;
    }
    private readonly System.Collections.Generic.List<Pop> pops = new System.Collections.Generic.List<Pop>();

    private void UpdateGains()
    {
        if (seenXP < 0)
        {
            seenXP = ShiftStats.XP;
            seenCredits = ShiftStats.Credits;
            seenLevel = data != null ? data.level : -1;
            return;
        }
        float delay = 0.15f; // after the HUD has faded back in
        if (ShiftStats.XP > seenXP)
        {
            AddPop("+" + (ShiftStats.XP - seenXP) + " XP", Gold, new Vector2(Pad + 230f, -Pad - 122f), delay);
            delay += 0.25f;
        }
        if (ShiftStats.Credits > seenCredits)
        {
            AddPop("+$" + (ShiftStats.Credits - seenCredits).ToString("N0"), new Color(0.45f, 0.95f, 0.55f), new Vector2(Pad + 230f, -Pad - 92f), delay);
            delay += 0.25f;
        }
        if (data != null && seenLevel > 0 && data.level > seenLevel)
            {
                AddPop("LEVEL UP!", Gold, new Vector2(Pad + 46f, -Pad - 60f), delay, 34f);
                Juice.LevelUp();
            }
        seenXP = ShiftStats.XP;
        seenCredits = ShiftStats.Credits;
        if (data != null) seenLevel = data.level;
    }

    private void AddPop(string text, Color color, Vector2 at, float delay, float size = 30f)
    {
        TextMeshProUGUI t = RuntimeUI.Text("Pop", canvas.transform, text, size, new Vector2(0f, 1f), at, new Vector2(320f, 50f), TextAlignmentOptions.Left);
        t.rectTransform.pivot = new Vector2(0f, 0.5f);
        t.color = color;
        t.fontStyle = FontStyles.Bold;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 200);
        t.alpha = 0f;
        pops.Add(new Pop { rect = t.rectTransform, text = t, delay = delay, from = at });
    }

    private void AnimatePops(float dt)
    {
        for (int i = pops.Count - 1; i >= 0; i--)
        {
            Pop p = pops[i];
            if (p.rect == null) { pops.RemoveAt(i); continue; }
            if (p.delay > 0f) { p.delay -= dt; continue; }
            p.age += dt;
            // Pops in big, settles, drifts right and up, fades
            float inK = Mathf.Clamp01(p.age / 0.18f);
            float scale = p.age < 0.18f ? Mathf.Lerp(1.6f, 1f, inK) : 1f;
            p.rect.localScale = Vector3.one * scale;
            p.rect.anchoredPosition = p.from + new Vector2(30f * Mathf.Min(p.age, 1f), 26f * p.age);
            p.text.alpha = p.age < 1.2f ? inK : Mathf.Clamp01(1f - (p.age - 1.2f) / 0.5f);
            if (p.age > 1.7f)
            {
                Destroy(p.rect.gameObject);
                pops.RemoveAt(i);
            }
        }
    }

    // ---------------------------------------------------------------- Live

    private void UpdateProfile(float dt)
    {
        if (data == null)
            data = LocalPlayer.Data;
        if (data == null)
            return;

        if (shownLevel != data.level)
        {
            if (shownLevel > 0)
                levelPop = 1f;
            shownLevel = data.level;
            levelNum.text = data.level.ToString();
            rankName.text = Ranks.Name(Ranks.For(data.level)).ToUpper();
        }
        levelPop = Mathf.MoveTowards(levelPop, 0f, dt * 1.5f);
        profilePulse = Mathf.MoveTowards(profilePulse, 0f, dt * 2.5f);
        profile.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin(profilePulse * Mathf.PI));
        levelBadge.rectTransform.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(levelPop * Mathf.PI));

        // Credits count up (or down) instead of jumping
        if (shownCredits < 0)
            creditsAnim = shownCredits = data.credits;
        if (shownCredits != data.credits)
        {
            creditsAnim = Mathf.MoveTowards(creditsAnim, data.credits, Mathf.Max(1f, Mathf.Abs(data.credits - creditsAnim) * 6f) * dt);
            int now = Mathf.RoundToInt(creditsAnim);
            if (now != shownCredits)
                shownCredits = now;
            credits.color = data.credits > shownCredits || Mathf.Abs(data.credits - creditsAnim) > 0.5f ? Gold : new Color(0.45f, 0.95f, 0.55f);
        }
        else
            credits.color = new Color(0.45f, 0.95f, 0.55f);
        credits.text = "$" + shownCredits.ToString("N0");

        float k = data.xpToNextLevel > 0 ? Mathf.Clamp01((float)data.xp / data.xpToNextLevel) : 0f;
        RectTransform fr = xpFill.rectTransform;
        float w = Mathf.Lerp(fr.sizeDelta.x, (ProfileW - 28f) * k, 1f - Mathf.Exp(-8f * dt));
        fr.sizeDelta = new Vector2(w, fr.sizeDelta.y);
        xpText.text = data.xp + " / " + data.xpToNextLevel + " XP";
    }

    private void UpdateVitals(float dt)
    {
        float max = Mathf.Max(1f, stats.maxHealth);
        float hp = Mathf.Clamp(stats.health, 0f, max);
        if (shownHp < 0f) shownHp = trailHp = lastHp = hp;
        if (hp < lastHp - 0.01f)
            flash = 1f; // took damage
        lastHp = hp;

        shownHp = Mathf.Lerp(shownHp, hp, 1f - Mathf.Exp(-14f * dt));
        // The white trail catches up after a moment, showing the chunk you just lost
        trailHp = hp > trailHp ? hp : Mathf.MoveTowards(trailHp, hp, max * 0.5f * dt);
        float k = shownHp / max;
        hpFill.rectTransform.sizeDelta = new Vector2(220f * k, 16f);
        hpTrail.rectTransform.sizeDelta = new Vector2(220f * Mathf.Max(trailHp, shownHp) / max, 16f);
        hpFill.color = k > 0.6f ? HealthGreen : k > 0.3f ? new Color(1f, 0.85f, 0.25f) : LethalRed;
        hpText.text = Mathf.CeilToInt(hp).ToString();
        hpText.color = k > 0.3f ? Color.white : Color.Lerp(LethalRed, Color.white, Mathf.PingPong(Time.unscaledTime * 3f, 1f));

        flash = Mathf.MoveTowards(flash, 0f, dt * 3f);
        vitalsFlash.color = new Color(1f, 0.15f, 0.15f, flash * 0.35f);
        vitals.anchoredPosition = new Vector2(Pad + Random.Range(-1f, 1f) * 5f * flash, Pad + Random.Range(-1f, 1f) * 5f * flash);

        // Shield charges: the old icons are bright while a charge is left
        Image[] icons = health.shieldIcons;
        for (int i = 0; i < pips.Length; i++)
        {
            bool exists = icons != null && i < icons.Length && icons[i] != null;
            pips[i].gameObject.SetActive(exists);
            if (!exists) continue;
            bool on = icons[i].enabled && icons[i].color.a > 0.6f;
            pips[i].color = on ? ShieldBlue : new Color(1f, 1f, 1f, icons[i].enabled ? 0.15f : 0.05f);
        }
        bool cooling = shooting.shieldCooldownBar != null && shooting.shieldCooldownBar.gameObject.activeSelf && shooting.shieldCooldownBar.fillAmount > 0f;
        shieldBar.transform.parent.gameObject.SetActive(cooling);
        if (cooling)
            shieldBar.rectTransform.sizeDelta = new Vector2(90f * Mathf.Clamp01(shooting.shieldCooldownBar.fillAmount), 3f);
        string st = shooting.shieldStatusText != null ? shooting.shieldStatusText.text : "";
        shieldText.text = st.Replace("Shield ", "").ToUpper();
        shieldText.color = st.Contains("Ready") ? ShieldBlue : st.Contains("Active") ? Color.white : Gold;

        // Stim
        float stim = health.stimCooldownIcon != null ? Mathf.Clamp01(health.stimCooldownIcon.fillAmount) : 1f;
        stimFill.rectTransform.sizeDelta = new Vector2(120f * stim, 8f);
        bool stimReady = health.stimStatus == null || health.stimStatus.text.Contains("Ready");
        stimFill.color = stimReady ? HealthGreen : Gold;
        stimText.text = health.stimStatus != null ? health.stimStatus.text.ToUpper() : "";
        stimText.color = stimReady ? HealthGreen : Gold;
    }

    private void UpdateWeapon(float dt)
    {
        string a = shooting.bulletsText != null ? shooting.bulletsText.text : "";
        bool melee = shooting.currentWeapon != FPShooting.WeaponType.Gun;
        if (a != lastAmmo)
        {
            if (!melee && lastAmmo != null)
                ammoPop = 1f;
            lastAmmo = a;
        }
        ammoPop = Mathf.MoveTowards(ammoPop, 0f, dt * 6f);
        FPShooting.WeaponType w = shooting.currentWeapon;
        ammo.text = w == FPShooting.WeaponType.Melee ? "BATON" : w == FPShooting.WeaponType.None ? "UNARMED" : melee ? "-" : a;
        ammo.fontSize = melee ? 44 : 58;
        ammo.rectTransform.localScale = Vector3.one * (1f + 0.12f * ammoPop);
        bool low = !melee && int.TryParse(a, out int n) && n <= 3;
        ammo.color = low ? Color.Lerp(LethalRed, Color.white, Mathf.PingPong(Time.unscaledTime * 3f, 1f)) : Color.white;

        string r = shooting.reloadText != null && shooting.reloadText.gameObject.activeInHierarchy ? shooting.reloadText.text : "";
        reload.text = r;
        reload.alpha = 0.6f + 0.4f * Mathf.PingPong(Time.unscaledTime * 2f, 1f);

        mode.text = w == FPShooting.WeaponType.Gun ? "LETHAL" : w == FPShooting.WeaponType.Melee ? "NON-LETHAL" : "UNARMED";
        modeBadge.color = w == FPShooting.WeaponType.Gun ? LethalRed : w == FPShooting.WeaponType.Melee ? ShieldBlue : new Color(0.6f, 0.6f, 0.65f);

        // In a safe zone (station, shops) the card says so, in the HUD's style (the old "Safe Zone"
        // text sat under the HUD)
        if (shooting.isInNoWeaponZone)
        {
            ammo.text = "SAFE ZONE";
            ammo.fontSize = 40;
            ammo.color = HealthGreen;
            mode.text = "HOLSTERED";
            modeBadge.color = new Color(0.2f, 0.6f, 0.3f);
        }
    }
}
