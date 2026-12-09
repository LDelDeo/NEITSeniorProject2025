using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Makes a shop list that runs off its panel scrollable (mouse wheel, or drag the bar on the
/// right), without changing how the list lays itself out. The list goes inside a clipping
/// viewport the size of its panel (below the title), and only its height offset changes.
/// Used by <see cref="ScrollbarsEverywhere"/> for the camo shop and car shop lists.
/// </summary>
public class ListScroller : MonoBehaviour
{
    private const float WheelStep = 70f;
    private const float BottomPadding = 12f;

    private RectTransform viewport;
    private RectTransform list;
    private Vector2 basePosition;
    private Scrollbar bar;
    private Canvas canvas;
    private float offset;
    private float maxOffset;
    private bool settingBar;

    /// <summary>The clipping viewport the list now sits in (toggle this to hide the list and its bar).</summary>
    public RectTransform Viewport => viewport;

    /// <summary>Wraps <paramref name="list"/> in a viewport covering <paramref name="panel"/>, minus
    /// <paramref name="topInset"/> (the panel's title) and <paramref name="bottomInset"/>.</summary>
    public static ListScroller Wrap(RectTransform list, RectTransform panel, float topInset, float bottomInset)
    {
        if (list == null || panel == null || list.GetComponentInParent<ListScroller>() != null)
            return null;

        Transform parent = list.parent;
        var go = new GameObject(list.name + " Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        var viewport = (RectTransform)go.transform;
        viewport.SetParent(parent, false);
        viewport.SetSiblingIndex(list.GetSiblingIndex());
        viewport.anchorMin = panel.anchorMin;
        viewport.anchorMax = panel.anchorMax;
        viewport.pivot = panel.pivot;
        viewport.sizeDelta = new Vector2(panel.sizeDelta.x, panel.sizeDelta.y - topInset - bottomInset);
        viewport.anchoredPosition = panel.anchoredPosition + new Vector2(0f, (bottomInset - topInset) * (1f - panel.pivot.y));
        Image catcher = go.GetComponent<Image>();
        catcher.color = new Color(0f, 0f, 0f, 0f); // invisible, but catches the mouse over the list

        list.SetParent(viewport, true); // stays exactly where it was on screen

        ListScroller scroller = go.AddComponent<ListScroller>();
        scroller.viewport = viewport;
        scroller.list = list;
        scroller.basePosition = list.anchoredPosition;
        scroller.canvas = go.GetComponentInParent<Canvas>();
        scroller.BuildBar();
        return scroller;
    }

    private void BuildBar()
    {
        Vector2 mid = new Vector2(0.5f, 0.5f);
        Image track = RuntimeUI.Panel("Scrollbar", viewport, mid, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.12f));
        RectTransform t = track.rectTransform;
        t.anchorMin = new Vector2(1f, 0f);
        t.anchorMax = new Vector2(1f, 1f);
        t.pivot = new Vector2(1f, 0.5f);
        t.sizeDelta = new Vector2(12f, -8f);
        t.anchoredPosition = new Vector2(-4f, 0f);
        RectTransform area = RuntimeUI.Rect("Sliding Area", t, mid, Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(area);
        Image handle = RuntimeUI.Panel("Handle", area, mid, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.6f));
        RuntimeUI.Stretch(handle.rectTransform);
        bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.onValueChanged.AddListener(v =>
        {
            if (!settingBar)
                offset = (1f - v) * maxOffset;
        });
    }

    void LateUpdate()
    {
        if (list == null)
            return;

        // How far the list runs past the bottom of the viewport (in the list's own space, so the
        // current scroll doesn't change the answer)
        float contentBottom = float.MaxValue;
        var corners = new Vector3[4];
        foreach (RectTransform child in list)
        {
            if (!child.gameObject.activeSelf)
                continue;
            child.GetWorldCorners(corners);
            float bottom = list.InverseTransformPoint(corners[0]).y;
            if (bottom < contentBottom)
                contentBottom = bottom;
        }
        viewport.GetWorldCorners(corners);
        float viewBottom = list.InverseTransformPoint(corners[0]).y + offset; // where it is with no scroll
        maxOffset = contentBottom == float.MaxValue ? 0f : Mathf.Max(0f, viewBottom - contentBottom + BottomPadding);

        // Mouse wheel while the pointer is over the list
        Mouse mouse = Mouse.current;
        if (mouse != null && maxOffset > 0f)
        {
            float wheel = mouse.scroll.ReadValue().y;
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (wheel != 0f && RectTransformUtility.RectangleContainsScreenPoint(viewport, mouse.position.ReadValue(), cam))
                offset -= Mathf.Sign(wheel) * WheelStep;
        }
        offset = Mathf.Clamp(offset, 0f, maxOffset);
        list.anchoredPosition = basePosition + new Vector2(0f, offset);

        bool canScroll = maxOffset > 1f;
        if (bar.gameObject.activeSelf != canScroll)
            bar.gameObject.SetActive(canScroll);
        if (canScroll)
        {
            float view = viewport.rect.height;
            settingBar = true;
            bar.size = Mathf.Clamp(view / (view + maxOffset), 0.1f, 1f);
            bar.value = 1f - offset / maxOffset;
            settingBar = false;
        }
    }
}
