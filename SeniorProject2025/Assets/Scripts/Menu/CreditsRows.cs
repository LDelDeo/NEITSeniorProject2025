using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The credits screen: each "Name - Role" line of the old credits text becomes its own row (name,
/// role under it, on a see-through dark panel with a colour stripe), spaced out and sliding in one
/// after another like the menu buttons. Edit the names in the scene's CreditsText as before.
/// </summary>
public class CreditsRows : MonoBehaviour
{
    // The menu canvas is 800 x 600
    private const float RowWidth = 330f, RowHeight = 54f, RowStep = 68f, TopY = 150f, ColumnX = 150f;
    private const float SlideSeconds = 0.6f, Stagger = 0.12f, SlideFrom = 420f;

    private readonly List<RectTransform> rows = new List<RectTransform>();
    private readonly List<CanvasGroup> groups = new List<CanvasGroup>();
    private RectTransform header;
    private CanvasGroup headerGroup;
    private float shownAt;
    private bool built;

    private void OnEnable()
    {
        if (!built)
            Build();
        shownAt = Time.unscaledTime;
        Animate();
    }

    private void Build()
    {
        built = true;
        TMP_Text source = null;
        foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true))
            if (t.name == "CreditsText") { source = t; break; }
        if (source == null)
            return;
        string[] lines = source.text.Split('\n');
        source.enabled = false; // replaced by the rows below

        MultiplayerUIStyle style = MultiplayerUIStyle.Current;
        Color accent = style.accentColor;
        Vector2 center = new Vector2(0.5f, 0.5f);

        TextMeshProUGUI title = RuntimeUI.Text("CreditsTitle", transform, "CREDITS", 34, center, new Vector2(ColumnX, TopY + 62f), new Vector2(RowWidth, 44f));
        if (style.titleFont != null) title.font = style.titleFont;
        title.color = accent;
        header = title.rectTransform;
        headerGroup = title.gameObject.AddComponent<CanvasGroup>();

        int n = 0;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0)
                continue;
            int dash = line.IndexOf(" - ");
            string name = dash >= 0 ? line.Substring(0, dash).Trim() : line;
            string role = dash >= 0 ? line.Substring(dash + 3).Trim() : "";

            Image row = RuntimeUI.Panel("CreditRow" + n, transform, center, new Vector2(ColumnX, TopY - n * RowStep), new Vector2(RowWidth, RowHeight), new Color(0f, 0f, 0f, 0.45f));
            row.raycastTarget = false;
            Image stripe = RuntimeUI.Panel("Stripe", row.transform, new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(4f, RowHeight), accent);
            stripe.raycastTarget = false;
            TextMeshProUGUI nameText = RuntimeUI.Text("Name", row.transform, name.ToUpperInvariant(), 20, new Vector2(0f, 0.5f),
                new Vector2(RowWidth * 0.5f + 8f, role.Length > 0 ? 9f : 0f), new Vector2(RowWidth - 32f, 26f), TextAlignmentOptions.Left);
            nameText.fontStyle = FontStyles.Bold;
            nameText.raycastTarget = false;
            if (role.Length > 0)
            {
                TextMeshProUGUI roleText = RuntimeUI.Text("Role", row.transform, role, 14, new Vector2(0f, 0.5f),
                    new Vector2(RowWidth * 0.5f + 8f, -12f), new Vector2(RowWidth - 32f, 20f), TextAlignmentOptions.Left);
                roleText.color = new Color(1f, 1f, 1f, 0.7f);
                roleText.raycastTarget = false;
            }
            rows.Add(row.rectTransform);
            groups.Add(row.gameObject.AddComponent<CanvasGroup>());
            n++;
        }
    }

    private void Update() => Animate();

    private void Animate()
    {
        float age = Time.unscaledTime - shownAt;
        if (header != null)
            Slide(header, headerGroup, age, TopY + 62f);
        for (int i = 0; i < rows.Count; i++)
            Slide(rows[i], groups[i], age - (i + 1) * Stagger, TopY - i * RowStep);
    }

    private static void Slide(RectTransform r, CanvasGroup g, float age, float y)
    {
        float t = Mathf.Clamp01(age / SlideSeconds);
        float e = 1f - Mathf.Pow(1f - t, 3f);
        r.anchoredPosition = new Vector2(ColumnX + SlideFrom * (1f - e), y);
        g.alpha = e;
    }
}
