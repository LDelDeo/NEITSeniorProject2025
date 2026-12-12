using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The shop screen the camo shop and the garage share, styled like the upgrade skill tree and the
/// HUD: a header bar with your credits, a list of rows down the left (tabs on top), and a details
/// card bottom right with one big BUY / EQUIP button. The 3D showcase in the middle of the scene
/// stays visible behind it.
///
/// Click a row (or Up/Down) to look at it on the showcase, click it again (or the button, or Enter)
/// to buy or equip it. Hovering a row previews it without picking it. Q/E switch tabs, Esc leaves.
/// The shops hand it their items with callbacks, so prices, saving and achievements stay theirs.
/// </summary>
public class TechShop : MonoBehaviour
{
    public class Item
    {
        public string name;
        public string caption;              // small line under the name: "WRAP", "STARTER", ...
        public Color? swatch;               // a colour chip in front of the name
        public int price;
        public Func<bool> isOwned;
        public Func<bool> isEquipped;
        public Func<string> lockReason;     // empty or null when it can be bought
        public Func<float> unlockProgress;  // 0..1 toward the lock's goal, or null
        public Action onBought;             // save it as owned (the credits are already spent)
        public Action onEquip;
        public Action onPreview;

        internal RectTransform row, slide;
        internal Image bg, stripe, chip, flash;
        internal Outline outline;
        internal CanvasGroup fade;
        internal TextMeshProUGUI label, sub, chipText;
        internal float flashAge = 99f, slideIn, nudge;

        public bool Owned => isOwned == null || isOwned();
        public bool Equipped => isEquipped != null && isEquipped();
        public string Locked => lockReason != null ? lockReason() : null;
    }

    private class Tab
    {
        public string name, blurb;
        public Color color;
        public List<Item> items;
        public Action onShown;
        public Image buttonBg;
        public TextMeshProUGUI buttonText;
        public int focus = -1;
    }

