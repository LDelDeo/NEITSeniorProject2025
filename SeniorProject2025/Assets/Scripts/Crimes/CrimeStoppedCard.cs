using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The CRIME STOPPED results, as a card in the HUD style (replaces the old full-screen results):
/// the crime and its tier, XP and credits counting up, your total credits, your level with the XP
/// bar filling (and LEVEL UP when it rolls over), and the hint when it was done the wrong way.
/// CONTINUE (or Space / Enter) closes it and hands the controls back.
/// </summary>
public class CrimeStoppedCard : MonoBehaviour
{
    public struct Info
    {
        public string crime;
        public int tier;
        public int xp, credits, totalCredits;
        public bool creditsDropped; // online: your cut is on the ground to grab
        public bool incorrect;
        public string hint;
        public int oldLevel, oldXP, newLevel, newXP;
        public System.Func<int, int> xpForLevel;
        public System.Action onClose;
        public AudioClip pop, levelUp;
    }

    private static int open;
    public static bool AnyOpen => open > 0;

    private const float W = 640f, RowH = 50f;
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.82f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Green = new Color(0.45f, 0.95f, 0.55f);
    private static readonly Color Dim = new Color(0.8f, 0.83f, 0.88f);

    private Info info;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform card;
    private AudioSource audioSource;
    private float age;
    private bool closing;
    private float closeAge;

    private readonly List<(CanvasGroup g, RectTransform r, float at)> rows = new List<(CanvasGroup, RectTransform, float)>();
    private TextMeshProUGUI xpValue, creditsValue, levelText, levelUp;
    private Image xpFill;
    private readonly HashSet<int> popped = new HashSet<int>();

    public static void Show(Info info)
    {
        var go = new GameObject("CrimeStoppedCard");
        go.AddComponent<CrimeStoppedCard>().Build(info);
    }

    private void Build(Info i)
    {
        info = i;
        open++;
        RuntimeUI.EnsureEventSystem();
        canvas = RuntimeUI.CreateOverlayCanvas("CrimeStoppedCanvas", 960);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.ignoreListenerPause = true;

        // Soft dim behind, so the card reads over the city
        Image dim = RuntimeUI.Panel("Dim", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.35f));
        RuntimeUI.Stretch(dim.rectTransform);

