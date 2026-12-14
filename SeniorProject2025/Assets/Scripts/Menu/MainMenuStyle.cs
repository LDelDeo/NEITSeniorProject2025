using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Gives the main menu the HUD look without touching the scene: when the menu loads, every button
/// that wears the old menu button sprite (the scene's own, and the code-built co-op ones) becomes a
/// dark HUD row with a coloured stripe on the left that grows when you hover it. Buttons keep their
/// place, size, text, sounds and animations, so they still slide in like before.
///
/// Also adds a small "YOUR SAVE" card in the bottom right (the studio logo is in the top right) when there's a game to continue (level,
/// credits, station).
/// </summary>
public class MainMenuStyle : MonoBehaviour
{
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != MultiplayerSession.MenuScene || FindFirstObjectByType<MainMenuStyle>() != null)
            return;
        new GameObject("MainMenuStyle").AddComponent<MainMenuStyle>();
    }

    // The menu always has a free mouse. Players dropped back here when a room closed came in with it still
    // locked and hidden (the city's first-person controls, or an overlay closing on the way out, caught it
    // after the menu loaded), so they couldn't click anything
    private void Update()
    {
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private IEnumerator Start()
    {
        // Let the co-op menu build its buttons first, then style everything in one go
        yield return null;
        yield return null;
        RestyleButtons();
        BuildSaveCard();
        Menu menu = FindFirstObjectByType<Menu>(FindObjectsInactive.Include);
        if (menu != null && menu.credits != null && menu.credits.GetComponent<CreditsRows>() == null)
            menu.credits.AddComponent<CreditsRows>();
    }

    private static void RestyleButtons()
    {
        MultiplayerUIStyle style = MultiplayerUIStyle.Current;
        Color accent = style.accentColor;
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Image img = b.targetGraphic as Image;
            if (img == null || img.sprite == null)
                continue;
            bool menuButton = img.sprite == style.buttonSprite || img.sprite == style.buttonHighlightSprite;
            if (!menuButton || b.GetComponent<HudButtonLook>() != null)
                continue;
            HudButtonLook.Apply(b, accent);
        }
    }

    private void BuildSaveCard()
    {
        bool hasSave = GameSave.HasKey("XP") && (GameSave.GetInt("XP", 0) > 0 || GameSave.GetInt("Level", 1) > 1);
        if (!hasSave)
            return;

        Canvas canvas = RuntimeUI.CreateOverlayCanvas("SaveCardCanvas", 40);
        canvas.transform.SetParent(transform, false);
        Image card = RuntimeUI.Panel("SaveCard", canvas.transform, new Vector2(1f, 0f), new Vector2(-230f, 90f), new Vector2(400f, 120f), RuntimeUI.PanelColor);
        card.raycastTarget = false;
        RuntimeUI.Panel("Stripe", card.transform, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 120f), Gold).raycastTarget = false;

        TextMeshProUGUI head = RuntimeUI.Text("Head", card.transform, "YOUR SAVE", 18, new Vector2(0f, 1f), new Vector2(200f, -22f), new Vector2(360f, 26f), TextAlignmentOptions.Left);
        head.color = new Color(1f, 1f, 1f, 0.5f);
        TextMeshProUGUI level = RuntimeUI.Text("Level", card.transform, "LEVEL " + GameSave.GetInt("Level", 1), 34, new Vector2(0f, 1f), new Vector2(200f, -56f), new Vector2(360f, 42f), TextAlignmentOptions.Left);
        level.fontStyle = FontStyles.Bold;
        TextMeshProUGUI credits = RuntimeUI.Text("Credits", card.transform, "$" + GameSave.GetInt("Credits", 0).ToString("N0"), 28, new Vector2(1f, 1f), new Vector2(-110f, -56f), new Vector2(200f, 42f), TextAlignmentOptions.Right);
        credits.color = Gold;
        int station = Station.Level;
        TextMeshProUGUI stationText = RuntimeUI.Text("Station", card.transform,
            Station.Names[Mathf.Clamp(station, 1, Station.Names.Length - 1)].ToUpperInvariant(), 18,
            new Vector2(0f, 1f), new Vector2(200f, -94f), new Vector2(360f, 26f), TextAlignmentOptions.Left);
        stationText.color = new Color(1f, 1f, 1f, 0.7f);
        TextMeshProUGUI complete = RuntimeUI.Text("Completion", card.transform, Completion.Percent() + "% COMPLETE", 18,
            new Vector2(1f, 1f), new Vector2(-110f, -94f), new Vector2(200f, 26f), TextAlignmentOptions.Right);
        complete.color = Gold;

        CanvasGroup g = canvas.gameObject.AddComponent<CanvasGroup>();
        StartCoroutine(FadeIn(g, (RectTransform)card.transform));
    }

    private static IEnumerator FadeIn(CanvasGroup g, RectTransform card)
    {
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / 0.4f;
            float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);
            g.alpha = e;
            card.anchoredPosition = new Vector2(-230f + 40f * (1f - e), 90f);
            yield return null;
        }
    }
}

