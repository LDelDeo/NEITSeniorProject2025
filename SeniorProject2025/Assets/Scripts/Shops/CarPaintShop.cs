using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Paint shop in the garage: a "Paint" button opens a panel of solid colours and wraps (the gun
/// camos, animated ones included). Clicking one previews it on your selected car; "Buy" paints it
/// for <see cref="CarPaint.Price"/> credits. Built in code so the garage scene didn't need editing.
/// </summary>
public class CarPaintShop : MonoBehaviour
{
    private CarShopUI shop;
    private GameObject panel;
    private TextMeshProUGUI title;
    private TextMeshProUGUI status;
    private Button buyButton;

    private string carName;
    private string previewPaint;

    public static CarPaintShop Create(CarShopUI shop)
    {
        RuntimeUI.EnsureEventSystem();
        Canvas canvas = RuntimeUI.CreateOverlayCanvas("CarPaintShop", 50);
        CarPaintShop paintShop = canvas.gameObject.AddComponent<CarPaintShop>();
        paintShop.shop = shop;
        paintShop.Build(canvas.transform);
        return paintShop;
    }

    private void Build(Transform root)
    {
        Vector2 bottom = new Vector2(0.5f, 0f);
        RuntimeUI.Button("PaintButton", root, "Paint", bottom, new Vector2(0f, 60f), new Vector2(260f, 70f), Open);

        panel = RuntimeUI.Panel("PaintPanel", root, bottom, new Vector2(0f, 330f), new Vector2(1180f, 420f), RuntimeUI.PanelColor).gameObject;
        Transform p = panel.transform;
        Vector2 top = new Vector2(0.5f, 1f);

        title = RuntimeUI.Text("Title", p, "Paint", 40, top, new Vector2(0f, -35f), new Vector2(1100f, 50f));
        status = RuntimeUI.Text("Status", p, "", 26, top, new Vector2(0f, -75f), new Vector2(1100f, 34f));

        // Solid colours: two rows of swatches
        const float swatch = 56f, gap = 10f;
        int perRow = 10;
        for (int i = 0; i < CarPaint.SolidColors.Length; i++)
        {
            CarPaint.NamedColor c = CarPaint.SolidColors[i];
            int row = i / perRow, col = i % perRow;
            float x = (col - (perRow - 1) * 0.5f) * (swatch + gap);
            float y = -125f - row * (swatch + gap);
            Image img = RuntimeUI.Panel("Color " + c.name, p, top, new Vector2(x, y), new Vector2(swatch, swatch), c.color);
            Button b = img.gameObject.AddComponent<Button>();
            string paint = CarPaint.SolidPaint(c.color);
            b.onClick.AddListener(() => Preview(paint, c.name));
        }

        // Wraps: named buttons
        Material[] wraps = CarPaintCatalog.Current.wraps ?? new Material[0];
        int wrapsPerRow = 5;
        for (int i = 0; i < wraps.Length; i++)
        {
            Material m = wraps[i];
            if (m == null)
                continue;
            int row = i / wrapsPerRow, col = i % wrapsPerRow;
            float x = (col - (wrapsPerRow - 1) * 0.5f) * 215f;
            float y = -265f - row * 52f;
            Button b = RuntimeUI.Button("Wrap " + m.name, p, m.name, top, new Vector2(x, y), new Vector2(205f, 44f), null);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
            string paint = CarPaint.WrapPaint(m);
            string label = m.name + " wrap";
            b.onClick.AddListener(() => Preview(paint, label));
        }

        Vector2 bottomOfPanel = new Vector2(0.5f, 0f);
        buyButton = RuntimeUI.Button("Buy", p, "Buy  " + CarPaint.Price, bottomOfPanel, new Vector2(-150f, 45f), new Vector2(260f, 60f), Buy);
        RuntimeUI.Button("Close", p, "Close", bottomOfPanel, new Vector2(150f, 45f), new Vector2(260f, 60f), Close);

        panel.SetActive(false);
    }

    private void Open()
    {
        carName = shop.ShowSelectedCar();
        previewPaint = null;
        title.text = "Paint: " + carName + "  (" + CarPaint.Price + " credits)";
        status.text = "Pick a colour or wrap to preview it";
        panel.SetActive(true);
        RefreshBuy();
    }

    private void Close()
    {
        panel.SetActive(false);
        // Put the car's real paint back if a preview wasn't bought
        if (shop.CurrentDisplayCar != null)
            CarPaint.ApplySaved(shop.CurrentDisplayCar, carName);
        previewPaint = null;
    }

    private void Preview(string paint, string label)
    {
        // Hovering the car list can swap the car on the stand; make sure it's the one being painted
        carName = shop.ShowSelectedCar();
        previewPaint = paint;
        CarPaint.Apply(shop.CurrentDisplayCar, paint);
        status.text = paint == CarPaint.GetPaint(carName) ? label + " (already on this car)" : "Preview: " + label;
        RefreshBuy();
    }

    private void Buy()
    {
        if (string.IsNullOrEmpty(previewPaint) || previewPaint == CarPaint.GetPaint(carName))
            return;
        PlayerData data = shop.Data;
        if (data == null || data.credits < CarPaint.Price)
        {
            status.text = "Not enough credits";
            return;
        }

        data.SpendCredits(CarPaint.Price);
        CarPaint.SavePaint(carName, previewPaint);
        CarPaint.Apply(shop.CurrentDisplayCar, previewPaint);
        status.text = "Painted!  -" + CarPaint.Price;
        RefreshBuy();
    }

    private void RefreshBuy()
    {
        PlayerData data = shop.Data;
        bool canBuy = !string.IsNullOrEmpty(previewPaint) && previewPaint != CarPaint.GetPaint(carName)
                      && data != null && data.credits >= CarPaint.Price;
        buyButton.interactable = canBuy;
    }
}
