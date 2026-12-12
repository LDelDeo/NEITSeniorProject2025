using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The "entering district" banner, in the same style as the HUD cards: a dark card under the
/// compass with the district's colour stripe, ENTERING over the name, and its Heat (or that it's not
/// on your beat yet) on the right. Slides down and fades in, holds, then slides up and fades out.
/// Replaces the old animated text (MusicManager calls Show).
/// </summary>
public class DistrictBanner : MonoBehaviour
{
    private const float W = 560f, H = 92f, Top = -70f;
    private const float InTime = 0.35f, HoldTime = 2.6f, OutTime = 0.4f;
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.88f);
    private static readonly Color Dim = new Color(0.8f, 0.83f, 0.88f, 0.75f);

    private static DistrictBanner instance;

    private CanvasGroup group;
    private RectTransform card, stripe, heatFill;
    private TextMeshProUGUI label, nameText, heatText, heatLabel;
    private Image stripeImage, heatFillImage, heatBack;
    private float age = -1f;

    /// <summary>How much of the space under the compass the banner takes right now (0 to 1), so the
    /// city event countdown (PAYDAY ...) can slide down out of its way.</summary>
    public static float Room { get; private set; }

    /// <summary>Where the banner card ends (from the top of the screen, in canvas units).</summary>
    public const float Bottom = Top - H;

    public static void Show(string districtName)
    {
        if (instance == null)
            instance = new GameObject("DistrictBanner").AddComponent<DistrictBanner>();
        instance.Play(districtName);
    }

    private void Build()
    {
        Canvas canvas = RuntimeUI.CreateOverlayCanvas("DistrictBannerCanvas", 16);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        group.alpha = 0f;

        card = RuntimeUI.Rect("Card", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, Top), new Vector2(W, H));
        card.pivot = new Vector2(0.5f, 1f);
        Image bg = RuntimeUI.Panel("Body", card, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, RowColor);
        RuntimeUI.Stretch(bg.rectTransform);
        bg.raycastTarget = false;

        stripeImage = RuntimeUI.Panel("Stripe", card, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(6f, H), Color.white);
        stripe = stripeImage.rectTransform;
        stripe.pivot = new Vector2(0f, 0.5f);

        label = RuntimeUI.Text("Label", card, "ENTERING", 16, new Vector2(0f, 1f), new Vector2(26f, -22f), new Vector2(300f, 22f), TextAlignmentOptions.Left);
        label.rectTransform.pivot = new Vector2(0f, 0.5f);
        label.color = Dim;
        label.characterSpacing = 8f;
        nameText = RuntimeUI.Text("Name", card, "", 40, new Vector2(0f, 0f), new Vector2(26f, 32f), new Vector2(320f, 50f), TextAlignmentOptions.Left);
        nameText.rectTransform.pivot = new Vector2(0f, 0.5f);
        nameText.fontStyle = FontStyles.Bold;
        nameText.textWrappingMode = TextWrappingModes.NoWrap;

        heatLabel = RuntimeUI.Text("HeatLabel", card, "HEAT", 16, new Vector2(1f, 1f), new Vector2(-22f, -22f), new Vector2(180f, 22f), TextAlignmentOptions.Right);
        heatLabel.rectTransform.pivot = new Vector2(1f, 0.5f);
        heatLabel.color = Dim;
        heatLabel.characterSpacing = 8f;
        heatText = RuntimeUI.Text("Heat", card, "", 30, new Vector2(1f, 0f), new Vector2(-22f, 40f), new Vector2(200f, 36f), TextAlignmentOptions.Right);
        heatText.rectTransform.pivot = new Vector2(1f, 0.5f);
        heatText.fontStyle = FontStyles.Bold;
        heatBack = RuntimeUI.Panel("HeatBack", card, new Vector2(1f, 0f), new Vector2(-22f, 16f), new Vector2(160f, 6f), new Color(1f, 1f, 1f, 0.12f));
        heatBack.rectTransform.pivot = new Vector2(1f, 0.5f);
        heatFillImage = RuntimeUI.Panel("HeatFill", card, new Vector2(1f, 0f), new Vector2(-182f, 16f), new Vector2(0f, 6f), Color.white);
        heatFill = heatFillImage.rectTransform;
        heatFill.pivot = new Vector2(0f, 0.5f);
    }

    private void Play(string districtName)
    {
        if (group == null) Build();
        int d = System.Array.IndexOf(Districts.Names, districtName);
        Color col = d >= 0 ? Districts.Colors[d] : MultiplayerUIStyle.Current.accentColor;
        stripeImage.color = col;
        nameText.text = districtName.ToUpperInvariant();
        nameText.color = Color.white;

        bool district = d >= 0;
        bool open = district && Districts.IsUnlocked(d);
        float heat = district ? Districts.Heat(d) : 0f;
        heatLabel.gameObject.SetActive(district);
        heatBack.gameObject.SetActive(open);
        heatFill.gameObject.SetActive(open);
        if (!district)
            heatText.text = "";
        else if (!open)
        {
            heatText.text = "NOT ON YOUR BEAT";
            heatText.fontSize = 18;
            heatText.color = Dim;
            heatLabel.text = "LOCKED";
        }
        else if (Districts.IsCleanedUp(d))
        {
            heatText.text = "CLEANED UP";
            heatText.fontSize = 22;
            heatText.color = new Color(0.45f, 0.95f, 0.55f);
            heatLabel.text = "HEAT";
        }
        else
        {
            Color hc = StationScreen.HeatColor(heat);
            heatText.text = heat.ToString("0");
            heatText.fontSize = 30;
            heatText.color = hc;
            heatLabel.text = "HEAT";
            heatFillImage.color = hc;
        }
        heatFill.sizeDelta = new Vector2(0f, 6f);
        targetFill = open ? 160f * Mathf.Clamp01(heat / 100f) : 0f;
        age = 0f;
    }

    private float targetFill;

    private void Update()
    {
        if (age < 0f) return;
        age += Time.unscaledDeltaTime;

        float alpha, y;
        if (age < InTime)
        {
            float k = Ease(age / InTime);
            alpha = k;
            y = Mathf.Lerp(24f, 0f, k);
        }
        else if (age < InTime + HoldTime)
        {
            alpha = 1f;
            y = 0f;
        }
        else if (age < InTime + HoldTime + OutTime)
        {
            float k = Ease((age - InTime - HoldTime) / OutTime);
            alpha = 1f - k;
            y = Mathf.Lerp(0f, 18f, k);
        }
        else
        {
            group.alpha = 0f;
            age = -1f;
            Room = 0f;
            return;
        }

        // Hidden behind menus and the big map like the rest of the HUD
        bool hidden = PauseMenu.IsPausedNow || (LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen) || CrimeStoppedCard.AnyOpen;
        group.alpha = hidden ? 0f : alpha;
        Room = hidden ? 0f : alpha;
        card.anchoredPosition = new Vector2(0f, Top + y);

        // The stripe grows to full height, the name eases in from the left, the Heat bar fills
        float s = Ease(Mathf.Clamp01(age / 0.45f));
        stripe.sizeDelta = new Vector2(6f, H * s);
        nameText.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(10f, 26f, s), 32f);
        float f = Ease(Mathf.Clamp01((age - 0.25f) / 0.6f));
        heatFill.sizeDelta = new Vector2(targetFill * f, 6f);
    }

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - Mathf.Pow(1f - t, 3f);
    }
}
