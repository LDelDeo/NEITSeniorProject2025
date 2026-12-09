using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Everything you unlock by levelling up, in one place: the ranks and their perks, and the crimes
/// each level opens up. Used by the CAREER screen and the level-up popup.
/// </summary>
public static class Progression
{
    public struct CrimeUnlock
    {
        public string key, name;
        public int tier;
        public int Level => CrimeSpawner.RequiredLevel(key);
    }

    public static readonly CrimeUnlock[] Crimes =
    {
        new CrimeUnlock { key = "IllegalParking", name = "Illegal Parking", tier = 1 },
        new CrimeUnlock { key = "Graffiti", name = "Graffiti", tier = 1 },
        new CrimeUnlock { key = "Vandalism", name = "Vandalism", tier = 2 },
        new CrimeUnlock { key = "StreetFight", name = "Street Fight", tier = 2 },
        new CrimeUnlock { key = PursuitCrime.Key, name = "Pursuit", tier = 2 },
        new CrimeUnlock { key = "DrugDeal", name = "Drug Deal", tier = 2 },
        new CrimeUnlock { key = "ArmedRobbery", name = "Armed Robbery", tier = 3 },
        new CrimeUnlock { key = "BombPlant", name = "Bomb Plant", tier = 3 },
        new CrimeUnlock { key = CasinoHeist.Key, name = "Casino Heist", tier = 4 },
    };

    public static int RankLevel(Ranks.Rank r) =>
        r == Ranks.Rank.Chief ? Ranks.ChiefLevel :
        r == Ranks.Rank.Sergeant ? Ranks.SergeantLevel :
        r == Ranks.Rank.Detective ? Ranks.DetectiveLevel : 1;

    public static int Level => LocalPlayer.Data != null ? Mathf.Max(1, LocalPlayer.Data.level) : Ranks.Level;

    public static string TierTag(int tier) =>
        "<color=#" + ColorUtility.ToHtmlStringRGB(CrimesHud.TierColor(tier)) + ">[" + CrimesHud.TierLabel(tier) + "]</color>";

    /// <summary>Called after a level up: pops up the new level and everything it unlocked.</summary>
    public static void OnLevelUp(int before, int after)
    {
        if (after <= before)
            return;

        var lines = new List<string>();
        Ranks.Rank oldRank = Ranks.For(before), newRank = Ranks.For(after);
        if (newRank > oldRank)
            lines.Add("<color=#FFD54A>PROMOTED TO " + Ranks.Name(newRank).ToUpper() + "</color>   <size=85%>Perk: " + Ranks.PerkText(newRank) + "</size>");
        foreach (CrimeUnlock c in Crimes)
            if (c.Level > before && c.Level <= after)
                lines.Add("NEW CRIME   " + TierTag(c.tier) + " " + c.name);

        UnlockPopup.Show(after, lines);
    }
}

/// <summary>
/// "LEVEL 6" card that drops in at the top of the screen with what you just unlocked. Doesn't
/// block anything, and queues up if you level twice in a row.
/// </summary>
public class UnlockPopup : MonoBehaviour
{
    private static UnlockPopup instance;
    private readonly Queue<(int level, List<string> lines)> queue = new Queue<(int, List<string>)>();

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform card;
    private TextMeshProUGUI title, body;
    private float shownFor = -1f;
    private const float Hold = 6f;

    public static void Show(int level, List<string> lines)
    {
        if (instance == null)
        {
            var go = new GameObject("UnlockPopup");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<UnlockPopup>();
        }
        instance.queue.Enqueue((level, lines));
    }

    private void Build()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("UnlockPopupCanvas", 945);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        Image bg = RuntimeUI.Panel("Card", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(640f, 200f), RuntimeUI.PanelColor);
        card = bg.rectTransform;
        Image stripe = RuntimeUI.Panel("Stripe", bg.transform, new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(640f, 6f), new Color(1f, 0.84f, 0.3f, 1f));
        stripe.raycastTarget = false;
        title = RuntimeUI.Text("Title", bg.transform, "", 50, new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(600f, 60f));
        title.color = new Color(1f, 0.84f, 0.3f, 1f);
        body = RuntimeUI.Text("Body", bg.transform, "", 25, new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(600f, 120f));
        body.richText = true;
        canvas.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (shownFor < 0f)
        {
            if (queue.Count == 0)
                return;
            if (canvas == null)
                Build();
            var next = queue.Dequeue();
            title.text = "LEVEL " + next.level;
            body.text = next.lines.Count > 0 ? string.Join("\n", next.lines) : "<size=85%><color=#BBBBBB>Keep going: check CAREER in the pause menu for what's next</color></size>";
            float h = 120f + Mathf.Max(1, next.lines.Count) * 34f;
            card.sizeDelta = new Vector2(640f, h);
            body.rectTransform.sizeDelta = new Vector2(600f, h - 90f);
            body.rectTransform.anchoredPosition = new Vector2(0f, -86f - (h - 90f) * 0.5f);
            canvas.gameObject.SetActive(true);
            shownFor = 0f;
        }

