using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Car colours in the garage, laid out like the camo shop: a "Colors" button next to the title
/// swaps the car list for a list of colours and wraps, made from the same list items as the cars.
/// Each colour is bought once (200 for a plain colour, 500 for a wrap) and can then be selected for
/// any of your cars. Hovering one previews it on the car on the stand. "Factory" puts the car's own
/// paint back. Built in code so the garage scene didn't need editing.
/// </summary>
public class CarPaintShop : MonoBehaviour
{
    private const float ItemWidth = 371f;
    private const float ItemHeight = 56f;
    private const float ItemStep = 62f;
    private const float NameFontSize = 18f;
    private const float ButtonFontSize = 16f;

    private CarShopUI shop;
    private GameObject carList;
    private GameObject paintList;
    private TMP_Text toggleLabel;
    private TextMeshProUGUI status;
    private string carName;
    private bool showingPaint;

    private class PaintItem
    {
        public string paint;
        public int price;
        public TMP_Text priceText;
        public Button purchaseButton;
        public Button selectButton;
        public TMP_Text selectText;
    }

    private readonly List<PaintItem> items = new List<PaintItem>();

    public static CarPaintShop Create(CarShopUI shop)
    {
        RuntimeUI.EnsureEventSystem();
        CarPaintShop paintShop = shop.gameObject.AddComponent<CarPaintShop>();
        paintShop.shop = shop;
        paintShop.Build();
        return paintShop;
    }

    private void Build()
    {
        var listRect = (RectTransform)shop.carListContainer;
        carList = listRect.gameObject;
        Transform canvas = listRect.parent;

        // Colours bought under the old "pay to repaint" shop count as owned
        foreach (GameObject car in shop.purchaseableCars)
            if (car != null)
                CarPaint.SetOwned(CarPaint.GetPaint(car.name));

        // Where the list goes: the car list's panel, below the title
        var panelRect = canvas.Find("Background_One") as RectTransform;
        Vector2 center = panelRect != null ? panelRect.anchoredPosition : new Vector2(-192f, -2f);
        Vector2 size = panelRect != null ? panelRect.sizeDelta : new Vector2(443f, 468f);
        const float titleSpace = 80f, statusSpace = 30f;

        // Scrolling list
        var scroll = new GameObject("PaintList", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        var scrollRect = (RectTransform)scroll.transform;
        scrollRect.SetParent(canvas, false);
        scrollRect.SetSiblingIndex(listRect.GetSiblingIndex());
        scrollRect.anchorMin = scrollRect.anchorMax = new Vector2(0.5f, 0.5f);
        scrollRect.sizeDelta = new Vector2(size.x - 16f, size.y - titleSpace - statusSpace);
        scrollRect.anchoredPosition = center + new Vector2(0f, (statusSpace - titleSpace) * 0.5f);
        scroll.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // catches the scroll wheel

        var content = new GameObject("Content", typeof(RectTransform));
        var contentRect = (RectTransform)content.transform;
        contentRect.SetParent(scrollRect, false);
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;

        ScrollRect sr = scroll.GetComponent<ScrollRect>();
        sr.content = contentRect;
        sr.viewport = scrollRect;
        sr.horizontal = false;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 25f;
        sr.verticalScrollbar = BuildScrollbar(scrollRect);
        sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        int index = 0;
        AddItem(contentRect, index++, "Factory", "", null);
        foreach (CarPaint.NamedColor c in CarPaint.SolidColors)
            AddItem(contentRect, index++, c.name, CarPaint.SolidPaint(c.color), c.color);
        foreach (Material m in CarPaintCatalog.Current.wraps ?? new Material[0])
            if (m != null)
                AddItem(contentRect, index++, m.name + " Wrap", CarPaint.WrapPaint(m), null);
        contentRect.sizeDelta = new Vector2(0f, index * ItemStep + 10f);

        paintList = scroll;
        paintList.SetActive(false);

        status = RuntimeUI.Text("PaintStatus", canvas, "", 16, new Vector2(0.5f, 0.5f),
            center + new Vector2(0f, -size.y * 0.5f + statusSpace * 0.5f + 2f), new Vector2(size.x - 20f, 24f));
        status.gameObject.SetActive(false);

        BuildToggle(canvas, center, size);
    }

    // A thin draggable scroll bar down the right edge of the list (in the gap beside the items)
    private static Scrollbar BuildScrollbar(RectTransform list)
    {
        Vector2 mid = new Vector2(0.5f, 0.5f);
        Image track = RuntimeUI.Panel("Scrollbar", list, mid, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.12f));
        RectTransform trackRect = track.rectTransform;
        trackRect.anchorMin = new Vector2(1f, 0f);
        trackRect.anchorMax = new Vector2(1f, 1f);
        trackRect.pivot = new Vector2(1f, 0.5f);
        trackRect.sizeDelta = new Vector2(12f, -8f);
        trackRect.anchoredPosition = new Vector2(-6f, 0f);
        track.raycastTarget = true;

        RectTransform area = RuntimeUI.Rect("Sliding Area", trackRect, mid, Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(area);
        Image handle = RuntimeUI.Panel("Handle", area, mid, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.6f));
        RuntimeUI.Stretch(handle.rectTransform);

        Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        return bar;
    }