    // Same palette as the skill tree and the HUD rows
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.88f);
    private static readonly Color RowFocus = new Color(0.10f, 0.14f, 0.22f, 0.95f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Poor = new Color(1f, 0.4f, 0.35f);
    private static readonly Color Good = new Color(0.35f, 0.90f, 0.45f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.5f);
    private static readonly Color Disabled = new Color(0.22f, 0.24f, 0.29f, 1f);

    private const float ListWidth = 620f;
    private const float ListHeight = 780f;
    private const float TabHeight = 54f;
    private const float RowHeight = 76f;
    private const float RowStep = 84f;
    private const float ListX = 370f;   // from the left edge
    private const float ListY = -30f;

    private Func<int> credits;
    private Action<int> spend;
    private Action exit;
    private Func<string> headerInfo;
    private Color accent;

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform root, listPanel, viewport, content, tabStrip;
    private TextMeshProUGUI creditsText, infoText, countText, blurbText;
    private RectTransform creditPop;
    private TextMeshProUGUI creditPopText;
    private float creditPopAge = 99f, creditShake;

    private Image dStripe, dBar, dBarBack, actionBg;
    private TextMeshProUGUI dName, dTag, dStatus, actionText;
    private Button action;

    private readonly List<Tab> tabs = new List<Tab>();
    private Tab tab;
    private Item hovered;
    private AudioSource audioSource;
    private float shownFor, navHold;
    private int navDir;

    // ---------------------------------------------------------------- Setup

    public static TechShop Create(GameObject host, string title, string subtitle, Color accent,
        Func<int> credits, Action<int> spend, Action exit, Func<string> headerInfo = null)
    {
        TechShop shop = host.AddComponent<TechShop>();
        shop.credits = credits;
        shop.spend = spend;
        shop.exit = exit;
        shop.headerInfo = headerInfo;
        shop.accent = accent;
        shop.Build(title, subtitle);
        shop.StartCoroutine(shop.FrameShowcase());
        return shop;
    }

    // ---------------------------------------------------------------- Showcase framing

    // The clear part of the screen: right of the list, above the details card, under the header
    // (0-1 of the screen, from the bottom left)
    private static readonly Rect ShowcaseArea = Rect.MinMaxRect(0.42f, 0.40f, 0.97f, 0.88f);

    /// <summary>
    /// The scenes' cameras were set up before this screen existed, so the spinning gun / car sat
    /// behind the details card. Shift the camera's picture (not the camera, so the perspective stays
    /// the same) to put the showcase in the clear area, and widen the view a little if it's too big.
    /// </summary>
    private System.Collections.IEnumerator FrameShowcase()
    {
        yield return null; // the shop builds its showcase in Start
        yield return null;
        ShowcaseSpinner spinner = null;
        foreach (ShowcaseSpinner s in FindObjectsByType<ShowcaseSpinner>(FindObjectsSortMode.None))
            if (s.gameObject.scene == gameObject.scene) { spinner = s; break; }
        Camera cam = null;
        foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if (c.isActiveAndEnabled && c.gameObject.scene == gameObject.scene && c.targetTexture == null && (cam == null || c.depth > cam.depth))
                cam = c;
        if (spinner == null || cam == null || cam.orthographic)
            yield break;

        bool any = false;
        Bounds b = default;
        foreach (Renderer r in spinner.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any)
            yield break;

        // It spins, so use a circle around its middle as wide as its widest turn
        Vector3 view = cam.WorldToViewportPoint(b.center);
        if (view.z <= 0f)
            yield break;
        float radius = Mathf.Max(new Vector2(b.extents.x, b.extents.z).magnitude, b.extents.y);
        float tanHalf = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float tall = radius / (view.z * tanHalf);              // its height as a part of the screen
        float wide = tall / cam.aspect;
        float fit = Mathf.Max(tall / (ShowcaseArea.height * 0.95f), wide / (ShowcaseArea.width * 0.95f), 1f);
        float fov = fit > 1f ? 2f * Mathf.Atan(tanHalf * fit) * Mathf.Rad2Deg : cam.fieldOfView;

        // Where it lands with the new view, then how far to slide the picture
        float k = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
        Vector2 now = new Vector2(0.5f + (view.x - 0.5f) * k, 0.5f + (view.y - 0.5f) * k);
        Vector2 shift = ShowcaseArea.center - now;
        Matrix4x4 m = Matrix4x4.Perspective(fov, cam.aspect, cam.nearClipPlane, cam.farClipPlane);
        m[0, 2] = -2f * shift.x;
        m[1, 2] = -2f * shift.y;
        cam.projectionMatrix = m;
    }

    /// <summary>The scene's own shop canvas: hidden, but left in place for anything that uses it.</summary>
    public static void HideCanvasOf(Component part)
    {
        if (part == null)
            return;
        Canvas old = part.GetComponentInParent<Canvas>(true);
        if (old == null)
            return;
        old = old.rootCanvas;
        CanvasGroup g = old.GetComponent<CanvasGroup>();
        if (g == null) g = old.gameObject.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        g.blocksRaycasts = false;
        g.interactable = false;
    }

    public void AddTab(string name, string blurb, Color color, List<Item> items, Action onShown = null)
    {
        var t = new Tab { name = name, blurb = blurb, color = color, items = items, onShown = onShown };
        tabs.Add(t);
        BuildTabButtons();
        if (tab == null)
            ShowTab(0);
    }

    private void Build(string title, string subtitle)
    {
        RuntimeUI.EnsureEventSystem();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.ignoreListenerPause = true;
        audioSource.priority = 0; // never the voice dropped when the scene has lots of sounds going (the buy sound only played sometimes)
        audioSource.spatialBlend = 0f;

        canvas = RuntimeUI.CreateOverlayCanvas("TechShopCanvas", 150);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        root = RuntimeUI.Rect("Root", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(root);

        // A dark wash down the left so the list reads over the scene; the showcase stays clear
        Image wash = RuntimeUI.Panel("Wash", root, new Vector2(0f, 0.5f), new Vector2(380f, 0f), new Vector2(760f, 1080f), new Color(0.02f, 0.03f, 0.06f, 0.55f));
        wash.raycastTarget = false;
        wash.rectTransform.anchorMin = new Vector2(0f, 0f);
        wash.rectTransform.anchorMax = new Vector2(0f, 1f);
        wash.rectTransform.sizeDelta = new Vector2(760f, 0f);

        BuildHeader(title, subtitle);
        BuildList();
        BuildDetails();

        Button exitButton = RuntimeUI.Button("Exit", root, "EXIT", new Vector2(0f, 0f), new Vector2(150f, 58f), new Vector2(220f, 60f), Exit);
        exitButton.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
        ButtonJuice.Add(exitButton);

        TextMeshProUGUI hint = RuntimeUI.Text("Hint", root, "", 20, new Vector2(1f, 0f), new Vector2(-360f, 40f), new Vector2(640f, 30f), TextAlignmentOptions.Right);
        hint.color = new Color(1f, 1f, 1f, 0.45f);
        hint.text = "UP/DOWN  browse     ENTER  buy / equip     Q/E  tabs     ESC  exit";
    }

    private void BuildHeader(string title, string subtitle)
    {
        Image bar = RuntimeUI.Panel("Header", root, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(1800f, 96f), RuntimeUI.PanelColor);
        RuntimeUI.Panel("Stripe", bar.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 96f), accent).raycastTarget = false;

        TextMeshProUGUI t = RuntimeUI.Text("Title", bar.transform, title, 54, new Vector2(0f, 0.5f), new Vector2(230f, 4f), new Vector2(420f, 70f), TextAlignmentOptions.Left);
        t.fontStyle = FontStyles.Bold;
        TextMeshProUGUI s = RuntimeUI.Text("Sub", bar.transform, subtitle, 22, new Vector2(0f, 0.5f), new Vector2(580f, 0f), new Vector2(300f, 40f), TextAlignmentOptions.Left);
        s.color = Dim;

        infoText = RuntimeUI.Text("Info", bar.transform, "", 24, new Vector2(1f, 0.5f), new Vector2(-620f, 0f), new Vector2(360f, 40f), TextAlignmentOptions.Right);
        infoText.color = new Color(1f, 1f, 1f, 0.7f);
        creditsText = RuntimeUI.Text("Credits", bar.transform, "", 40, new Vector2(1f, 0.5f), new Vector2(-200f, 0f), new Vector2(360f, 60f), TextAlignmentOptions.Right);
        creditsText.color = Gold;
        creditsText.fontStyle = FontStyles.Bold;

        creditPop = RuntimeUI.Rect("CreditPop", bar.transform, new Vector2(1f, 0.5f), new Vector2(-200f, -50f), new Vector2(360f, 40f));
        creditPopText = RuntimeUI.Text("Text", creditPop, "", 28, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(360f, 40f), TextAlignmentOptions.Right);
        creditPopText.color = Poor;
        creditPop.gameObject.SetActive(false);
    }

    private void BuildList()
    {
        Image panel = RuntimeUI.Panel("List", root, new Vector2(0f, 0.5f), new Vector2(ListX, ListY), new Vector2(ListWidth, ListHeight), RuntimeUI.PanelColor);
        listPanel = panel.rectTransform;

        tabStrip = RuntimeUI.Rect("Tabs", listPanel, new Vector2(0.5f, 1f), new Vector2(0f, -TabHeight * 0.5f - 12f), new Vector2(ListWidth - 24f, TabHeight));

        blurbText = RuntimeUI.Text("Blurb", listPanel, "", 20, new Vector2(0.5f, 1f), new Vector2(0f, -TabHeight - 36f), new Vector2(ListWidth - 40f, 30f), TextAlignmentOptions.Left);
        blurbText.color = Dim;

        float top = TabHeight + 60f, bottom = 44f;
        var scroll = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        viewport = (RectTransform)scroll.transform;
        viewport.SetParent(listPanel, false);
        viewport.anchorMin = viewport.anchorMax = new Vector2(0.5f, 1f);
        viewport.pivot = new Vector2(0.5f, 1f);
        viewport.anchoredPosition = new Vector2(0f, -top);
        viewport.sizeDelta = new Vector2(ListWidth - 16f, ListHeight - top - bottom);
        scroll.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // catches the scroll wheel

        content = RuntimeUI.Rect("Content", viewport, new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;

        ScrollRect sr = scroll.GetComponent<ScrollRect>();
        sr.content = content;
        sr.viewport = viewport;
        sr.horizontal = false;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;
        RuntimeUI.AddScrollbar(sr, 8f);

        countText = RuntimeUI.Text("Count", listPanel, "", 20, new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(ListWidth - 40f, 30f), TextAlignmentOptions.Left);
        countText.color = Dim;
    }

    private void BuildDetails()
    {
        Image card = RuntimeUI.Panel("Details", root, new Vector2(1f, 0f), new Vector2(-360f, 250f), new Vector2(620f, 300f), RuntimeUI.PanelColor);
        dStripe = RuntimeUI.Panel("Stripe", card.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 300f), accent);
        dStripe.raycastTarget = false;

        dTag = RuntimeUI.Text("Tag", card.transform, "", 20, new Vector2(0f, 1f), new Vector2(320f, -32f), new Vector2(580f, 30f), TextAlignmentOptions.Left);
        dTag.color = Dim;
        dName = RuntimeUI.Text("Name", card.transform, "", 42, new Vector2(0f, 1f), new Vector2(320f, -74f), new Vector2(580f, 56f), TextAlignmentOptions.Left);
        dName.fontStyle = FontStyles.Bold;
        dName.textWrappingMode = TextWrappingModes.NoWrap;
        dName.overflowMode = TextOverflowModes.Ellipsis;
        dStatus = RuntimeUI.Text("Status", card.transform, "", 24, new Vector2(0f, 1f), new Vector2(320f, -128f), new Vector2(580f, 56f), TextAlignmentOptions.TopLeft);

        dBarBack = RuntimeUI.Panel("BarBack", card.transform, new Vector2(0f, 1f), new Vector2(320f, -172f), new Vector2(580f, 10f), new Color(1f, 1f, 1f, 0.1f));
        dBarBack.raycastTarget = false;
        dBar = RuntimeUI.Panel("Bar", dBarBack.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 10f), Gold);
        dBar.raycastTarget = false;
        dBar.rectTransform.pivot = new Vector2(0f, 0.5f);

        actionBg = RuntimeUI.Panel("Action", card.transform, new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(560f, 72f), Good);
        action = actionBg.gameObject.AddComponent<Button>();
        action.targetGraphic = actionBg;
        ColorBlock colors = action.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        colors.disabledColor = Color.white;
        action.colors = colors;
        action.onClick.AddListener(() => Act(FocusedItem));
        ButtonJuice.Add(action);
        actionText = RuntimeUI.Text("Label", actionBg.transform, "", 32, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 72f));
        actionText.fontStyle = FontStyles.Bold;
    }

    private void BuildTabButtons()
    {
        foreach (Transform old in tabStrip)
            Destroy(old.gameObject);

        float width = (ListWidth - 24f) / Mathf.Max(1, tabs.Count);
        for (int i = 0; i < tabs.Count; i++)
        {
            Tab t = tabs[i];
            int index = i;
            float x = -(ListWidth - 24f) * 0.5f + width * (i + 0.5f);
            t.buttonBg = RuntimeUI.Panel("Tab " + t.name, tabStrip, new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(width - 6f, TabHeight), RowColor);
            Button b = t.buttonBg.gameObject.AddComponent<Button>();
            b.targetGraphic = t.buttonBg;
            b.onClick.AddListener(() => ShowTab(index));
            t.buttonText = RuntimeUI.Text("Label", t.buttonBg.transform, t.name, 24, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width - 6f, TabHeight));
            t.buttonText.fontStyle = FontStyles.Bold;
        }
        // One tab needs no strip: it becomes a label
        tabStrip.gameObject.SetActive(tabs.Count > 0);
    }

    // ---------------------------------------------------------------- Tabs and rows

    private void ShowTab(int index)
    {
        if (index < 0 || index >= tabs.Count)
            return;
        if (tab != null && tab == tabs[index])
            return;
        if (tab != null)
            Play(MultiplayerUIStyle.Current.resultsTick, 0.5f);

        tab = tabs[index];
        hovered = null;
        tab.onShown?.Invoke();
        blurbText.text = tab.blurb;

        foreach (Transform old in content)
            Destroy(old.gameObject);
        for (int i = 0; i < tab.items.Count; i++)
            BuildRow(tab.items[i], i);
        content.sizeDelta = new Vector2(0f, tab.items.Count * RowStep + 8f);
        content.anchoredPosition = Vector2.zero;

        // Start on the equipped one
        tab.focus = tab.items.FindIndex(it => it.Equipped);
        if (tab.focus < 0) tab.focus = 0;
        Focus(tab.focus, false);
    }

    private void BuildRow(Item item, int index)
    {
        item.row = RuntimeUI.Rect("Row " + item.name, content, new Vector2(0.5f, 1f), new Vector2(0f, -RowHeight * 0.5f - 4f - index * RowStep), new Vector2(ListWidth - 44f, RowHeight));

        // Everything visible sits on "slide", which eases in from the left and nudges right on focus
        item.slide = RuntimeUI.Rect("Slide", item.row, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(ListWidth - 44f, RowHeight));
        item.bg = item.slide.gameObject.AddComponent<Image>();
        item.bg.color = RowColor;
        item.outline = item.slide.gameObject.AddComponent<Outline>();
        item.outline.effectDistance = new Vector2(2f, -2f);
        item.outline.enabled = false;

        item.stripe = RuntimeUI.Panel("Stripe", item.slide, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, RowHeight), tab.color);
        item.stripe.raycastTarget = false;

        float nameX = 24f;
        if (item.swatch.HasValue)
        {
            Image sw = RuntimeUI.Panel("Swatch", item.slide, new Vector2(0f, 0.5f), new Vector2(42f, 0f), new Vector2(36f, 36f), item.swatch.Value);
            sw.raycastTarget = false;
            nameX = 70f;
        }

        item.label = RuntimeUI.Text("Name", item.slide, item.name, 28, new Vector2(0f, 0.5f), new Vector2(nameX + 170f, 12f), new Vector2(340f, 36f), TextAlignmentOptions.Left);
        item.label.fontStyle = FontStyles.Bold;
        item.label.textWrappingMode = TextWrappingModes.NoWrap;
        item.label.overflowMode = TextOverflowModes.Ellipsis;
        item.sub = RuntimeUI.Text("Sub", item.slide, "", 18, new Vector2(0f, 0.5f), new Vector2(nameX + 170f, -18f), new Vector2(340f, 26f), TextAlignmentOptions.Left);
        item.sub.color = Dim;
        item.sub.textWrappingMode = TextWrappingModes.NoWrap;
        item.sub.overflowMode = TextOverflowModes.Ellipsis;

        item.chip = RuntimeUI.Panel("Chip", item.slide, new Vector2(1f, 0.5f), new Vector2(-82f, 0f), new Vector2(140f, 38f), new Color(1f, 1f, 1f, 0.08f));
        item.chip.raycastTarget = false;
        item.chipText = RuntimeUI.Text("Text", item.chip.transform, "", 20, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(140f, 38f));
        item.chipText.fontStyle = FontStyles.Bold;

        item.flash = RuntimeUI.Panel("Flash", item.slide, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(ListWidth - 44f, RowHeight), new Color(1f, 1f, 1f, 0f));
        item.flash.raycastTarget = false;

        TechShopRow ev = item.slide.gameObject.AddComponent<TechShopRow>();
        ev.enter = () => { hovered = item; item.onPreview?.Invoke(); };
        ev.exit = () => { if (hovered == item) { hovered = null; FocusedItem?.onPreview?.Invoke(); } };
        ev.click = () =>
        {
            int i = tab.items.IndexOf(item);
            if (i == tab.focus) Act(item);
            else Focus(i, true);
        };

        item.slideIn = -0.05f * index; // staggered: each row starts a little later
        item.nudge = 0f;
        item.fade = item.slide.gameObject.AddComponent<CanvasGroup>();
        item.fade.alpha = 0f;
        item.flashAge = 99f;
        item.slide.anchoredPosition = new Vector2(-60f, 0f);
    }

    private Item FocusedItem => tab != null && tab.focus >= 0 && tab.focus < tab.items.Count ? tab.items[tab.focus] : null;

    private void Focus(int index, bool sound)
    {
        if (tab == null || tab.items.Count == 0)
            return;
        index = Mathf.Clamp(index, 0, tab.items.Count - 1);
        if (sound && index != tab.focus)
            Play(MultiplayerUIStyle.Current.resultsTick, 0.35f);
        tab.focus = index;
        FocusedItem?.onPreview?.Invoke();
        ScrollTo(index);
    }

    private void ScrollTo(int index)
    {
        float view = viewport.rect.height;
        float y = content.anchoredPosition.y;
        float rowTop = index * RowStep;
        if (rowTop < y) y = rowTop;
        else if (rowTop + RowStep + 8f > y + view) y = rowTop + RowStep + 8f - view;
        y = Mathf.Clamp(y, 0f, Mathf.Max(0f, content.sizeDelta.y - view));
        content.anchoredPosition = new Vector2(0f, y);
    }

    // ---------------------------------------------------------------- Buy / equip

    private void Act(Item item)
    {
        if (item == null || item.Equipped)
            return;

        if (item.Owned)
        {
            item.onEquip?.Invoke();
            item.flashAge = 0f;
            Play(MultiplayerUIStyle.Current.resultsTick, 0.8f);
            return;
        }

        if (!string.IsNullOrEmpty(item.Locked) || credits() < item.price)
        {
            creditShake = 0.35f;
            Play(MultiplayerUIStyle.Current.resultsClose, 0.4f);
            return;
        }

        spend(item.price);
        item.onBought?.Invoke();
        item.onEquip?.Invoke();
        GameSave.Save();
        item.flashAge = 0f;
        creditPopText.text = "-$" + item.price.ToString("N0");
        creditPopAge = 0f;
        creditPop.gameObject.SetActive(true);
        Play(MultiplayerUIStyle.Current.resultsCash, 0.9f);
    }

    private bool leaving;

    private void Exit()
    {
        if (leaving)
            return;
        leaving = true;
        Play(MultiplayerUIStyle.Current.resultsClose, 0.7f);
        exit?.Invoke();
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip, volume);
    }

    // ---------------------------------------------------------------- Every frame

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        shownFor += dt;
        group.alpha = Mathf.Clamp01(shownFor / 0.25f);

        HandleInput(dt);
        if (tab == null)
            return;

        int money = credits();
        creditsText.text = "$" + money.ToString("N0");
        if (headerInfo != null)
            infoText.text = headerInfo();

        int owned = 0;
        for (int i = 0; i < tab.items.Count; i++)
        {
            Item item = tab.items[i];
            if (item.Owned) owned++;
            UpdateRow(item, i == tab.focus, money, dt);
        }
        countText.text = "OWNED  " + owned + " / " + tab.items.Count;

        for (int i = 0; i < tabs.Count; i++)
        {
            bool on = tabs[i] == tab;
            tabs[i].buttonBg.color = on ? new Color(tabs[i].color.r, tabs[i].color.g, tabs[i].color.b, 0.9f) : RowColor;
            tabs[i].buttonText.color = on ? new Color(0.05f, 0.06f, 0.1f) : Dim;
        }

        UpdateDetails(FocusedItem, money);
        Animate(dt);
    }

    private void HandleInput(float dt)
    {
        if (Input.GetKeyDown(KeyCode.Escape) || (UnityEngine.InputSystem.Gamepad.current != null && UnityEngine.InputSystem.Gamepad.current.buttonEast.wasPressedThisFrame))
        {
            Exit();
            return;
        }
        if (tab == null)
            return;

        if (Input.GetKeyDown(KeyCode.Q) || PadShoulder(true)) ShowTab((tabs.IndexOf(tab) + tabs.Count - 1) % tabs.Count);
        if (Input.GetKeyDown(KeyCode.E) || PadShoulder(false)) ShowTab((tabs.IndexOf(tab) + 1) % tabs.Count);

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || GameInput.ConfirmPressed)
            Act(FocusedItem);

        // Up/Down, W/S or the stick, repeating while held
        int dir = 0;
        if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W) || GameInput.MoveZ > 0.5f) dir = -1;
        else if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) || GameInput.MoveZ < -0.5f) dir = 1;
        if (dir != navDir)
        {
            navDir = dir;
            navHold = 0f;
            if (dir != 0) Focus(tab.focus + dir, true);
        }
        else if (dir != 0)
        {
            navHold += dt;
            if (navHold > 0.4f)
            {
                navHold -= 0.09f;
                Focus(tab.focus + dir, true);
            }
        }
    }

    private static bool PadShoulder(bool left)
    {
        var pad = UnityEngine.InputSystem.Gamepad.current;
        if (pad == null) return false;
        return left ? pad.leftShoulder.wasPressedThisFrame : pad.rightShoulder.wasPressedThisFrame;
    }

    private void UpdateRow(Item item, bool focused, int money, float dt)
    {
        if (item.row == null)
            return;
        bool owned = item.Owned, equipped = owned && item.Equipped;
        string locked = owned ? null : item.Locked;
        Color c = tab.color;

        if (equipped)
        {
            item.chipText.text = "EQUIPPED";
            item.chipText.color = Good;
            item.chip.color = new Color(Good.r, Good.g, Good.b, 0.15f);
            item.sub.text = "In use";
            item.stripe.color = Good;
        }
        else if (owned)
        {
            item.chipText.text = "OWNED";
            item.chipText.color = new Color(1f, 1f, 1f, 0.75f);
            item.chip.color = new Color(1f, 1f, 1f, 0.08f);
            item.sub.text = string.IsNullOrEmpty(item.caption) ? "Ready to equip" : item.caption;
            item.stripe.color = c;
        }
        else if (!string.IsNullOrEmpty(locked))
        {
            item.chipText.text = "LOCKED";
            item.chipText.color = new Color(1f, 1f, 1f, 0.4f);
            item.chip.color = new Color(1f, 1f, 1f, 0.05f);
            item.sub.text = locked;
            item.stripe.color = new Color(c.r, c.g, c.b, 0.25f);
        }
        else
        {
            bool afford = money >= item.price;
            item.chipText.text = "$" + item.price.ToString("N0");
            item.chipText.color = afford ? Gold : Poor;
            item.chip.color = afford ? new Color(Gold.r, Gold.g, Gold.b, 0.12f) : new Color(Poor.r, Poor.g, Poor.b, 0.12f);
            item.sub.text = string.IsNullOrEmpty(item.caption) ? "Not owned" : item.caption;
            item.stripe.color = new Color(c.r, c.g, c.b, 0.55f);
        }

        item.label.color = string.IsNullOrEmpty(locked) ? Color.white : new Color(1f, 1f, 1f, 0.5f);
        bool lit = focused || hovered == item;
        item.bg.color = Color.Lerp(item.bg.color, lit ? RowFocus : RowColor, 1f - Mathf.Exp(-14f * dt));
        item.outline.enabled = focused;
        item.outline.effectColor = new Color(c.r, c.g, c.b, 0.9f);

        // Ease in from the left, then sit 14px right while focused
        item.slideIn += dt;
        float enter = Mathf.Clamp01(item.slideIn / 0.3f);
        enter = 1f - (1f - enter) * (1f - enter) * (1f - enter);
        float x = Mathf.Lerp(-60f, 0f, enter);
        float nudge = focused ? 14f : hovered == item ? 6f : 0f;
        item.nudge = Mathf.Lerp(item.nudge, nudge, 1f - Mathf.Exp(-16f * dt));
        item.slide.anchoredPosition = new Vector2(x + item.nudge, 0f);
        item.fade.alpha = enter;

        if (item.flashAge < 0.5f)
        {
            item.flashAge += dt;
            float t = Mathf.Clamp01(item.flashAge / 0.5f);
            item.flash.color = new Color(c.r, c.g, c.b, 0.45f * (1f - t));
            item.slide.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(t * Mathf.PI));
        }
        else
        {
            item.flash.color = new Color(1f, 1f, 1f, 0f);
            item.slide.localScale = Vector3.one;
        }
    }

    private void UpdateDetails(Item item, int money)
    {
        if (item == null)
        {
            dName.text = "";
            dTag.text = "";
            dStatus.text = "";
            dBarBack.gameObject.SetActive(false);
            action.gameObject.SetActive(false);
            return;
        }
        action.gameObject.SetActive(true);

        Color c = tab.color;
        dStripe.color = c;
        dName.text = item.name;
        dTag.text = tab.name + (string.IsNullOrEmpty(item.caption) ? "" : "  /  " + item.caption.ToUpperInvariant());

        bool owned = item.Owned, equipped = owned && item.Equipped;
        string locked = owned ? null : item.Locked;
        float progress = !owned && !string.IsNullOrEmpty(locked) && item.unlockProgress != null ? Mathf.Clamp01(item.unlockProgress()) : -1f;
        dBarBack.gameObject.SetActive(progress >= 0f);
        if (progress >= 0f)
        {
            dBar.rectTransform.sizeDelta = new Vector2(580f * progress, 10f);
            dBar.color = c;
        }

        if (equipped)
        {
            dStatus.text = "Equipped. This is what you're using now.";
            dStatus.color = Good;
            SetAction("EQUIPPED", Disabled, false);
        }
        else if (owned)
        {
            dStatus.text = "You own this.";
            dStatus.color = new Color(1f, 1f, 1f, 0.8f);
            SetAction("EQUIP", Gold, true);
        }
        else if (!string.IsNullOrEmpty(locked))
        {
            dStatus.text = locked + (progress >= 0f ? "  (" + Mathf.FloorToInt(progress * 100f) + "%)" : "");
            dStatus.color = new Color(1f, 1f, 1f, 0.6f);
            SetAction("LOCKED", Disabled, false);
        }
        else if (money >= item.price)
        {
            dStatus.text = "Price  $" + item.price.ToString("N0") + "     You'll have  $" + (money - item.price).ToString("N0");
            dStatus.color = new Color(1f, 1f, 1f, 0.8f);
            SetAction("BUY  $" + item.price.ToString("N0"), Good, true);
        }
        else
        {
            dStatus.text = "Price  $" + item.price.ToString("N0");
            dStatus.color = Poor;
            SetAction("NEED  $" + (item.price - money).ToString("N0") + " MORE", Disabled, false);
        }
    }

    private void SetAction(string label, Color color, bool usable)
    {
        actionText.text = label;
        actionText.color = usable ? new Color(0.05f, 0.06f, 0.1f) : new Color(1f, 1f, 1f, 0.5f);
        actionBg.color = color;
        action.interactable = usable;
    }

    private void Animate(float dt)
    {
        if (creditPop.gameObject.activeSelf)
        {
            creditPopAge += dt;
            float t = Mathf.Clamp01(creditPopAge / 1.1f);
            creditPop.anchoredPosition = new Vector2(-200f, -50f - 30f * t);
            creditPopText.alpha = 1f - t;
            if (t >= 1f)
                creditPop.gameObject.SetActive(false);
        }

        // Not enough: the credits shake and flash red
        RectTransform cr = creditsText.rectTransform;
        if (creditShake > 0f)
        {
            creditShake -= dt;
            cr.anchoredPosition = new Vector2(-200f + Mathf.Sin(creditShake * 70f) * 8f * (creditShake / 0.35f), 0f);
            creditsText.color = Color.Lerp(Gold, Poor, creditShake / 0.35f);
        }
        else
        {
            cr.anchoredPosition = new Vector2(-200f, 0f);
            creditsText.color = Gold;
        }
    }
}

/// <summary>Hover and click for a row, without a Button (so the row can hold its own look).</summary>
public class TechShopRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public Action enter, exit, click;
    public void OnPointerEnter(PointerEventData e) => enter?.Invoke();
    public void OnPointerExit(PointerEventData e) => exit?.Invoke();
    public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) click?.Invoke(); }
}