        shownFor += Time.unscaledDeltaTime;
        // Drops in with a little overshoot, holds, then fades up and away
        float inK = Mathf.Clamp01(shownFor / 0.45f);
        float back = 1f + 2.2f * Mathf.Pow(inK - 1f, 3f) + 1.2f * Mathf.Pow(inK - 1f, 2f);
        float outK = Mathf.Clamp01((shownFor - Hold) / 0.4f);
        group.alpha = Mathf.Min(inK * 2f, 1f) * (1f - outK);
        float y = Mathf.LerpUnclamped(80f, -150f, back) + outK * 60f;
        card.anchoredPosition = new Vector2(0f, y);
        float pop = 1f + 0.06f * Mathf.Sin(Mathf.Clamp01(shownFor / 0.6f) * Mathf.PI);
        card.localScale = Vector3.one * pop;

        if (outK >= 1f)
        {
            canvas.gameObject.SetActive(false);
            shownFor = -1f;
        }
    }
}

/// <summary>
/// CAREER screen (C in the city, or the button in the pause menu): your level and XP, every rank with its perk, every crime
/// with the level it unlocks at, your active perks and what's coming up next.
/// </summary>
public class ProgressScreen : MonoBehaviour
{
    private static ProgressScreen instance;
    private static int closedFrame = -1;
    private int openedFrame;

    public static bool IsOpen => instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf;
    /// <summary>Escape closes this screen, so the pause menu should ignore it this frame.</summary>
    public static bool BlocksEscape => IsOpen || Time.frameCount == closedFrame;

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform content;
    private float shownFor;
    private bool fromPause;

    public const string Hotkey = "C";

