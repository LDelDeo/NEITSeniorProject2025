using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The upgrade store as a skill tree. Four branches grow up from your badge: Firearm, Baton, Vitality
/// and Ammo. Each node is one level, bought in order; the node above the last one you own is the next
/// to buy. Hover a node to see what it does, click the glowing one (or BUY, or Enter) to buy it.
///
/// It sits on top of the store scene's old sliders (hidden) and buys through UpgradeManager, so
/// costs, saving and stats are exactly the same as before.
/// </summary>
public class UpgradeSkillTree : MonoBehaviour
{
    private enum Branch { Firearm, Baton, Vitality, Ammo }
    private const int Branches = 4;
    private const int NodesPerBranch = 10;
    private const int AmmoPerNode = 10; // ammo has 99 small levels: each node holds ten of them

    private static readonly string[] BranchNames = { "FIREARM", "BATON", "VITALITY", "AMMO" };
    private static readonly string[] BranchBlurb =
    {
        "Harder hitting lethal rounds.",
        "Heavier non-lethal takedowns.",
        "More health to soak up a fight.",
        "Bigger magazines, fewer reloads.",
    };
    private static readonly Color[] BranchColors =
    {
        new Color(0.95f, 0.32f, 0.26f),
        new Color(0.30f, 0.62f, 1f),
        new Color(0.35f, 0.90f, 0.45f),
        new Color(1f, 0.80f, 0.25f),
    };

    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.12f);
    private static readonly Color NodeDark = new Color(0.06f, 0.08f, 0.13f, 1f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Poor = new Color(1f, 0.4f, 0.35f);

    private const float NodeGap = 64f;
    private const float BottomY = -330f;   // first node of each branch
    private const float RootY = -440f;
    private static readonly float[] BranchX = { -735f, -455f, -175f, 105f };

    private UpgradeManager manager;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform content;
    private float shownFor;

    private TextMeshProUGUI credits, total, dTitle, dBlurb, dNow, dNext, dCost;
    private Image dStripe;
    private Button buy;
    private TextMeshProUGUI buyLabel;
    private RectTransform creditPop;
    private TextMeshProUGUI creditPopText;
    private float creditPopAge = 99f;

    private class Node
    {
        public Branch branch;
        public int index;           // 0..9 up the branch
        public RectTransform rect;
        public Image outer, inner, fill;
        public TextMeshProUGUI label;
        public Image lineBelow;     // the link down to the node (or root) below
        public float punch;
    }

    private readonly Node[,] nodes = new Node[Branches, NodesPerBranch];
    private Branch selected = Branch.Firearm;
    private int selectedIndex = -1; // -1: follow the next node to buy
    private RectTransform ring;
    private float ringAge = 99f;
    private Color ringColor;

    // ---------------------------------------------------------------- Levels

    private static int Level(Branch b)
    {
        switch (b)
        {
            case Branch.Firearm: return UpgradeLevels.GunLevel;
            case Branch.Baton: return UpgradeLevels.BatonLevel;
            case Branch.Vitality: return UpgradeLevels.HealthLevel;
            default: return Mathf.Clamp(GameSave.GetInt("AmmoLevel", 0), 0, UpgradeLevels.MaxAmmoLevel);
        }
    }

    private static int MaxLevel(Branch b) =>
        b == Branch.Ammo ? UpgradeLevels.MaxAmmoLevel : b == Branch.Vitality ? UpgradeLevels.MaxHealthLevel : UpgradeLevels.MaxDamageLevel;

    private static int Cost(Branch b, int level) => b == Branch.Ammo ? UpgradeLevels.AmmoCost(level) : UpgradeLevels.Cost(level);

    // Levels a node holds: one for most branches, ten for ammo (the last one nine)
    private static int NodeFirstLevel(Branch b, int index) => b == Branch.Ammo ? index * AmmoPerNode : index;
    private static int NodeLevels(Branch b, int index) =>
        b == Branch.Ammo ? Mathf.Min(AmmoPerNode, UpgradeLevels.MaxAmmoLevel - index * AmmoPerNode) : 1;

    /// <summary>0 = not started, 1 = owned, in between = part way (ammo).</summary>
    private static float NodeProgress(Branch b, int index) =>
        Mathf.Clamp01((Level(b) - NodeFirstLevel(b, index)) / (float)NodeLevels(b, index));

    private static int NextNode(Branch b)
    {
        int level = Level(b);
        if (level >= MaxLevel(b))
            return -1;
        return b == Branch.Ammo ? level / AmmoPerNode : level;
    }

    private static string Effect(Branch b, int level)
    {
        switch (b)
        {
            case Branch.Firearm: return "Gun damage  x" + UpgradeLevels.GunDamage(level).ToString("0.0");
            case Branch.Baton: return "Baton damage  x" + UpgradeLevels.BatonDamage(level).ToString("0");
            case Branch.Vitality: return "Max health  " + UpgradeLevels.MaxHealth(level).ToString("0") + " HP";
            default: return "Magazine  " + (16 + 2 * level) + " rounds";
        }
    }

    private static string Roman(int n)
    {
        string[] r = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };
        return n >= 1 && n <= r.Length ? r[n - 1] : n.ToString();
    }

    // ---------------------------------------------------------------- Build

    private void Start()
    {
        manager = GetComponent<UpgradeManager>();
        HideOldStore();

        canvas = RuntimeUI.CreateOverlayCanvas("SkillTreeCanvas", 150);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        RuntimeUI.EnsureEventSystem();

        Image dim = RuntimeUI.Panel("Backdrop", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.96f));
        RuntimeUI.Stretch(dim.rectTransform);
        content = RuntimeUI.Rect("Content", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(content);

        BuildHeader();
        BuildTree();
        BuildDetails();

        Button exit = RuntimeUI.Button("Exit", content, "EXIT", new Vector2(0f, 0f), new Vector2(190f, 64f), new Vector2(260f, 64f), Exit);
        exit.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
        ButtonJuice.Add(exit);

        Refresh();
    }

    // The scene's old sliders, buttons and labels: hidden, but still there for UpgradeManager
    private void HideOldStore()
    {
        if (manager == null)
            return;
        Component[] parts = { manager.gunUpgradeButton, manager.gunDamageSlider, manager.creditsText, manager.batonUpgradeButton, manager.ammoSlider };
        foreach (Component part in parts)
        {
            if (part == null)
                continue;
            Canvas old = part.GetComponentInParent<Canvas>(true);
            if (old == null)
                continue;
            old = old.rootCanvas;
            CanvasGroup g = old.GetComponent<CanvasGroup>();
            if (g == null) g = old.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0f;
            g.blocksRaycasts = false;
            g.interactable = false;
        }
    }

    private void BuildHeader()
    {
        Image bar = RuntimeUI.Panel("Header", content, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(1800f, 96f), RuntimeUI.PanelColor);
        RuntimeUI.Panel("Stripe", bar.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 96f), Gold).raycastTarget = false;
        TextMeshProUGUI title = RuntimeUI.Text("Title", bar.transform, "UPGRADES", 54, new Vector2(0f, 0.5f), new Vector2(230f, 4f), new Vector2(420f, 70f), TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        RuntimeUI.Text("Sub", bar.transform, "SKILL TREE", 22, new Vector2(0f, 0.5f), new Vector2(560f, 0f), new Vector2(260f, 40f), TextAlignmentOptions.Left)
            .color = new Color(1f, 1f, 1f, 0.5f);

        total = RuntimeUI.Text("Total", bar.transform, "", 24, new Vector2(1f, 0.5f), new Vector2(-620f, 0f), new Vector2(360f, 40f), TextAlignmentOptions.Right);
        total.color = new Color(1f, 1f, 1f, 0.7f);
        credits = RuntimeUI.Text("Credits", bar.transform, "", 40, new Vector2(1f, 0.5f), new Vector2(-200f, 0f), new Vector2(360f, 60f), TextAlignmentOptions.Right);
        credits.color = Gold;
        credits.fontStyle = FontStyles.Bold;

        creditPop = RuntimeUI.Rect("CreditPop", bar.transform, new Vector2(1f, 0.5f), new Vector2(-200f, -50f), new Vector2(360f, 40f));
        creditPopText = RuntimeUI.Text("Text", creditPop, "", 28, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(360f, 40f), TextAlignmentOptions.Right);
        creditPopText.color = Poor;
        creditPop.gameObject.SetActive(false);
    }

    private void BuildTree()
    {
        RectTransform tree = RuntimeUI.Rect("Tree", content, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));

        // The root: your badge, where every branch starts
        float rootX = (BranchX[0] + BranchX[Branches - 1]) * 0.5f;
        Image trunk = RuntimeUI.Panel("Trunk", tree, new Vector2(0.5f, 0.5f), new Vector2(rootX, (RootY + BottomY - 40f) * 0.5f + 10f), new Vector2(4f, 70f), Dim);
        trunk.raycastTarget = false;
        Image cross = RuntimeUI.Panel("Crossbar", tree, new Vector2(0.5f, 0.5f), new Vector2(rootX, BottomY - 44f), new Vector2(BranchX[Branches - 1] - BranchX[0] + 4f, 4f), Dim);
        cross.raycastTarget = false;
        RectTransform root = RuntimeUI.Rect("Root", tree, new Vector2(0.5f, 0.5f), new Vector2(rootX, RootY), new Vector2(84f, 84f));
        Image rootOuter = RuntimeUI.Panel("Outer", root, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f, 64f), Gold);
        rootOuter.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        rootOuter.raycastTarget = false;
        Image rootInner = RuntimeUI.Panel("Inner", rootOuter.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52f, 52f), NodeDark);
        rootInner.raycastTarget = false;
        // A solid gold gem in the middle (the font has no star glyph: "★" showed as an empty box)
        Image star = RuntimeUI.Panel("Star", root, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 24f), Gold);
        star.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        star.raycastTarget = false;

        for (int b = 0; b < Branches; b++)
        {
            Branch branch = (Branch)b;
            Color c = BranchColors[b];
            float x = BranchX[b];

            // Branch name above the top node
            TextMeshProUGUI name = RuntimeUI.Text("Name", tree, BranchNames[b], 28, new Vector2(0.5f, 0.5f),
                new Vector2(x, BottomY + NodeGap * (NodesPerBranch - 1) + 64f), new Vector2(260f, 40f));
            name.color = c;
            name.fontStyle = FontStyles.Bold;

            for (int i = 0; i < NodesPerBranch; i++)
            {
                float y = BottomY + i * NodeGap;
                var n = new Node { branch = branch, index = i };

                // The link down to the node below (or the crossbar)
                float linkLength = i == 0 ? 44f : NodeGap;
                n.lineBelow = RuntimeUI.Panel("Link" + i, tree, new Vector2(0.5f, 0.5f), new Vector2(x, y - linkLength * 0.5f), new Vector2(4f, linkLength), Dim);
                n.lineBelow.raycastTarget = false;
                n.lineBelow.transform.SetAsFirstSibling();

                bool milestone = branch == Branch.Ammo ? i == NodesPerBranch - 1 : (i + 1) % 5 == 0;
                float size = milestone ? 46f : 36f;
                n.rect = RuntimeUI.Rect(BranchNames[b] + (i + 1), tree, new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(64f, 60f));
                Image hit = n.rect.gameObject.AddComponent<Image>();
                hit.color = new Color(0f, 0f, 0f, 0f);
                n.outer = RuntimeUI.Panel("Outer", n.rect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), c);
                n.outer.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                n.outer.raycastTarget = false;
                n.inner = RuntimeUI.Panel("Inner", n.outer.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size - 8f, size - 8f), NodeDark);
                n.inner.raycastTarget = false;
                // Part-way fill for ammo nodes (and full for owned ones)
                n.fill = RuntimeUI.Panel("Fill", n.inner.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size - 8f, size - 8f), c);
                n.fill.raycastTarget = false;
                n.fill.sprite = RuntimeUI.WhiteSprite;
                n.fill.type = Image.Type.Filled;
                n.fill.fillMethod = Image.FillMethod.Vertical;
                n.fill.fillOrigin = 0;
                n.label = RuntimeUI.Text("Level", n.rect, branch == Branch.Ammo ? "+" + 2 * Mathf.Min((i + 1) * AmmoPerNode, UpgradeLevels.MaxAmmoLevel) : Roman(i + 1),
                    milestone ? 20f : 16f, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f, 40f));
                n.label.fontStyle = FontStyles.Bold;

                Button button = n.rect.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                Node captured = n;
                button.onClick.AddListener(() => Click(captured));
                SkillNodeHover hover = n.rect.gameObject.AddComponent<SkillNodeHover>();
                hover.onEnter = () => Select(captured.branch, captured.index);

                nodes[b, i] = n;
            }
        }

        // The flash that bursts out of a node when it's bought
        ring = RuntimeUI.Rect("Ring", tree, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60f, 60f));
        Image ringImage = ring.gameObject.AddComponent<Image>();
        ringImage.raycastTarget = false;
        ring.localRotation = Quaternion.Euler(0f, 0f, 45f);
        ring.gameObject.SetActive(false);
    }

    private void BuildDetails()
    {
        Image card = RuntimeUI.Panel("Details", content, new Vector2(0.5f, 0.5f), new Vector2(600f, -40f), new Vector2(560f, 640f), RuntimeUI.PanelColor);
        dStripe = RuntimeUI.Panel("Stripe", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(560f, 6f), Gold);
        dStripe.raycastTarget = false;

        dTitle = RuntimeUI.Text("Title", card.transform, "", 40, new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(500f, 56f), TextAlignmentOptions.Left);
        dTitle.fontStyle = FontStyles.Bold;
        dBlurb = RuntimeUI.Text("Blurb", card.transform, "", 22, new Vector2(0.5f, 1f), new Vector2(0f, -112f), new Vector2(500f, 40f), TextAlignmentOptions.Left);
        dBlurb.color = new Color(1f, 1f, 1f, 0.6f);

        Image nowRow = RuntimeUI.Panel("NowRow", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -196f), new Vector2(500f, 64f), new Color(0.05f, 0.07f, 0.12f, 0.82f));
        RuntimeUI.Text("NowLabel", nowRow.transform, "NOW", 18, new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(80f, 30f), TextAlignmentOptions.Left).color = new Color(1f, 1f, 1f, 0.5f);
        dNow = RuntimeUI.Text("Now", nowRow.transform, "", 26, new Vector2(0f, 0.5f), new Vector2(290f, 0f), new Vector2(400f, 40f), TextAlignmentOptions.Left);

        Image nextRow = RuntimeUI.Panel("NextRow", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -270f), new Vector2(500f, 64f), new Color(0.05f, 0.07f, 0.12f, 0.82f));
        RuntimeUI.Text("NextLabel", nextRow.transform, "NEXT", 18, new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(80f, 30f), TextAlignmentOptions.Left).color = new Color(1f, 1f, 1f, 0.5f);
        dNext = RuntimeUI.Text("Next", nextRow.transform, "", 26, new Vector2(0f, 0.5f), new Vector2(290f, 0f), new Vector2(400f, 40f), TextAlignmentOptions.Left);
        dNext.richText = true;

        dCost = RuntimeUI.Text("Cost", card.transform, "", 34, new Vector2(0.5f, 0f), new Vector2(0f, 170f), new Vector2(500f, 50f));
        dCost.fontStyle = FontStyles.Bold;

        buy = RuntimeUI.Button("Buy", card.transform, "BUY", new Vector2(0.5f, 0f), new Vector2(0f, 84f), new Vector2(360f, 72f), BuySelected);
        buyLabel = buy.GetComponentInChildren<TextMeshProUGUI>();
        buyLabel.fontSize = 32;
        ButtonJuice.Add(buy);

        RuntimeUI.Text("Hint", content, "Hover a node to inspect it  |  Click the glowing node or press ENTER to buy", 20,
            new Vector2(0.5f, 0f), new Vector2(-180f, 40f), new Vector2(1000f, 30f)).color = new Color(1f, 1f, 1f, 0.45f);
    }

    // ---------------------------------------------------------------- Use

    private void Select(Branch b, int index)
    {
        selected = b;
        selectedIndex = index;
        RefreshDetails();
    }

    private void Click(Node n)
    {
        Select(n.branch, n.index);
        if (NextNode(n.branch) == n.index)
            BuySelected();
    }

    private void BuySelected()
    {
        Branch b = selected;
        int next = NextNode(b);
        if (next < 0 || manager == null || manager.playerData == null)
            return;
        int level = Level(b);
        int cost = Cost(b, level);
        if (manager.playerData.credits < cost)
        {
            nodes[(int)b, next].punch = -1f; // shake: can't afford
            return;
        }

        switch (b)
        {
            case Branch.Firearm: manager.UpgradeGunDamage(); break;
            case Branch.Baton: manager.UpgradeBatonDamage(); break;
            case Branch.Vitality: manager.UpgradeMaxHealth(); break;
            default: manager.UpgradeGunAmmo(); break;
        }
        if (Level(b) == level)
            return; // didn't go through
        Juice.Purchase();

        Node bought = nodes[(int)b, next];
        bought.punch = 1f;
        ring.anchoredPosition = bought.rect.anchoredPosition;
        ringColor = BranchColors[(int)b];
        ringAge = 0f;
        ring.gameObject.SetActive(true);
        creditPopText.text = "-$" + cost.ToString("N0");
        creditPopAge = 0f;
        creditPop.gameObject.SetActive(true);

        // Keep the details on the branch's next node
        int after = NextNode(b);
        selectedIndex = after >= 0 ? after : next;
        Refresh();
    }

    private void Exit()
    {
        if (manager != null)
            manager.OnExit();
    }

    // ---------------------------------------------------------------- Show

    private void Refresh()
    {
        int credit = manager != null && manager.playerData != null ? manager.playerData.credits : 0;
        credits.text = "$" + credit.ToString("N0");

        int owned = 0, all = 0;
        for (int b = 0; b < Branches; b++)
        {
            Branch branch = (Branch)b;
            // Count nodes, not levels: an ammo node holds ten levels
            bool ammo = branch == Branch.Ammo;
            owned += ammo ? Level(branch) / AmmoPerNode : Level(branch);
            all += ammo ? (MaxLevel(branch) + AmmoPerNode - 1) / AmmoPerNode : MaxLevel(branch);
        }
        total.text = "UPGRADES  " + owned + " / " + all;

        RefreshDetails();
    }

    private void RefreshDetails()
    {
        Branch b = selected;
        Color c = BranchColors[(int)b];
        int level = Level(b);
        int index = selectedIndex >= 0 ? selectedIndex : Mathf.Max(0, NextNode(b));
        int next = NextNode(b);

        dStripe.color = c;
        dTitle.color = c;
        string rank = b == Branch.Ammo ? "MAG " + Roman(index + 1) : Roman(index + 1);
        dTitle.text = BranchNames[(int)b] + "  " + rank;
        dBlurb.text = BranchBlurb[(int)b];
        dNow.text = Effect(b, level) + (b == Branch.Ammo ? "   (lv " + level + ")" : "");

        int credit = manager != null && manager.playerData != null ? manager.playerData.credits : 0;
        if (next < 0)
        {
            dNext.text = "<color=#66E080>Branch maxed out</color>";
            dCost.text = "MAXED";
            dCost.color = new Color(0.4f, 0.9f, 0.5f);
            buyLabel.text = "MAXED";
            buy.interactable = false;
            return;
        }

        if (index < next)
        {
            dNext.text = "<color=#66E080>Owned</color>   next: " + Effect(b, level + 1);
        }
        else if (index > next)
        {
            int needed = b == Branch.Ammo ? NodeFirstLevel(b, index) - level : index - level;
            dNext.text = "<color=#FFFFFF80>Locked: buy " + needed + " more first</color>";
        }
        else
            dNext.text = Effect(b, level + 1);

        int cost = Cost(b, level);
        bool afford = credit >= cost;
        dCost.text = "$" + cost.ToString("N0");
        dCost.color = afford ? Gold : Poor;
        buyLabel.text = afford ? "BUY " + BranchNames[(int)b] : "NEED $" + (cost - credit).ToString("N0");
        buy.interactable = afford;
    }

    private void Update()
    {
        if (canvas == null)
            return;
        float dt = Time.unscaledDeltaTime;

        // Fades and rises in
        shownFor += dt;
        float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(shownFor / 0.35f), 3f);
        group.alpha = k;
        content.anchoredPosition = new Vector2(0f, Mathf.Lerp(-40f, 0f, k));

        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
            BuySelected();

        int credit = manager != null && manager.playerData != null ? manager.playerData.credits : 0;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);

        for (int b = 0; b < Branches; b++)
        {
            Branch branch = (Branch)b;
            Color c = BranchColors[b];
            int next = NextNode(branch);
            bool afford = next >= 0 && credit >= Cost(branch, Level(branch));

            for (int i = 0; i < NodesPerBranch; i++)
            {
                Node n = nodes[b, i];
                float progress = NodeProgress(branch, i);
                bool isNext = i == next;
                bool isSelected = branch == selected && i == (selectedIndex >= 0 ? selectedIndex : next);

                n.fill.fillAmount = progress;
                if (progress >= 1f)
                {
                    n.outer.color = c;
                    n.label.color = new Color(0.04f, 0.05f, 0.08f);
                }
                else if (isNext)
                {
                    Color edge = afford ? c : Poor;
                    n.outer.color = Color.Lerp(edge * 0.6f, edge, pulse);
                    n.label.color = Color.white;
                }
                else
                {
                    n.outer.color = new Color(1f, 1f, 1f, 0.18f);
                    n.label.color = new Color(1f, 1f, 1f, 0.3f);
                }
                n.fill.color = progress >= 1f ? c : new Color(c.r, c.g, c.b, 0.55f);
                n.lineBelow.color = i == 0 ? (progress > 0f ? c : Dim) : (NodeProgress(branch, i - 1) >= 1f ? c : Dim);

                // Size: bigger when selected or next, a punch when bought, a shake when you can't afford it
                float scale = isSelected ? 1.18f : isNext ? 1f + 0.06f * pulse : 1f;
                float x = 0f;
                if (n.punch > 0f)
                {
                    scale += 0.5f * n.punch;
                    n.punch = Mathf.Max(0f, n.punch - dt * 3f);
                }
                else if (n.punch < 0f)
                {
                    x = Mathf.Sin(n.punch * 60f) * 8f * -n.punch;
                    n.punch = Mathf.Min(0f, n.punch + dt * 2.5f);
                }
                n.rect.localScale = Vector3.one * scale;
                n.outer.rectTransform.anchoredPosition = new Vector2(x, 0f);
            }
        }

        // The burst ring
        if (ring.gameObject.activeSelf)
        {
            ringAge += dt;
            float t = Mathf.Clamp01(ringAge / 0.45f);
            ring.localScale = Vector3.one * (1f + 1.6f * t);
            ring.GetComponent<Image>().color = new Color(ringColor.r, ringColor.g, ringColor.b, 0.6f * (1f - t));
            if (t >= 1f)
                ring.gameObject.SetActive(false);
        }

        // "-$cost" floats up from the credits
        if (creditPop.gameObject.activeSelf)
        {
            creditPopAge += dt;
            float t = Mathf.Clamp01(creditPopAge / 1.1f);
            creditPop.anchoredPosition = new Vector2(-200f, -50f - 30f * t);
            creditPopText.alpha = 1f - t;
            if (t >= 1f)
                creditPop.gameObject.SetActive(false);
        }

        // Credits can change from elsewhere on this screen (officers)
        if (Time.frameCount % 15 == 0)
            Refresh();
    }
}

/// <summary>Tells the skill tree which node the mouse is over.</summary>
public class SkillNodeHover : MonoBehaviour, IPointerEnterHandler
{
    public Action onEnter;
    public void OnPointerEnter(PointerEventData eventData) => onEnter?.Invoke();
}
