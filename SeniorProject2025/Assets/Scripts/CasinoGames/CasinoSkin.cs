using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// One clean look for all four casino games (Blackjack, Roulette, Slots, Ride the Bus), without
/// editing their scenes. When a casino scene loads:
///  - a HUD header bar goes across the top: the game's name and a one-line pitch, your credits in
///    gold (with a +/- pop whenever they change), your SESSION total (won or lost since you sat
///    down) and an EXIT button (Esc works too);
///  - every text button becomes a flat dark HUD button with the game's colour stripe and bold
///    white text, and the bet boxes become dark fields outlined in the game's colour;
///  - the scene's own credits counter and exit button are hidden (the header has both).
/// The games themselves (rules, payouts, cards, wheel, reels) are untouched.
/// </summary>
public class CasinoSkin : MonoBehaviour
{
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Good = new Color(0.35f, 0.90f, 0.45f);
    private static readonly Color Poor = new Color(1f, 0.4f, 0.35f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.5f);
    private static readonly Color FieldColor = new Color(0.03f, 0.04f, 0.08f, 0.92f);

    private string title, pitch;
    private Color color;
    private Func<int> credits;
    private Action exit;

    private TextMeshProUGUI creditsText, sessionText, popText;
    private RectTransform pop;
    private float popAge = 99f;
    private int startCredits, lastCredits;
    private float warmup;
    private bool leaving;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (FindFirstObjectByType<CasinoSkin>() != null)
            return;

        BlackjackManager bj = FindFirstObjectByType<BlackjackManager>();
        Roulette roulette = FindFirstObjectByType<Roulette>();
        SlotMachineManager slots = FindFirstObjectByType<SlotMachineManager>();
        RideTheBusGameManager bus = FindFirstObjectByType<RideTheBusGameManager>();
        if (bj == null && roulette == null && slots == null && bus == null)
            return;

        CasinoSkin skin = new GameObject("CasinoSkin").AddComponent<CasinoSkin>();
        // Lives in the casino scene, so it goes when the table closes. Opened on top of the city it
        // landed in the city scene instead and stayed, so the next table got no header at all.
        SceneManager.MoveGameObjectToScene(skin.gameObject, scene);
        if (bj != null)
            skin.Setup("BLACKJACK", "Beat the dealer to 21.", new Color(0.35f, 0.90f, 0.45f),
                () => bj.playerData != null ? bj.playerData.credits : GameSave.GetInt("Credits", 0), bj.OnExit,
                bj.playerCreditsText, bj.exitButton != null ? bj.exitButton.gameObject : null);
        else if (roulette != null)
            skin.Setup("ROULETTE", "Red or black. Let it ride.", new Color(0.95f, 0.30f, 0.28f),
                () => roulette.playerData != null ? roulette.playerData.credits : GameSave.GetInt("Credits", 0), roulette.Exit,
                roulette.currentBalanceDisplay, null);
        else if (slots != null)
            skin.Setup("SLOTS", "Line them up.", new Color(1f, 0.80f, 0.25f),
                () => slots.playerData != null ? slots.playerData.credits : GameSave.GetInt("Credits", 0), slots.ExitGame,
                slots.creditsText, null);
        else
            skin.Setup("RIDE THE BUS", "Four guesses. Cash out any time.", new Color(0.55f, 0.45f, 1f),
                () => GameSave.GetInt("Credits", 0), bus.OnExit,
                bus.creditsText, null);