/// <summary>A menu button in the HUD look: dark row, colour stripe on the left that widens on hover.</summary>
public class HudButtonLook : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler,
    UnityEngine.EventSystems.ISelectHandler, UnityEngine.EventSystems.IDeselectHandler
{
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.9f);
    private static readonly Color RowHover = new Color(0.12f, 0.16f, 0.25f, 0.96f);

    private RectTransform stripe;
    private bool hot;
    private float width = 6f;

    public static void Apply(Button b, Color accent)
    {
        Image img = (Image)b.targetGraphic;
        img.sprite = null;
        img.type = Image.Type.Simple;
        img.color = Color.white;
        b.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = RowColor;
        colors.highlightedColor = RowHover;
        colors.selectedColor = RowHover;
        colors.pressedColor = new Color(0.18f, 0.22f, 0.32f, 1f);
        colors.disabledColor = new Color(0.05f, 0.07f, 0.12f, 0.45f);
        colors.fadeDuration = 0.08f;
        b.colors = colors;

        HudButtonLook look = b.gameObject.AddComponent<HudButtonLook>();
        Image s = RuntimeUI.Panel("HudStripe", b.transform, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, accent);
        s.raycastTarget = false;
        look.stripe = s.rectTransform;
        look.stripe.anchorMin = new Vector2(0f, 0f);
        look.stripe.anchorMax = new Vector2(0f, 1f);
        look.stripe.pivot = new Vector2(0f, 0.5f);
        look.stripe.anchoredPosition = Vector2.zero;
        look.stripe.sizeDelta = new Vector2(6f, 0f);
        look.stripe.SetAsFirstSibling();

        foreach (TMP_Text t in b.GetComponentsInChildren<TMP_Text>(true))
        {
            t.color = Color.white;
            t.fontStyle |= FontStyles.Bold;
            // Bold is wider: shrink to fit (never grow) instead of spilling out of the button
            if (!t.enableAutoSizing)
            {
                t.fontSizeMax = t.fontSize;
                t.fontSizeMin = t.fontSize * 0.4f;
                t.enableAutoSizing = true;
            }
            t.textWrappingMode = TextWrappingModes.NoWrap;
            FitInside(t.rectTransform, (RectTransform)b.transform);
            // The two display fonts (Crime Syndicate on the menu, PoliceFont on the casino buttons) are big
            // and wide for their size and filled the buttons edge to edge: a size down, and kept off the
            // stripe and the far edge
            if (t.font != null && (t.font.name.ToLowerInvariant().Contains("syndicate") || t.font.name == "PoliceFont"))
            {
                t.fontSizeMax *= 0.8f;
                t.fontSizeMin = Mathf.Min(t.fontSizeMin, t.fontSizeMax * 0.5f);
                t.margin = new Vector4(Mathf.Max(t.margin.x, 18f), t.margin.y, Mathf.Max(t.margin.z, 12f), t.margin.w);
            }
        }
        foreach (Text t in b.GetComponentsInChildren<Text>(true))
            t.color = Color.white;
    }

    // A label wider than its button (the slot machine's RESET BET) shrinks against its own box, which
    // is still too wide: give it the button's box, past the stripe
    private static void FitInside(RectTransform label, RectTransform button)
    {
        if (label.parent != button)
            return;
        Rect l = label.rect, bb = button.rect;
        if (l.width <= bb.width + 1f)
            return;
        label.anchorMin = Vector2.zero;
        label.anchorMax = Vector2.one;
        label.pivot = new Vector2(0.5f, 0.5f);
        label.offsetMin = new Vector2(12f, 0f);
        label.offsetMax = new Vector2(-6f, 0f);
    }

    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => hot = true;
    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => hot = false;
    public void OnSelect(UnityEngine.EventSystems.BaseEventData e) => hot = true;
    public void OnDeselect(UnityEngine.EventSystems.BaseEventData e) => hot = false;

    private void OnDisable()
    {
        hot = false;
        width = 6f;
        if (stripe != null) stripe.sizeDelta = new Vector2(width, 0f);
    }

    private void Update()
    {
        if (stripe == null)
            return;
        width = Mathf.Lerp(width, hot ? 14f : 6f, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
        stripe.sizeDelta = new Vector2(width, 0f);
    }
}
