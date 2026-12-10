using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Small helpers for building uGUI from code, so the multiplayer menu, toasts and nameplates
/// don't need hand-wired scene objects. Buttons and fonts come from <see cref="MultiplayerUIStyle"/>,
/// which points at the same sprites and fonts the main menu uses.
/// </summary>
public static class RuntimeUI
{
    public static Color PanelColor => MultiplayerUIStyle.Current.panelColor;
    public static readonly Color FieldColor = new Color(1f, 1f, 1f, 0.1f);

    private static Sprite whiteSprite;

    /// <summary>A plain white sprite, for coloured rectangles (bars, panels).</summary>
    public static Sprite WhiteSprite
    {
        get
        {
            if (whiteSprite == null)
            {
                Texture2D tex = Texture2D.whiteTexture;
                whiteSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 0.5f), tex.width);
                whiteSprite.name = "RuntimeWhite";
            }
            return whiteSprite;
        }
    }

    public static Canvas CreateOverlayCanvas(string name, int sortingOrder)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    public static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>() != null)
            return;

        GameObject es = new GameObject("EventSystem", typeof(EventSystem));
        es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
    }

    public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static void Stretch(RectTransform rt, float padding = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padding, padding);
        rt.offsetMax = new Vector2(-padding, -padding);
    }

    public static Image Panel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
    {
        RectTransform rt = Rect(name, parent, anchor, pos, size);
        Image img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        return img;
    }

    public static TextMeshProUGUI Text(string name, Transform parent, string text, float fontSize, Vector2 anchor, Vector2 pos, Vector2 size,
        TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        RectTransform rt = Rect(name, parent, anchor, pos, size);
        TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = MultiplayerUIStyle.Current.mainFont;
        if (font != null)
            tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = Color.white;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        return tmp;
    }

    public static Button Button(string name, Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size,
        UnityEngine.Events.UnityAction onClick)
    {
        MultiplayerUIStyle style = MultiplayerUIStyle.Current;
        Image img = Panel(name, parent, anchor, pos, size, style.buttonColor);
        Button button = img.gameObject.AddComponent<Button>();

        if (style.buttonSprite != null)
        {
            // Same look as the main menu buttons: the button sprite, swapped on hover
            img.sprite = style.buttonSprite;
            img.type = Image.Type.Simple;
            button.transition = Selectable.Transition.SpriteSwap;
            SpriteState states = button.spriteState;
            states.highlightedSprite = style.buttonHighlightSprite;
            states.selectedSprite = style.buttonHighlightSprite;
            button.spriteState = states;
        }
        else
        {
            img.color = Color.white;
            ColorBlock colors = button.colors;
            colors.normalColor = style.buttonColor;
            colors.highlightedColor = Color.Lerp(style.buttonColor, Color.white, 0.25f);
            colors.selectedColor = style.buttonColor;
            colors.pressedColor = style.buttonColor * 0.8f;
            button.colors = colors;
        }

        if (onClick != null)
            button.onClick.AddListener(onClick);

        TextMeshProUGUI text = Text("Label", img.transform, label, 40, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        Stretch(text.rectTransform);
        text.color = style.buttonTextColor;

        // The HUD look (dark row, coloured stripe on the left) instead of the old red splatter sprite,
        // so code-built buttons in the game match the HUD and the main menu
        if (style.buttonSprite != null)
        {
            HudButtonLook.Apply(button, style.accentColor);
            // The splatter sprite hid how big the label was; on a plain row it should sit inside with room to spare
            text.fontSizeMax = Mathf.Min(text.fontSizeMax, Mathf.Max(18f, size.y * 0.42f));
            text.fontSize = text.fontSizeMax;
            text.fontSizeMin = Mathf.Min(text.fontSizeMin, text.fontSizeMax * 0.5f);
            text.margin = new Vector4(Mathf.Min(16f, size.x * 0.15f), 0f, Mathf.Min(10f, size.x * 0.1f), 0f);
        }
        return button;
    }

    /// <summary>A thin draggable scroll bar down the right edge of a scrolling list.</summary>
    public static Scrollbar AddScrollbar(ScrollRect scroll, float width = 12f)
    {
        RectTransform host = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
        Vector2 mid = new Vector2(0.5f, 0.5f);
        Image track = Panel("Scrollbar", host, mid, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.12f));
        RectTransform trackRect = track.rectTransform;
        trackRect.anchorMin = new Vector2(1f, 0f);
        trackRect.anchorMax = new Vector2(1f, 1f);
        trackRect.pivot = new Vector2(1f, 0.5f);
        trackRect.sizeDelta = new Vector2(width, -8f);
        trackRect.anchoredPosition = new Vector2(-4f, 0f);
        track.raycastTarget = true;

        RectTransform area = Rect("Sliding Area", trackRect, mid, Vector2.zero, Vector2.zero);
        Stretch(area);
        Image handle = Panel("Handle", area, mid, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.6f));
        Stretch(handle.rectTransform);

        Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide; // only when it can scroll
        return bar;
    }

    public static TMP_InputField InputField(string name, Transform parent, string placeholder, Vector2 anchor, Vector2 pos, Vector2 size, int characterLimit)
    {
        Image bg = Panel(name, parent, anchor, pos, size, FieldColor);

        RectTransform area = Rect("Text Area", bg.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        Stretch(area, 10f);
        area.gameObject.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholderText = Text("Placeholder", area, placeholder, 30, new Vector2(0.5f, 0.5f), Vector2.zero, size, TextAlignmentOptions.Left);
        Stretch(placeholderText.rectTransform);
        placeholderText.color = new Color(1f, 1f, 1f, 0.4f);
        placeholderText.fontStyle = FontStyles.Italic;
        placeholderText.textWrappingMode = TextWrappingModes.NoWrap;

        TextMeshProUGUI text = Text("Text", area, "", 30, new Vector2(0.5f, 0.5f), Vector2.zero, size, TextAlignmentOptions.Left);
        Stretch(text.rectTransform);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = true;

        TMP_InputField field = bg.gameObject.AddComponent<TMP_InputField>();
        field.textViewport = area;
        field.textComponent = text;
        field.placeholder = placeholderText;
        field.characterLimit = characterLimit;
        field.targetGraphic = bg;
        field.pointSize = 30;
        return field;
    }
}