        // Scene UI the header now covers
        if (bj != null)
            skin.StartCoroutine(FixLayoutSoon(() =>
            {
                MoveToScreenPoint(bj.resultText != null ? bj.resultText.rectTransform : null, new Vector2(0.8f, 0.5f)); // right of the cards
                // The dealer's card poked up under the header: slide it and its score down together
                float down = BelowHeaderBy(bj.dealerHandArea as RectTransform, Screen.height * 0.905f);
                Slide(bj.dealerHandArea as RectTransform, down);
                Slide(bj.dealerPointsText != null ? bj.dealerPointsText.rectTransform : null, down);
            }));
        if (slots != null)
        {
            skin.StartCoroutine(FixLayoutSoon(() => PushBelowHeader(PanelWithText("MATCH ALL"))));
            // Dark red on the black boxes was hard to read
            skin.Readable(slots.betText);
            skin.Readable(slots.winText);
            foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
                if (t.text != null && t.text.Trim().Equals("BET", StringComparison.OrdinalIgnoreCase) && t.GetComponentInParent<Button>() == null)
                    skin.Readable(t);
        }
    }

    private void Readable(TMP_Text t)
    {
        if (t == null) return;
        t.color = Color.white;
        t.outlineWidth = 0f;
        t.fontSharedMaterial = t.font != null ? t.font.material : t.fontSharedMaterial;
    }

    // How far (screen pixels) the top of it and everything in it sits above a line
    private static float BelowHeaderBy(RectTransform rt, float clear)
    {
        if (!OnOverlay(rt)) return 0f;
        var corners = new Vector3[4];
        float top = float.MinValue;
        foreach (RectTransform r in rt.GetComponentsInChildren<RectTransform>())
        {
            r.GetWorldCorners(corners);
            top = Mathf.Max(top, corners[1].y);
        }
        return Mathf.Max(0f, top - clear);
    }

    private static void Slide(RectTransform rt, float screenPixels)
    {
        if (rt == null || screenPixels <= 0f || rt.lossyScale.y <= 0f) return;
        rt.anchoredPosition -= new Vector2(0f, screenPixels / rt.lossyScale.y);
    }

    private void Setup(string title, string pitch, Color color, Func<int> credits, Action exit, TMP_Text oldCredits, GameObject oldExit)
    {
        this.title = title;
        this.pitch = pitch;
        this.color = color;
        this.credits = credits;
        this.exit = exit;

        // The header has these now
        if (oldCredits != null)
        {
            oldCredits.enabled = false;
            // and the empty box it sat in (the slot machine's CREDITS panel)
            Transform box = oldCredits.transform.parent;
            if (box != null && box.childCount == 1 && box.GetComponent<Image>() != null && box.GetComponent<Canvas>() == null)
                box.gameObject.SetActive(false);
        }
        if (oldExit != null)
            oldExit.SetActive(false);

        RestyleScene(oldExit);
        BuildHeader();
        // From the save: the table's own PlayerData may not have loaded yet (the session showed
        // your whole balance as winnings)
        startCredits = lastCredits = GameSave.GetInt("Credits", SafeCredits());
    }

    // Once the canvas has its final size and scale
    private static System.Collections.IEnumerator FixLayoutSoon(Action fix)
    {
        yield return null;
        yield return null;
        fix();
    }

    private static bool OnOverlay(RectTransform rt)
    {
        Canvas c = rt != null ? rt.GetComponentInParent<Canvas>() : null;
        return c != null && c.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay && rt.lossyScale.y > 0f;
    }

    // Something in the top strip the header now covers: move it down until it clears it
    private static void PushBelowHeader(RectTransform rt)
    {
        if (!OnOverlay(rt)) return;
        // The highest point of it and everything in it (the slots "Key" is a small
        // empty rect whose pictures stick out far past it), in screen pixels
        var corners = new Vector3[4];
        float top = float.MinValue, clear = Screen.height * 0.88f;
        foreach (RectTransform r in rt.GetComponentsInChildren<RectTransform>())
        {
            r.GetWorldCorners(corners);
            top = Mathf.Max(top, corners[1].y);
        }
        if (top > clear)
            rt.anchoredPosition -= new Vector2(0f, (top - clear) / rt.lossyScale.y);
    }

    // Centre it on a point of the screen (0-1 on each axis)
    private static void MoveToScreenPoint(RectTransform rt, Vector2 point)
    {
        if (!OnOverlay(rt)) return;
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        Vector2 centre = (corners[0] + corners[2]) * 0.5f;
        Vector2 target = new Vector2(point.x * Screen.width, point.y * Screen.height);
        rt.anchoredPosition += (target - centre) / rt.lossyScale.y;
    }

    // The panel holding a text that starts with these words
    private static RectTransform PanelWithText(string start)
    {
        foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            if (t.text != null && t.text.Trim().StartsWith(start, StringComparison.OrdinalIgnoreCase))
                return t.transform.parent as RectTransform;
        return null;
    }

    private int SafeCredits()
    {
        try { return credits(); }
        catch { return GameSave.GetInt("Credits", 0); }
    }

    // ---------------------------------------------------------------- The scene's own UI

    private void RestyleScene(GameObject oldExit)
    {
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            TMP_Text label = b.GetComponentInChildren<TMP_Text>(true);
            if (label == null || !(b.targetGraphic is Image))
                continue;

            // Exit / leave buttons: the header's EXIT replaces them
            string text = label.text.Trim().ToLowerInvariant();
            if (text == "exit" || text == "leave" || text == "back" || text.StartsWith("exit") || text.StartsWith("leave"))
            {
                b.gameObject.SetActive(false);
                continue;
            }
            if (b.GetComponent<HudButtonLook>() == null)
                HudButtonLook.Apply(b, StripeFor(text));
        }

        foreach (TMP_InputField field in FindObjectsByType<TMP_InputField>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (field.targetGraphic is Image img)
            {
                img.sprite = null;
                img.color = Color.white;
                ColorBlock c = ColorBlock.defaultColorBlock;
                c.normalColor = FieldColor;
                c.highlightedColor = new Color(0.08f, 0.1f, 0.16f, 0.95f);
                c.selectedColor = new Color(0.08f, 0.1f, 0.16f, 0.95f);
                c.disabledColor = new Color(0.03f, 0.04f, 0.08f, 0.5f);
                field.colors = c;
                Outline o = img.GetComponent<Outline>();
                if (o == null) o = img.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(color.r, color.g, color.b, 0.8f);
                o.effectDistance = new Vector2(2f, -2f);
            }
            // The HUD font in the bet boxes too (they kept the scene's old font)
            TMP_FontAsset hudFont = MultiplayerUIStyle.Current.mainFont;
            if (hudFont != null)
                field.fontAsset = hudFont;
            if (field.textComponent != null)
            {
                if (hudFont != null) { field.textComponent.font = hudFont; field.textComponent.fontSharedMaterial = hudFont.material; }
                field.textComponent.color = Color.white;
                field.textComponent.fontStyle = FontStyles.Bold;
            }
            if (field.placeholder is TMP_Text ph)
            {
                if (hudFont != null) { ph.font = hudFont; ph.fontSharedMaterial = hudFont.material; }
                ph.color = new Color(1f, 1f, 1f, 0.4f);
            }
            field.caretColor = color;
            field.customCaretColor = true;
            field.selectionColor = new Color(color.r, color.g, color.b, 0.35f);
        }
    }

    // Red / black bets keep their colour on the stripe, so they still read at a glance
    private Color StripeFor(string text)
    {
        if (text.Contains("red") || text.Contains("heart") || text.Contains("diamond"))
            return new Color(0.95f, 0.28f, 0.25f);
        if (text.Contains("black") || text.Contains("spade") || text.Contains("club"))
            return new Color(0.85f, 0.87f, 0.92f);
        return color;
    }

    // ---------------------------------------------------------------- Header

    private void BuildHeader()
    {
        RuntimeUI.EnsureEventSystem();
        Canvas canvas = RuntimeUI.CreateOverlayCanvas("CasinoHeader", 120);
        canvas.transform.SetParent(transform, false);

        Image bar = RuntimeUI.Panel("Header", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(1840f, 80f), RuntimeUI.PanelColor);
        RuntimeUI.Panel("Stripe", bar.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 80f), color).raycastTarget = false;

        TextMeshProUGUI t = RuntimeUI.Text("Title", bar.transform, title, 42, new Vector2(0f, 0.5f), new Vector2(200f, 2f), new Vector2(340f, 56f), TextAlignmentOptions.Left);
        t.fontStyle = FontStyles.Bold;
        t.color = color;
        TextMeshProUGUI p = RuntimeUI.Text("Pitch", bar.transform, pitch, 22, new Vector2(0f, 0.5f), new Vector2(560f, 0f), new Vector2(420f, 34f), TextAlignmentOptions.Left);
        p.color = Dim;

        sessionText = RuntimeUI.Text("Session", bar.transform, "", 24, new Vector2(1f, 0.5f), new Vector2(-640f, 0f), new Vector2(300f, 36f), TextAlignmentOptions.Right);
        creditsText = RuntimeUI.Text("Credits", bar.transform, "", 38, new Vector2(1f, 0.5f), new Vector2(-340f, 0f), new Vector2(300f, 56f), TextAlignmentOptions.Right);
        creditsText.color = Gold;
        creditsText.fontStyle = FontStyles.Bold;

        pop = RuntimeUI.Rect("Pop", bar.transform, new Vector2(1f, 0.5f), new Vector2(-340f, -46f), new Vector2(300f, 36f));
        popText = RuntimeUI.Text("Text", pop, "", 28, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 36f), TextAlignmentOptions.Right);
        popText.fontStyle = FontStyles.Bold;
        pop.gameObject.SetActive(false);

        Image exitBg = RuntimeUI.Panel("Exit", bar.transform, new Vector2(1f, 0.5f), new Vector2(-90f, 0f), new Vector2(140f, 52f), Color.white);
        Button exitButton = exitBg.gameObject.AddComponent<Button>();
        exitButton.targetGraphic = exitBg;
        TextMeshProUGUI exitLabel = RuntimeUI.Text("Label", exitBg.transform, "EXIT", 24, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(140f, 52f));
        exitLabel.fontStyle = FontStyles.Bold;
        HudButtonLook.Apply(exitButton, Poor);
        exitButton.onClick.AddListener(Leave);
        ButtonJuice.Add(exitButton);

        TextMeshProUGUI hint = RuntimeUI.Text("Hint", canvas.transform, "ESC  leave the table", 18, new Vector2(1f, 1f), new Vector2(-150f, -106f), new Vector2(260f, 24f), TextAlignmentOptions.Right);
        hint.color = new Color(1f, 1f, 1f, 0.35f);
    }

    private void Leave()
    {
        if (leaving)
            return;
        leaving = true;
        exit?.Invoke();
    }

    private void Update()
    {
        if (creditsText == null)
            return;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Leave();
            return;
        }

        int now = SafeCredits();
        warmup += Time.unscaledDeltaTime;
        if (warmup < 0.3f)
            now = lastCredits; // the table's PlayerData reads the save a frame or two late
        if (now != lastCredits)
        {
            int delta = now - lastCredits;
            lastCredits = now;
            popText.text = (delta > 0 ? "+$" : "-$") + Mathf.Abs(delta).ToString("N0");
            popText.color = delta > 0 ? Good : Poor;
            popAge = 0f;
            pop.gameObject.SetActive(true);
        }
        creditsText.text = "$" + now.ToString("N0");

        int session = now - startCredits;
        sessionText.text = session == 0 ? "SESSION  $0" : "SESSION  " + (session > 0 ? "+$" : "-$") + Mathf.Abs(session).ToString("N0");
        sessionText.color = session > 0 ? Good : session < 0 ? Poor : Dim;

        if (pop.gameObject.activeSelf)
        {
            popAge += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(popAge / 1.2f);
            pop.anchoredPosition = new Vector2(-340f, -46f - 26f * t);
            popText.alpha = 1f - t;
            creditsText.rectTransform.localScale = Vector3.one * (1f + 0.12f * (1f - Mathf.Clamp01(popAge / 0.25f)));
            if (t >= 1f)
            {
                pop.gameObject.SetActive(false);
                creditsText.rectTransform.localScale = Vector3.one;
            }
        }
    }
}
