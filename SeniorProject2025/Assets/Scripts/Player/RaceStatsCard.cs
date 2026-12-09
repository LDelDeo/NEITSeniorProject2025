using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The RACE STATS card in the character customiser: a bar for each stat, and how it compares in
/// green (gain) or red (loss). Shows your race against a human; point at another race in the list
/// to see what you'd gain and lose by switching to it.
/// </summary>
public class RaceStatsCard : MonoBehaviour
{
    private const float BarWidth = 220f;
    private static readonly Color Gain = new Color(0.35f, 0.9f, 0.45f);
    private static readonly Color Loss = new Color(0.95f, 0.3f, 0.3f);
    private static readonly Color Same = new Color(1f, 1f, 1f, 0.45f);

    private struct Stat
    {
        public string name;
        public Func<Races.Race, float> value;
        public float max;
    }

    private static readonly Stat[] Stats =
    {
        new Stat { name = "HEALTH", value = Races.HealthMultiplier, max = 1.3f },
        new Stat { name = "SPEED", value = Races.SpeedMultiplier, max = 1.2f },
        new Stat { name = "RELOAD SPEED", value = Races.ReloadMultiplier, max = 1.15f },
        new Stat { name = "BATON DAMAGE", value = Races.BatonMultiplier, max = 1.25f },
        new Stat { name = "CASINO LUCK", value = r => Races.HasCasinoLuck(r) ? 1.15f : 1f, max = 1.15f },
    };

    private TextMeshProUGUI title, subtitle;
    private readonly Image[] fills = new Image[Stats.Length];
    private readonly TextMeshProUGUI[] deltas = new TextMeshProUGUI[Stats.Length];
    private Races.Race? hovered;

    public static RaceStatsCard Build(Transform parent, Vector2 pos, Vector2 size)
    {
        Image bg = RuntimeUI.Panel("RaceStats", parent, new Vector2(0.5f, 0.5f), pos, size, new Color(0f, 0f, 0f, 0.35f));
        RaceStatsCard card = bg.gameObject.AddComponent<RaceStatsCard>();
        Transform p = bg.transform;

        Image head = RuntimeUI.Panel("Header", p, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(size.x, 48f), RuntimeUI.PanelColor);
        Image stripe = RuntimeUI.Panel("Stripe", head.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 48f), MultiplayerUIStyle.Current.accentColor);
        stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
        RuntimeUI.Text("Heading", head.transform, "RACE STATS  <size=60%><color=#AAAAAA>CO-OP ONLY</color></size>", 26, new Vector2(0f, 0.5f), new Vector2(size.x * 0.5f + 10f, 0f), new Vector2(size.x - 40f, 48f), TextAlignmentOptions.Left);

        card.title = RuntimeUI.Text("Race", p, "", 40, new Vector2(0.5f, 1f), new Vector2(0f, -86f), new Vector2(size.x - 40f, 50f));
        card.subtitle = RuntimeUI.Text("Compare", p, "", 20, new Vector2(0.5f, 1f), new Vector2(0f, -122f), new Vector2(size.x - 40f, 30f));
        card.subtitle.color = new Color(1f, 1f, 1f, 0.6f);
        card.subtitle.richText = true;

        for (int i = 0; i < Stats.Length; i++)
        {
            float y = -176f - i * 68f;
            TextMeshProUGUI label = RuntimeUI.Text("Label", p, Stats[i].name, 20, new Vector2(0f, 1f), new Vector2(20f, y), new Vector2(240f, 28f), TextAlignmentOptions.Left);
            label.rectTransform.pivot = new Vector2(0f, 0.5f);
            label.color = new Color(0.8f, 0.83f, 0.88f);

            Image back = RuntimeUI.Panel("BarBack", p, new Vector2(0f, 1f), new Vector2(20f, y - 26f), new Vector2(BarWidth, 12f), new Color(1f, 1f, 1f, 0.12f));
            back.rectTransform.pivot = new Vector2(0f, 0.5f);
            card.fills[i] = RuntimeUI.Panel("Fill", back.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 12f), Color.white);
            card.fills[i].rectTransform.pivot = new Vector2(0f, 0.5f);

            card.deltas[i] = RuntimeUI.Text("Delta", p, "", 24, new Vector2(1f, 1f), new Vector2(-20f, y - 14f), new Vector2(150f, 32f), TextAlignmentOptions.Right);
            card.deltas[i].rectTransform.pivot = new Vector2(1f, 0.5f);
            card.deltas[i].fontStyle = FontStyles.Bold;
        }
        return card;
    }

    /// <summary>Point at a race row: compare it with your race. Null: back to your race.</summary>
    public void Hover(Races.Race? race) => hovered = race;

    private void Update()
    {
        Races.Race mine = Races.Current;
        Races.Race shown = hovered ?? mine;
        // Your race: against a human. Another race: against yours (what you'd gain or lose)
        Races.Race baseline = hovered.HasValue && hovered.Value != mine ? mine : Races.Race.Human;

        title.text = Races.Names[(int)shown].ToUpper();
        subtitle.text = shown == baseline ? "The baseline: no strengths, no weaknesses"
            : "<color=#FFFFFF>vs " + Races.Names[(int)baseline] + (baseline == mine && hovered.HasValue ? " (yours)" : "") + "</color>";

        float k = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
        for (int i = 0; i < Stats.Length; i++)
        {
            float v = Stats[i].value(shown), b = Stats[i].value(baseline);
            float target = BarWidth * Mathf.Clamp01(v / Stats[i].max);
            RectTransform fr = fills[i].rectTransform;
            fr.sizeDelta = new Vector2(Mathf.Lerp(fr.sizeDelta.x, target, k), 12f);

            float d = v - b;
            if (Stats[i].name == "CASINO LUCK")
                deltas[i].text = d > 0.001f ? "BETTER" : d < -0.001f ? "WORSE" : "-";
            else
                deltas[i].text = Mathf.Abs(d) < 0.001f ? "-" : (d > 0 ? "+" : "") + Mathf.RoundToInt(d / b * 100f) + "%";
            Color c = d > 0.001f ? Gain : d < -0.001f ? Loss : Same;
            deltas[i].color = c;
            fills[i].color = d > 0.001f ? Gain : d < -0.001f ? Loss : new Color(0.85f, 0.88f, 0.92f);
        }
    }
}

/// <summary>Tells the stats card when the pointer is over a race row.</summary>
public class RaceRowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public RaceStatsCard card;
    public Races.Race race;

    public void OnPointerEnter(PointerEventData e) { if (card != null) card.Hover(race); }
    public void OnPointerExit(PointerEventData e) { if (card != null) card.Hover(null); }
    private void OnDisable() { if (card != null) card.Hover(null); }
}