        float y = 0f;
        card = RuntimeUI.Rect("Card", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, 10f));
        card.pivot = new Vector2(0.5f, 1f);

        Color tc = CrimesHud.TierColor(i.tier);

        // Header
        Image head = Panel("Header", y, 56f, RuntimeUI.PanelColor);
        Image stripe = RuntimeUI.Panel("Stripe", head.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 56f),
            i.incorrect ? new Color(1f, 0.55f, 0.05f) : MultiplayerUIStyle.Current.accentColor);
        stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
        Label(head.transform, i.incorrect ? "CRIME STOPPED  <size=70%><color=#FF9A3C>WRONG APPROACH</color></size>" : "CRIME STOPPED", 30, 22f, Color.white);
        Image badge = RuntimeUI.Panel("Tier", head.transform, new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(64f, 38f), tc);
        badge.rectTransform.pivot = new Vector2(1f, 0.5f);
        TextMeshProUGUI tl = RuntimeUI.Text("TierText", badge.transform, "TIER " + CrimesHud.TierLabel(i.tier), 16, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f, 38f));
        tl.color = new Color(0.08f, 0.08f, 0.1f);
        tl.fontStyle = FontStyles.Bold;
        y -= 56f + 6f;

        // The crime
        Image crimeRow = Row("Crime", ref y, 60f, 0.25f);
        Label(crimeRow.transform, i.crime, 34, 22f, tc).fontStyle = FontStyles.Bold;

        // RESULTS
        Section("RESULTS", ref y, 0.4f);
        Image xpRow = Row("XP", ref y, RowH, 0.5f);
        Label(xpRow.transform, "XP", 22, 22f, Dim);
        xpValue = Value(xpRow.transform, "+0", Gold);
        Image crRow = Row("Credits", ref y, RowH, 0.7f);
        Label(crRow.transform, i.creditsDropped ? "CREDITS  <size=75%><color=#C8CDD6>dropped at the scene: grab them!</color></size>" : "CREDITS", 22, 22f, Dim);
        creditsValue = Value(crRow.transform, "+$0", Green);
        Image totalRow = Row("Total", ref y, RowH, 0.9f);
        Label(totalRow.transform, "TOTAL CREDITS", 22, 22f, Dim);
        Value(totalRow.transform, "$" + i.totalCredits.ToString("N0"), Color.white);

        // PROGRESS
        Section("PROGRESS", ref y, 1.1f);
        Image lvRow = Row("Level", ref y, 74f, 1.2f);
        levelText = Label(lvRow.transform, "LEVEL " + i.oldLevel, 26, 22f, Color.white);
        levelText.rectTransform.anchoredPosition = new Vector2(22f, 12f);
        levelUp = Value(lvRow.transform, "", Gold);
        levelUp.rectTransform.anchoredPosition = new Vector2(-22f, 12f);
        Image back = RuntimeUI.Panel("XPBack", lvRow.transform, new Vector2(0f, 0.5f), new Vector2(22f, -18f), new Vector2(W - 44f, 10f), new Color(1f, 1f, 1f, 0.12f));
        back.rectTransform.pivot = new Vector2(0f, 0.5f);
        xpFill = RuntimeUI.Panel("XPFill", back.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 10f), Gold);
        xpFill.rectTransform.pivot = new Vector2(0f, 0.5f);
        SetBar(i.oldXP, i.xpForLevel != null ? i.xpForLevel(i.oldLevel) : 100);

        // How to do it right next time
        if (!string.IsNullOrEmpty(i.hint))
        {
            Image hintRow = Row("Hint", ref y, 84f, 1.4f);
            TextMeshProUGUI h = RuntimeUI.Text("Text", hintRow.transform, i.hint, 20, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W - 44f, 78f));
            h.color = new Color(1f, 0.7f, 0.35f);
        }

        // Continue
        y -= 10f;
        RectTransform btnRow = RuntimeUI.Rect("ButtonRow", card, new Vector2(0.5f, 1f), new Vector2(0f, y - 32f), new Vector2(W, 64f));
        Button cont = RuntimeUI.Button("Continue", btnRow, "CONTINUE", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 58f), Close);
        cont.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
        ButtonJuice.Add(cont);
        CanvasGroup bg = btnRow.gameObject.AddComponent<CanvasGroup>();
        rows.Add((bg, btnRow, 1.5f));
        y -= 70f;

        // Once, the first time you reach level 3: ask for a Steam review
        if (ReviewPrompt.ShouldAsk(i.oldLevel, i.newLevel))
        {
            ReviewPrompt.MarkAsked();
            RectTransform reviewRow = RuntimeUI.Rect("ReviewRow", card, new Vector2(0.5f, 1f), new Vector2(0f, y - 40f), new Vector2(W, 80f));
            RuntimeUI.Text("Ask", reviewRow, "Enjoying cLocked In? A quick Steam review really helps a small team.", 18,
                new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(W - 40f, 26f)).color = new Color(1f, 1f, 1f, 0.75f);
            Button review = RuntimeUI.Button("Review", reviewRow, "LEAVE A REVIEW", new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(260f, 44f), ReviewPrompt.Open);
            review.GetComponentInChildren<TextMeshProUGUI>().fontSize = 20;
            ButtonJuice.Add(review);
            CanvasGroup rg = reviewRow.gameObject.AddComponent<CanvasGroup>();
            rows.Add((rg, reviewRow, 1.6f));
            y -= 86f;
        }

        TextMeshProUGUI keys = RuntimeUI.Text("Keys", card, "[SPACE] / [ENTER]", 16, new Vector2(0.5f, 1f), new Vector2(0f, y - 4f), new Vector2(W, 24f));
        keys.color = new Color(1f, 1f, 1f, 0.5f);
        y -= 30f;

        card.sizeDelta = new Vector2(W, -y);
        card.anchoredPosition = new Vector2(0f, -y * 0.5f);
        foreach (var r in rows) r.g.alpha = 0f;

        // Arrival: the win jingle (the jackpot for the big ones), a flat thud if it went wrong
        MultiplayerUIStyle st = MultiplayerUIStyle.Current;
        if (i.incorrect)
            Play(st.resultsTick, 1f, 0.6f);
        else
            Play(i.tier >= 3 && st.resultsBigWin != null ? st.resultsBigWin : st.resultsWin != null ? st.resultsWin : info.pop, 0.8f);
    }

    // ---------------------------------------------------------------- Building blocks

    private Image Panel(string name, float y, float h, Color c)
    {
        Image img = RuntimeUI.Panel(name, card, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(W, h), c);
        img.rectTransform.pivot = new Vector2(0.5f, 1f);
        return img;
    }

    private Image Row(string name, ref float y, float h, float at)
    {
        Image img = Panel(name, y, h, RowColor);
        CanvasGroup g = img.gameObject.AddComponent<CanvasGroup>();
        rows.Add((g, img.rectTransform, at));
        y -= h + 6f;
        return img;
    }

    private void Section(string title, ref float y, float at)
    {
        y -= 4f;
        RectTransform r = RuntimeUI.Rect(title, card, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(W, 28f));
        r.pivot = new Vector2(0.5f, 1f);
        TextMeshProUGUI t = RuntimeUI.Text("Text", r, title, 18, new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(W, 28f), TextAlignmentOptions.Left);
        t.rectTransform.pivot = new Vector2(0f, 0.5f);
        t.color = new Color(1f, 1f, 1f, 0.55f);
        t.characterSpacing = 6f;
        rows.Add((r.gameObject.AddComponent<CanvasGroup>(), r, at));
        y -= 30f;
    }

    private static TextMeshProUGUI Label(Transform parent, string text, float size, float x, Color c)
    {
        TextMeshProUGUI t = RuntimeUI.Text("Label", parent, text, size, new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(W - 120f, 44f), TextAlignmentOptions.Left);
        t.rectTransform.pivot = new Vector2(0f, 0.5f);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.color = c;
        return t;
    }

    private static TextMeshProUGUI Value(Transform parent, string text, Color c)
    {
        TextMeshProUGUI t = RuntimeUI.Text("Value", parent, text, 28, new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(260f, 44f), TextAlignmentOptions.Right);
        t.rectTransform.pivot = new Vector2(1f, 0.5f);
        t.fontStyle = FontStyles.Bold;
        t.color = c;
        return t;
    }

    private void SetBar(float xp, float max) =>
        xpFill.rectTransform.sizeDelta = new Vector2((W - 44f) * Mathf.Clamp01(max > 0f ? xp / max : 0f), 10f);

    private void Play(AudioClip clip, float volume = 0.8f, float pitch = 1f)
    {
        if (clip == null || audioSource == null)
            return;
        if (Mathf.Approximately(pitch, 1f))
        {
            audioSource.PlayOneShot(clip, volume);
            return;
        }
        // A pitched one-shot needs its own source (pitch is per source)
        var go = new GameObject("Sfx");
        go.transform.SetParent(transform, false);
        AudioSource a = go.AddComponent<AudioSource>();
        a.ignoreListenerPause = true;
        a.clip = clip;
        a.volume = volume;
        a.pitch = pitch;
        a.Play();
        Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.1f);
    }

    // Numbers counting up tick, higher and higher as they climb
    private int lastXPTick = -1, lastCreditTick = -1;
    private bool xpStarted, cashLanded;

    private void CountSounds(float xpK, float crK)
    {
        MultiplayerUIStyle st = MultiplayerUIStyle.Current;
        if (xpK > 0f && !xpStarted)
        {
            xpStarted = true;
            Play(st.resultsXP, 0.6f);
        }
        int xt = Mathf.FloorToInt(xpK * 12f);
        if (xpK > 0f && xpK < 1f && xt != lastXPTick)
        {
            lastXPTick = xt;
            Play(st.resultsTick, 0.35f, 1f + xpK * 0.8f);
        }
        int ct = Mathf.FloorToInt(crK * 12f);
        if (!info.creditsDropped && crK > 0f && crK < 1f && ct != lastCreditTick)
        {
            lastCreditTick = ct;
            Play(st.resultsTick, 0.35f, 1.2f + crK * 0.8f);
        }
        if (crK >= 1f && !cashLanded)
        {
            cashLanded = true;
            Play(st.resultsCash, 0.8f);
            creditsValue.rectTransform.localScale = Vector3.one * 1.3f;
        }
        creditsValue.rectTransform.localScale = Vector3.Lerp(creditsValue.rectTransform.localScale, Vector3.one, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
    }

    // ---------------------------------------------------------------- Animation

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        age += dt;

        if (closing)
        {
            closeAge += dt;
            float k = Mathf.Clamp01(closeAge / 0.25f);
            group.alpha = 1f - k;
            card.localScale = Vector3.one * Mathf.Lerp(1f, 0.92f, k);
            if (k >= 1f)
                Destroy(gameObject);
            return;
        }

        // Card pops in
        float inK = Mathf.Clamp01(age / 0.3f);
        group.alpha = inK;
        card.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, 1f - Mathf.Pow(1f - inK, 3f));

        // Rows slide in one after another
        for (int r = 0; r < rows.Count; r++)
        {
            var (g, rt, at) = rows[r];
            float k = Mathf.Clamp01((age - at) / 0.25f);
            g.alpha = k;
            rt.localPosition = new Vector3(Mathf.Lerp(-40f, 0f, 1f - Mathf.Pow(1f - k, 3f)), rt.localPosition.y, 0f);
            if (k > 0f && popped.Add(r) && r > 0)
                Play(MultiplayerUIStyle.Current.resultsTick, 0.5f, 0.9f + r * 0.04f);
        }

        // Numbers count up
        float c = Mathf.Clamp01((age - 0.55f) / 0.7f);
        xpValue.text = "+" + Mathf.RoundToInt(info.xp * c) + " XP";
        float c2 = Mathf.Clamp01((age - 0.75f) / 0.7f);
        creditsValue.text = info.creditsDropped ? info.credits.ToString("N0") : "+$" + Mathf.RoundToInt(info.credits * c2).ToString("N0");
        CountSounds(info.xp > 0 ? c : 0f, info.credits > 0 ? c2 : 0f);

        AnimateXP();

        bool key = (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame)) || GameInput.ConfirmPressed;
        if (key && age > 0.5f)
            Close();
    }

    // The bar fills from your old XP to your new XP, rolling over (LEVEL UP!) for each level gained
    private int shownLevel = -1;

    private void AnimateXP()
    {
        const float start = 1.35f, perLevel = 0.9f;
        if (info.xpForLevel == null || age < start)
            return;
        float t = (age - start) / perLevel; // one unit per level segment
        int levelsUp = Mathf.Max(0, info.newLevel - info.oldLevel);
        int seg = Mathf.Min(Mathf.FloorToInt(t), levelsUp);
        float k = Mathf.Clamp01(t - seg);
        int level = info.oldLevel + seg;
        float max = info.xpForLevel(level);
        float from = seg == 0 ? info.oldXP : 0f;
        float to = seg < levelsUp ? max : info.newXP;
        SetBar(Mathf.Lerp(from, to, 1f - Mathf.Pow(1f - k, 2f)), max);

        if (level != shownLevel)
        {
            if (shownLevel > 0 && level > shownLevel)
            {
                levelUp.text = "LEVEL UP!";
                levelUp.rectTransform.localScale = Vector3.one * 1.4f;
                Play(MultiplayerUIStyle.Current.resultsLevelUp != null ? MultiplayerUIStyle.Current.resultsLevelUp : info.levelUp, 0.9f);
            }
            shownLevel = level;
            levelText.text = "LEVEL " + level;
        }
        levelUp.rectTransform.localScale = Vector3.Lerp(levelUp.rectTransform.localScale, Vector3.one, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
    }

    private void Close()
    {
        if (closing)
            return;
        closing = true;
        Play(MultiplayerUIStyle.Current.resultsClose, 0.7f);
        open = Mathf.Max(0, open - 1);
        if (open == 0)
            info.onClose?.Invoke();
    }

    private void OnDestroy()
    {
        if (!closing)
        {
            open = Mathf.Max(0, open - 1);
            if (open == 0)
                info.onClose?.Invoke();
        }
    }
}