    // C in the city opens it as a quick look: the game keeps going, C or Escape closes it
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (instance == null)
        {
            var go = new GameObject("ProgressScreen");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ProgressScreen>();
        }
    }

    private static bool CanPeek =>
        LocalPlayer.Transform != null && !PauseMenu.IsPausedNow && !ChatBox.BlocksKeys && !OnlineOverlay.IsOpen
        && !SettingsScreen.IsOpen && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == MultiplayerSession.GameScene;

    private static readonly Color Locked = new Color(1f, 1f, 1f, 0.35f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f, 1f);

    public static void Open() => Open(true);

    private static void Open(bool fromPauseMenu)
    {
        Init();
        instance.fromPause = fromPauseMenu;
        instance.Show();
    }

    public static void Close()
    {
        if (!IsOpen)
            return;
        instance.canvas.gameObject.SetActive(false);
        closedFrame = Time.frameCount;
    }

    private void Show()
    {
        if (canvas == null)
        {
            canvas = RuntimeUI.CreateOverlayCanvas("CareerCanvas", 950);
            canvas.transform.SetParent(transform, false);
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            RuntimeUI.EnsureEventSystem();
        }
        if (content != null)
            Destroy(content.gameObject);
        Build();
        group.blocksRaycasts = fromPause; // the quick look doesn't catch clicks
        canvas.gameObject.SetActive(true);
        openedFrame = Time.frameCount;
        shownFor = 0f;
    }

    private void Build()
    {
        content = RuntimeUI.Rect("Content", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(content);

        Image dim = RuntimeUI.Panel("Dim", content, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero,
            new Color(0.02f, 0.03f, 0.06f, fromPause ? 0.94f : 0.86f));
        RuntimeUI.Stretch(dim.rectTransform); // also stops clicks reaching the pause menu
        dim.raycastTarget = fromPause;

        int level = Progression.Level;
        Ranks.Rank rank = Ranks.For(level);
        PlayerData data = LocalPlayer.Data;

        RuntimeUI.Text("Title", content, "CAREER", 60, new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(800f, 70f));
        TextMeshProUGUI sub = RuntimeUI.Text("Level", content, "LEVEL " + level + "   |   " + Ranks.Name(rank).ToUpper(), 30,
            new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(900f, 40f));
        sub.color = Gold;

        // XP bar
        float xpK = data != null && data.xpToNextLevel > 0 ? Mathf.Clamp01((float)data.xp / data.xpToNextLevel) : 0f;
        Image barBack = RuntimeUI.Panel("XPBack", content, new Vector2(0.5f, 1f), new Vector2(0f, -164f), new Vector2(700f, 14f), new Color(1f, 1f, 1f, 0.12f));
        Image fill = RuntimeUI.Panel("XPFill", barBack.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(700f * xpK, 14f), Gold);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        if (data != null)
            RuntimeUI.Text("XPText", content, data.xp + " / " + data.xpToNextLevel + " XP to level " + (level + 1), 20,
                new Vector2(0.5f, 1f), new Vector2(0f, -192f), new Vector2(700f, 30f)).color = new Color(1f, 1f, 1f, 0.7f);

        BuildRanks(Column("RANKS", -580f), level, rank);
        BuildCrimes(Column("CRIME UNLOCKS", 0f), level);
        BuildPerks(Column("YOUR PERKS", 580f), level, rank);

        if (fromPause)
        {
            Button back = RuntimeUI.Button("Back", content, "BACK", new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(300f, 60f), Close);
            back.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
            ButtonJuice.Add(back);
        }
        else
            RuntimeUI.Text("Close", content, "[" + Hotkey + "]  CLOSE", 24, new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(400f, 40f))
                .color = new Color(1f, 1f, 1f, 0.7f);
    }

    private RectTransform Column(string heading, float x)
    {
        Image col = RuntimeUI.Panel(heading, content, new Vector2(0.5f, 0.5f), new Vector2(x, -40f), new Vector2(540f, 660f), RuntimeUI.PanelColor);
        RuntimeUI.Text("Heading", col.transform, heading, 30, new Vector2(0.5f, 1f), new Vector2(0f, -32f), new Vector2(500f, 44f));
        return col.rectTransform;
    }

    private void BuildRanks(RectTransform col, int level, Ranks.Rank current)
    {
        for (int i = 0; i <= (int)Ranks.Rank.Chief; i++)
        {
            Ranks.Rank r = (Ranks.Rank)i;
            bool have = r <= current;
            float y = -72f - i * 142f;
            Image row = RuntimeUI.Panel("Rank" + i, col, new Vector2(0.5f, 1f), new Vector2(0f, y - 64f), new Vector2(500f, 128f),
                r == current ? new Color(1f, 0.84f, 0.3f, 0.16f) : new Color(1f, 1f, 1f, have ? 0.07f : 0.03f));
            TextMeshProUGUI name = RuntimeUI.Text("Name", row.transform, Ranks.Name(r).ToUpper(), 32, new Vector2(0f, 1f), new Vector2(160f, -30f),
                new Vector2(290f, 40f), TextAlignmentOptions.Left);
            name.color = have ? (r == current ? Gold : Color.white) : Locked;
            string perk = r == Ranks.Rank.Officer ? "Starting rank" : "Perk: " + Ranks.PerkText(r);
            TextMeshProUGUI p = RuntimeUI.Text("Perk", row.transform, perk, 22, new Vector2(0f, 1f), new Vector2(240f, -74f),
                new Vector2(450f, 34f), TextAlignmentOptions.Left);
            p.color = have ? new Color(1f, 1f, 1f, 0.85f) : Locked;
            string tag = r == current ? "CURRENT" : have ? "UNLOCKED" : "LEVEL " + Progression.RankLevel(r);
            TextMeshProUGUI t = RuntimeUI.Text("Tag", row.transform, tag, 20, new Vector2(1f, 1f), new Vector2(-80f, -30f),
                new Vector2(140f, 30f), TextAlignmentOptions.Right);
            t.color = r == current ? Gold : have ? new Color(0.4f, 0.9f, 0.5f) : Locked;
        }
    }

    private void BuildCrimes(RectTransform col, int level)
    {
        Progression.CrimeUnlock[] list = (Progression.CrimeUnlock[])Progression.Crimes.Clone();
        System.Array.Sort(list, (a, b) => a.Level.CompareTo(b.Level));
        for (int i = 0; i < list.Length; i++)
        {
            Progression.CrimeUnlock c = list[i];
            bool have = level >= c.Level;
            float y = -96f - i * 62f;
            Image row = RuntimeUI.Panel("Crime" + i, col, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(500f, 54f),
                new Color(1f, 1f, 1f, have ? 0.07f : 0.03f));
            Color tc = CrimesHud.TierColor(c.tier);
            Image badge = RuntimeUI.Panel("Tier", row.transform, new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(52f, 40f),
                have ? tc : new Color(tc.r, tc.g, tc.b, 0.3f));
            TextMeshProUGUI tl = RuntimeUI.Text("TierText", badge.transform, CrimesHud.TierLabel(c.tier), 20, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52f, 40f));
            tl.color = new Color(0.05f, 0.05f, 0.05f, have ? 1f : 0.6f);
            tl.fontStyle = FontStyles.Bold;
            TextMeshProUGUI n = RuntimeUI.Text("Name", row.transform, c.name, 25, new Vector2(0f, 0.5f), new Vector2(220f, 0f),
                new Vector2(290f, 40f), TextAlignmentOptions.Left);
            n.color = have ? Color.white : Locked;
            TextMeshProUGUI lv = RuntimeUI.Text("Level", row.transform, have ? "LV " + c.Level : "LOCKED  LV " + c.Level, 19,
                new Vector2(1f, 0.5f), new Vector2(-84f, 0f), new Vector2(150f, 30f), TextAlignmentOptions.Right);
            lv.color = have ? new Color(0.4f, 0.9f, 0.5f) : Locked;
        }
    }

    private void BuildPerks(RectTransform col, int level, Ranks.Rank rank)
    {
        var s = new System.Text.StringBuilder();
        bool any = false;
        for (Ranks.Rank r = Ranks.Rank.Detective; r <= rank; r++)
        {
            s.Append("<color=#66E080>+</color> ").Append(Ranks.PerkText(r)).Append("  <size=75%><color=#AAAAAA>(").Append(Ranks.Name(r)).Append(")</color></size>\n");
            any = true;
        }
        if (Races.Current != Races.Race.Human)
        {
            s.Append("<color=#66E080>+</color> ").Append(Races.Blurbs[(int)Races.Current]).Append("  <size=75%><color=#AAAAAA>(")
                .Append(Races.Names[(int)Races.Current]).Append(")</color></size>\n");
            any = true;
        }
        if (!any)
            s.Append("<color=#AAAAAA>No perks yet. Reach Detective at level ").Append(Ranks.DetectiveLevel).Append(" for your first.</color>\n");

        // What the next few levels bring
        s.Append("\n<size=110%><b>COMING UP</b></size>\n");
        int shown = 0;
        for (int lv = level + 1; lv <= Ranks.ChiefLevel && shown < 4; lv++)
        {
            foreach (Progression.CrimeUnlock c in Progression.Crimes)
                if (c.Level == lv && shown < 4)
                {
                    s.Append("<color=#AAAAAA>LV ").Append(lv).Append("</color>  ").Append(Progression.TierTag(c.tier)).Append(' ').Append(c.name).Append('\n');
                    shown++;
                }
            for (Ranks.Rank r = Ranks.Rank.Detective; r <= Ranks.Rank.Chief; r++)
                if (Progression.RankLevel(r) == lv && shown < 4)
                {
                    s.Append("<color=#AAAAAA>LV ").Append(lv).Append("</color>  <color=#FFD54A>").Append(Ranks.Name(r)).Append("</color>: ")
                        .Append(Ranks.PerkText(r)).Append('\n');
                    shown++;
                }
        }
        if (shown == 0)
            s.Append("<color=#AAAAAA>You've unlocked everything. Nice work, Chief.</color>");

        TextMeshProUGUI t = RuntimeUI.Text("Perks", col, s.ToString(), 24, new Vector2(0.5f, 1f), new Vector2(0f, -340f), new Vector2(480f, 560f),
            TextAlignmentOptions.TopLeft);
        t.richText = true;
    }

    private void Update()
    {
        bool hotkey = Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame && !ChatBox.BlocksKeys;
        if (!IsOpen)
        {
            if (hotkey && CanPeek)
                Open(false);
            return;
        }

        // Fades and rises in
        shownFor += Time.unscaledDeltaTime;
        float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.3f), 3f);
        group.alpha = k;
        content.anchoredPosition = new Vector2(0f, Mathf.Lerp(-40f, 0f, k));

        // Escape (or C for the quick look, or leaving the pause menu) closes it
        bool fresh = Time.frameCount == openedFrame;
        bool esc = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !fresh;
        PauseMenu pause = PauseMenu.Current;
        if (esc || (!fromPause && hotkey && !fresh) || (fromPause && pause != null && !pause.IsPaused)
            || (!fromPause && (PauseMenu.IsPausedNow || LocalPlayer.Transform == null)))
            Close();
    }
}