    // A copy of the garage's own Exit button, so it matches
    private void BuildToggle(Transform canvas, Vector2 center, Vector2 size)
    {
        Vector2 pos = new Vector2(center.x + size.x * 0.5f - 35f, center.y + size.y * 0.5f - 37f);
        Transform exit = canvas.Find("ExitBTN");
        Button toggle;
        if (exit != null)
        {
            GameObject copy = Instantiate(exit.gameObject, canvas);
            copy.name = "ColorsToggle";
            var rect = (RectTransform)copy.transform;
            rect.anchoredPosition = pos;
            rect.sizeDelta = new Vector2(130f, rect.sizeDelta.y);
            toggle = copy.GetComponent<Button>();
            toggle.onClick = new Button.ButtonClickedEvent(); // drop Exit's own click
            toggleLabel = copy.GetComponentInChildren<TMP_Text>();
        }
        else
        {
            toggle = RuntimeUI.Button("ColorsToggle", canvas, "", new Vector2(0.5f, 0.5f), pos, new Vector2(130f, 44f), null);
            toggleLabel = toggle.GetComponentInChildren<TMP_Text>();
        }
        toggle.onClick.AddListener(Toggle);
        if (toggleLabel != null)
            toggleLabel.text = "Colors";
    }

    private void AddItem(RectTransform content, int index, string label, string paint, Color? swatch)
    {
        GameObject item = Instantiate(shop.carItemPrefab, content);
        item.name = "Paint " + label;
        var rect = (RectTransform)item.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(ItemWidth, ItemHeight);
        rect.anchoredPosition = new Vector2(0f, -ItemStep * 0.5f - 5f - index * ItemStep);

        TMP_Text nameText = item.transform.Find("CarNameText").GetComponent<TMP_Text>();
        nameText.text = label;
        if (swatch.HasValue)
        {
            var nameRect = (RectTransform)nameText.transform;
            nameRect.anchoredPosition += new Vector2(22f, 0f);
            Image chip = RuntimeUI.Panel("Swatch", item.transform, new Vector2(0.5f, 0.5f),
                new Vector2(-163f, 1f), new Vector2(24f, 24f), swatch.Value);
            chip.raycastTarget = false;
        }

        var entry = new PaintItem
        {
            paint = paint,
            price = CarPaint.PriceOf(paint),
            priceText = item.transform.Find("CarPriceText").GetComponent<TMP_Text>(),
            purchaseButton = item.transform.Find("PurchaseButton").GetComponent<Button>(),
            selectButton = item.transform.Find("SelectButton").GetComponent<Button>(),
        };
        entry.selectText = entry.selectButton.GetComponentInChildren<TMP_Text>();

        // Smaller text than the car list: paint names are longer ("Racing Green Wrap")
        foreach (TMP_Text t in item.GetComponentsInChildren<TMP_Text>(true))
        {
            t.enableAutoSizing = false;
            t.fontSize = Mathf.Min(t.fontSize, t == nameText ? NameFontSize : ButtonFontSize);
        }
        entry.purchaseButton.onClick.AddListener(() => Buy(entry));
        entry.selectButton.onClick.AddListener(() => Select(entry));
        items.Add(entry);

        // Hover to preview on the car, like the camo shop
        if (!item.TryGetComponent(out EventTrigger trigger))
            trigger = item.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => CarPaint.Apply(shop.CurrentDisplayCar, paint));
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => CarPaint.ApplySaved(shop.CurrentDisplayCar, carName));
        trigger.triggers.Add(enter);
        trigger.triggers.Add(exit);
    }

    private void Toggle()
    {
        showingPaint = !showingPaint;
        carList.SetActive(!showingPaint);
        paintList.SetActive(showingPaint);
        status.gameObject.SetActive(showingPaint);
        if (toggleLabel != null)
            toggleLabel.text = showingPaint ? "Cars" : "Colors";

        // Colours go on the selected car: show it on the stand
        carName = shop.ShowSelectedCar();
        status.text = showingPaint ? "Colors for your " + carName : "";
        Refresh();
    }

    private void Buy(PaintItem item)
    {
        PlayerData data = shop.Data;
        if (CarPaint.IsOwned(item.paint) || data == null || data.credits < item.price)
            return;

        data.SpendCredits(item.price);
        CarPaint.SetOwned(item.paint);
        GameSave.Save();
        if (shop.purchaseText != null && shop.purchaseAnim != null)
        {
            shop.purchaseText.text = "- " + item.price;
            shop.purchaseAnim.SetTrigger("BoughtCar");
        }
        Refresh();
    }

    private void Select(PaintItem item)
    {
        if (!CarPaint.IsOwned(item.paint))
            return;
        carName = shop.ShowSelectedCar();
        CarPaint.SavePaint(carName, item.paint);
        CarPaint.Apply(shop.CurrentDisplayCar, item.paint);
        Refresh();
    }

    void Update()
    {
        if (showingPaint)
            Refresh();
    }

    private void Refresh()
    {
        PlayerData data = shop.Data;
        string current = string.IsNullOrEmpty(carName) ? "" : CarPaint.GetPaint(carName);
        foreach (PaintItem item in items)
        {
            bool owned = CarPaint.IsOwned(item.paint);
            bool selected = owned && item.paint == current;

            item.priceText.gameObject.SetActive(!owned);
            if (!owned)
                item.priceText.text = "Price: " + item.price;

            item.purchaseButton.gameObject.SetActive(!owned);
            if (!owned)
            {
                bool canAfford = data != null && data.credits >= item.price;
                item.purchaseButton.interactable = canAfford;
                ColorBlock colors = item.purchaseButton.colors;
                colors.normalColor = canAfford ? Color.green : Color.red;
                colors.highlightedColor = canAfford ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.6f, 0.6f);
                item.purchaseButton.colors = colors;
            }

            item.selectButton.gameObject.SetActive(owned);
            if (owned)
            {
                item.selectButton.interactable = !selected;
                if (item.selectText != null)
                    item.selectText.text = selected ? "Selected" : "Select";
                ColorBlock colors = item.selectButton.colors;
                colors.normalColor = selected ? Color.gray : Color.white;
                colors.highlightedColor = selected ? Color.gray : new Color(0.78f, 0.78f, 0.78f);
                colors.pressedColor = selected ? Color.gray : new Color(0.58f, 0.58f, 0.58f);
                item.selectButton.colors = colors;
            }
        }
    }
}
