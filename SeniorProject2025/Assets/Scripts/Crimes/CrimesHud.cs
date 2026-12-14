using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The ACTIVE CRIMES card on the left of the HUD (replaces the old text list, which could end up
/// off screen). One row per crime: a coloured tier badge, the crime, and how far away it is, live.
/// New crimes slide in with a flash; cleared ones slide out. Shows when one of your officers is on
/// the way.
/// </summary>
public class CrimesHud : MonoBehaviour
{
    private struct Kind
    {
        public string tag, name;
        public int tier;
    }

    private static readonly Kind[] Tagged =
    {
        new Kind { tag = "crimeOne", name = "Illegal Parking", tier = 1 },
        new Kind { tag = "crimeTwo", name = "Graffiti", tier = 1 },
        new Kind { tag = "crimeThree", name = "Street Fight", tier = 2 },
        new Kind { tag = "crimeFour", name = "Drug Deal", tier = 2 },
        new Kind { tag = "crimeSeven", name = "Vandalism", tier = 2 },
        new Kind { tag = "crimeFive", name = "Armed Robbery", tier = 3 },
        new Kind { tag = "crimeSix", name = "Bomb Plant", tier = 3 },
    };

    private static readonly Color[] TierColors =
    {
        new Color(0.30f, 0.85f, 0.40f), // I
        new Color(1.00f, 0.88f, 0.20f), // II  yellow
        new Color(1.00f, 0.55f, 0.05f), // III orange
        new Color(0.95f, 0.15f, 0.15f), // IV  red
    };

    /// <summary>The colour for a crime tier (1-4): green, yellow, orange, red.</summary>
    public static Color TierColor(int tier) => TierColors[Mathf.Clamp(tier - 1, 0, 3)];
    public static string TierLabel(int tier) => TierLabels[Mathf.Clamp(tier - 1, 0, 3)];

    /// <summary>The crime's name from its tag ("crimeFive" is Armed Robbery).</summary>
    public static string NameForTag(string tag)
    {
        foreach (Kind k in Tagged)
            if (k.tag == tag)
                return k.name;
        return "a crime";
    }
    private static readonly string[] TierLabels = { "I", "II", "III", "IV" };

    private const float Width = 360f, RowHeight = 46f, RowGap = 6f, HeaderHeight = 44f;

    private class Row
    {
        public GameObject crime;
        public RectTransform rect;
        public CanvasGroup group;
        public Image flash;
        public TextMeshProUGUI name, distance;
        public string baseName;
        public float age, leaving = -1f;
        public int tier;
        public float y;
    }

    private Canvas canvas;
    private RectTransform card;
    private CanvasGroup cardGroup;
    private TextMeshProUGUI header;
    private readonly List<Row> rows = new List<Row>();
    private readonly List<(GameObject crime, string name, int tier)> found = new List<(GameObject, string, int)>();
    private float scanTimer;

    private static CrimesHud current;

    /// <summary>The crimes going on right now (crime, name, tier), as last scanned.</summary>
    public static IReadOnlyList<(GameObject crime, string name, int tier)> Found =>
        current != null ? current.found : (IReadOnlyList<(GameObject, string, int)>)System.Array.Empty<(GameObject, string, int)>();

    private void OnEnable() => current = this;

    public static void Ensure(GameObject host)
    {
        if (host.GetComponent<CrimesHud>() == null)
            host.AddComponent<CrimesHud>();
    }

    private void Start()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("CrimesHudCanvas", 14);
        canvas.transform.SetParent(transform, false);
        cardGroup = canvas.gameObject.AddComponent<CanvasGroup>();
        cardGroup.blocksRaycasts = false;
        cardGroup.interactable = false;

        card = RuntimeUI.Rect("Card", canvas.transform, new Vector2(0f, 1f), new Vector2(28f, -200f), new Vector2(Width, HeaderHeight));
        card.pivot = new Vector2(0f, 1f);
        Image headerBg = RuntimeUI.Panel("Header", card, new Vector2(0f, 1f), Vector2.zero, new Vector2(Width, HeaderHeight), RuntimeUI.PanelColor);
        headerBg.rectTransform.pivot = new Vector2(0f, 1f);
        Image stripe = RuntimeUI.Panel("Stripe", headerBg.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, HeaderHeight), MultiplayerUIStyle.Current.accentColor);
        stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
        header = RuntimeUI.Text("Title", headerBg.transform, "ACTIVE CRIMES", 24, new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(Width - 30f, HeaderHeight), TextAlignmentOptions.Left);
        header.rectTransform.pivot = new Vector2(0f, 0.5f);
        header.richText = true;
    }

    private void Update()
    {
        bool show = CrimeSpawner.Instance != null && !PauseMenu.IsPausedNow && !OnlineOverlay.IsOpen
                    && !(LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen) && !SettingsScreen.BlocksEscape && !ProgressScreen.IsOpen
            && !StationScreen.IsOpen && !OfficersScreen.IsOpen; // it peeked out from behind those screens
        float targetAlpha = show ? 1f : 0f;
        cardGroup.alpha = Mathf.MoveTowards(cardGroup.alpha, targetAlpha, Time.unscaledDeltaTime * 6f);

        if ((scanTimer -= Time.unscaledDeltaTime) <= 0f)
        {
            scanTimer = 0.25f;
            Scan();
        }
        Animate();
    }

    // ---------------------------------------------------------------- What's on

    private void Scan()
    {
        found.Clear();
        foreach (Kind k in Tagged)
            foreach (GameObject g in GameObject.FindGameObjectsWithTag(k.tag))
                found.Add((g, k.name, k.tier));
        foreach (PursuitCrime p in PursuitCrime.Active)
            if (p != null)
                found.Add((p.gameObject, "Reckless Driving", 2));
        if (CasinoHeist.Current != null)
            found.Add((CasinoHeist.Current.gameObject, CasinoHeist.Current.Title, 4));

        // Gone: slide out
        foreach (Row r in rows)
            if (r.leaving < 0f && (r.crime == null || !found.Exists(f => f.crime == r.crime)))
                r.leaving = 0f;

        // New: slide in
        foreach (var f in found)
            if (!rows.Exists(r => r.crime == f.crime && r.leaving < 0f))
                rows.Add(MakeRow(f.crime, f.name, f.tier));

        // Lowest tier first, then nearest
        rows.Sort((a, b) => a.tier != b.tier ? a.tier.CompareTo(b.tier) : Distance(a).CompareTo(Distance(b)));

        int live = rows.FindAll(r => r.leaving < 0f).Count;
        header.text = live == 0 ? "ACTIVE CRIMES  <color=#9AA0A6><size=80%>all clear</size></color>"
                                : "ACTIVE CRIMES  <color=#9AA0A6><size=80%>" + live + "</size></color>";
    }

    private static float Distance(Row r)
    {
        Transform me = LocalPlayer.IsInCar && LocalPlayer.Car.car != null ? LocalPlayer.Car.car.transform : LocalPlayer.Transform;
        if (r.crime == null || me == null)
            return float.MaxValue;
        return Vector3.Distance(me.position, r.crime.transform.position);
    }

    private Row MakeRow(GameObject crime, string name, int tier)
    {
        var row = new Row { crime = crime, tier = tier, baseName = name, y = -HeaderHeight - RowGap - rows.Count * (RowHeight + RowGap) };
        Image bg = RuntimeUI.Panel("Row " + name, card, new Vector2(0f, 1f), Vector2.zero, new Vector2(Width, RowHeight), new Color(0.05f, 0.07f, 0.12f, 0.82f));
        row.rect = bg.rectTransform;
        row.rect.pivot = new Vector2(0f, 1f);
        row.group = bg.gameObject.AddComponent<CanvasGroup>();
        Color tc = TierColors[Mathf.Clamp(tier - 1, 0, 3)];

        Image badge = RuntimeUI.Panel("Badge", row.rect, new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(46f, RowHeight - 12f), tc);
        badge.rectTransform.pivot = new Vector2(0f, 0.5f);
        TextMeshProUGUI tl = RuntimeUI.Text("Tier", badge.transform, TierLabels[Mathf.Clamp(tier - 1, 0, 3)], 20, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, RowHeight - 12f));
        tl.color = new Color(0.08f, 0.08f, 0.1f);
        tl.fontStyle = FontStyles.Bold;

        row.name = RuntimeUI.Text("Name", row.rect, name, 22, new Vector2(0f, 0.5f), new Vector2(66f, 0f), new Vector2(Width - 170f, RowHeight), TextAlignmentOptions.Left);
        row.name.rectTransform.pivot = new Vector2(0f, 0.5f);
        row.name.textWrappingMode = TextWrappingModes.NoWrap;
        row.name.enableAutoSizing = true; // room for a twist tag like RUSH JOB 1:45
        row.name.fontSizeMin = 14f;
        row.name.fontSizeMax = 22f;
        row.name.richText = true;
        row.distance = RuntimeUI.Text("Distance", row.rect, "", 20, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(110f, RowHeight), TextAlignmentOptions.Right);
        row.distance.rectTransform.pivot = new Vector2(1f, 0.5f);
        row.distance.color = new Color(0.8f, 0.83f, 0.88f);

        // Flash when it appears
        row.flash = RuntimeUI.Panel("Flash", row.rect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Width, RowHeight), tc);
        row.flash.raycastTarget = false;
        row.rect.anchoredPosition = new Vector2(-Width - 40f, row.y);
        return row;
    }

    // ---------------------------------------------------------------- Motion

    private void Animate()
    {
        float dt = Time.unscaledDeltaTime;
        float k = 1f - Mathf.Exp(-12f * dt);
        int slot = 0;
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            Row r = rows[i];
            if (r.leaving >= 0f)
            {
                r.leaving += dt;
                r.group.alpha = Mathf.Clamp01(1f - r.leaving / 0.35f);
                r.rect.anchoredPosition += new Vector2(-900f * dt, 0f);
                if (r.leaving > 0.4f)
                {
                    Destroy(r.rect.gameObject);
                    rows.RemoveAt(i);
                }
            }
        }

        foreach (Row r in rows)
        {
            if (r.leaving >= 0f)
                continue;
            r.age += dt;
            float targetY = -HeaderHeight - RowGap - slot * (RowHeight + RowGap);
            slot++;
            Vector2 p = r.rect.anchoredPosition;
            r.rect.anchoredPosition = new Vector2(Mathf.Lerp(p.x, 0f, k), Mathf.Lerp(p.y, targetY, k));
            r.flash.color = new Color(r.flash.color.r, r.flash.color.g, r.flash.color.b, Mathf.Clamp01(0.6f - r.age * 1.2f));

            string tagged = r.baseName + CrimeModifier.HudTag(r.crime);
            if (r.name.text != tagged) r.name.text = tagged;
            float d = Distance(r);
            r.distance.text = d == float.MaxValue ? "" : d >= 1000f ? (d / 1000f).ToString("0.0") + " km" : Mathf.RoundToInt(d) + " m";
            if (r.crime != null && PoliceBotCar.IsAssigned(r.crime))
                r.distance.text = "<size=80%><color=#7FB2FF>officer</color></size>  " + r.distance.text;
            r.distance.richText = true;
            // Close by: the name pulses in its tier colour
            bool near = d < 60f;
            Color tc = TierColors[Mathf.Clamp(r.tier - 1, 0, 3)];
            r.name.color = near ? Color.Lerp(Color.white, tc, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f)) : Color.white;
        }
    }
}
