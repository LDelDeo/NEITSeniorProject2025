using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections.Generic;
using System.Linq;

public class CarShopUI : MonoBehaviour
{
    public enum CarRequirementType
    {
        None,
        PlayBlackjack,
        CompleteTier1Crimes,
        DefeatRangedOrcs,  
        DriveDistance
    }

    [Header("Car Settings")]
    public GameObject[] purchaseableCars;
    public GameObject carItemPrefab;
    public Transform carListContainer;
    public int[] carPrices;
    public CarRequirementType[] carRequirements;

    [Header("Default Car Settings")]
    public int defaultCarIndex = 0;

    [Header("UI Elements")]
    public TMP_Text creditsAMT;

    [Header("Script Grabs")]
    public PlayerData playerData;

    [Header("Display Settings")]
    public Transform displayAnchor;

    private GameObject currentDisplayCar;

    [Header("Purchase Animation")]
    public TMP_Text purchaseText;
    public Animator purchaseAnim;

    // Unlock goals for the special cars
    private const int BlackjackHandsRequired = 100;
    private const int Tier1CrimesRequired = 25;
    private const int RangedOrcsRequired = 10;
    private const float DriveDistanceRequired = 5000f;

    private static readonly Color CarColor = new Color(0.30f, 0.62f, 1f);
    private static readonly Color PaintColor = new Color(1f, 0.45f, 0.75f);

    private TechShop shop;
    private GameObject displayedPrefab;

    private static string SelectedCar => GameSave.GetString("SelectedCar", "");

    private void Start()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (purchaseableCars == null || purchaseableCars.Length == 0)
            return;

        // Ensure default car is unlocked
        defaultCarIndex = Mathf.Clamp(defaultCarIndex, 0, purchaseableCars.Length - 1);
        GameSave.SetInt("Car_Purchased_" + purchaseableCars[defaultCarIndex].name, 1);
        if (string.IsNullOrEmpty(SelectedCar))
            GameSave.SetString("SelectedCar", purchaseableCars[0].name);

        // Colours bought under the old "pay to repaint" shop count as owned
        foreach (GameObject car in purchaseableCars)
            if (car != null)
                CarPaint.SetOwned(CarPaint.GetPaint(car.name));

        // The list, buttons and labels are built in code (TechShop); the scene's old canvas is hidden
        TechShop.HideCanvasOf(creditsAMT);
        shop = TechShop.Create(gameObject, "GARAGE", "VEHICLES AND PAINT", CarColor,
            () => playerData.credits, amount => playerData.SpendCredits(amount), ExitGarage,
            () => "DRIVING  " + SelectedCar.Replace('_', ' ').ToUpperInvariant());
        shop.AddTab("CARS", "Your patrol car. Special cars unlock by playing.", CarColor, CarItems());
        shop.AddTab("PAINT", "Colours and wraps for the car you drive. Buy once, use on any car.", PaintColor, PaintItems(),
            () => ShowSelectedCar());
    }

    private List<TechShop.Item> CarItems()
    {
        var items = new List<TechShop.Item>();
        string defaultName = purchaseableCars[defaultCarIndex].name;
        for (int i = 0; i < purchaseableCars.Length; i++)
        {
            GameObject car = purchaseableCars[i];
            if (car == null)
                continue;
            CarRequirementType requirement = carRequirements != null && carRequirements.Length > i ? carRequirements[i] : CarRequirementType.None;
            string carKey = "Car_Purchased_" + car.name;

            items.Add(new TechShop.Item
            {
                name = car.name.Replace('_', ' '),
                caption = car.name == defaultName ? "Standard issue" : requirement != CarRequirementType.None ? "Special unlock" : "Patrol car",
                price = carPrices != null && carPrices.Length > i ? carPrices[i] : 100,
                isOwned = () => car.name == defaultName || GameSave.GetInt(carKey, 0) == 1,
                isEquipped = () => SelectedCar == car.name,
                lockReason = () => LockReason(requirement),
                unlockProgress = requirement == CarRequirementType.None ? (System.Func<float>)null : () => Progress(requirement),
                onBought = () =>
                {
                    GameSave.SetInt(carKey, 1);
                    if (requirement == CarRequirementType.PlayBlackjack)
                        SteamAchievementsManager.Unlock("truck");
                },
                onEquip = () =>
                {
                    GameSave.SetString("SelectedCar", car.name);
                    DisplayCar(car);
                },
                onPreview = () => DisplayCar(car),
            });
        }
        return items;
    }

    private List<TechShop.Item> PaintItems()
    {
        var items = new List<TechShop.Item>();
        items.Add(PaintItem("Factory", "The car's own paint", "", null));
        foreach (CarPaint.NamedColor c in CarPaint.SolidColors)
            items.Add(PaintItem(c.name, "Colour", CarPaint.SolidPaint(c.color), c.color));
        if (CarPaintCatalog.Current != null && CarPaintCatalog.Current.wraps != null)
            foreach (Material m in CarPaintCatalog.Current.wraps)
                if (m != null)
                    items.Add(PaintItem(m.name.Replace('_', ' ') + " Wrap", "Wrap", CarPaint.WrapPaint(m), null));
        return items;
    }

    private TechShop.Item PaintItem(string label, string caption, string paint, Color? swatch)
    {
        return new TechShop.Item
        {
            name = label,
            caption = caption,
            swatch = swatch,
            price = CarPaint.PriceOf(paint),
            isOwned = () => CarPaint.IsOwned(paint),
            isEquipped = () => CarPaint.GetPaint(SelectedCar) == paint,
            onBought = () => CarPaint.SetOwned(paint),
            onEquip = () =>
            {
                string carName = ShowSelectedCar();
                CarPaint.SavePaint(carName, paint);
                CarPaint.Apply(currentDisplayCar, paint);
            },
            onPreview = () => CarPaint.Apply(currentDisplayCar, paint),
        };
    }

    public PlayerData Data => playerData;
    public GameObject CurrentDisplayCar => currentDisplayCar;

    /// <summary>Shows the currently selected car on the stand and returns its name.</summary>
    public string ShowSelectedCar()
    {
        GameObject car = purchaseableCars.FirstOrDefault(c => c != null && c.name == SelectedCar);
        if (car == null && purchaseableCars.Length > 0)
            car = purchaseableCars[0];
        if (car == null)
            return "";
        DisplayCar(car);
        return car.name;
    }

    // What's left to unlock a special car, or null when it can be bought
    private static string LockReason(CarRequirementType requirement)
    {
        switch (requirement)
        {
            case CarRequirementType.PlayBlackjack:
                int hands = GameSave.GetInt("HandsPlayedBJ", 0);
                return hands < BlackjackHandsRequired ? $"Play {BlackjackHandsRequired - hands} more blackjack hands" : null;
            case CarRequirementType.CompleteTier1Crimes:
                int crimes = GameSave.GetInt("Tier1CrimesCompleted", 0);
                return crimes < Tier1CrimesRequired ? $"Stop {Tier1CrimesRequired - crimes} more Tier 1 crimes" : null;
            case CarRequirementType.DefeatRangedOrcs:
                int orcs = GameSave.GetInt("RangedOrcsDefeated", 0);
                return orcs < RangedOrcsRequired ? $"Defeat {RangedOrcsRequired - orcs} more ranged orcs" : null;
            case CarRequirementType.DriveDistance:
                float driven = GameSave.GetFloat("TotalDriveDistance", 0f);
                return driven < DriveDistanceRequired ? $"Drive {Mathf.CeilToInt(DriveDistanceRequired - driven)} more meters" : null;
        }
        return null;
    }

    private static float Progress(CarRequirementType requirement)
    {
        switch (requirement)
        {
            case CarRequirementType.PlayBlackjack: return GameSave.GetInt("HandsPlayedBJ", 0) / (float)BlackjackHandsRequired;
            case CarRequirementType.CompleteTier1Crimes: return GameSave.GetInt("Tier1CrimesCompleted", 0) / (float)Tier1CrimesRequired;
            case CarRequirementType.DefeatRangedOrcs: return GameSave.GetInt("RangedOrcsDefeated", 0) / (float)RangedOrcsRequired;
            case CarRequirementType.DriveDistance: return GameSave.GetFloat("TotalDriveDistance", 0f) / DriveDistanceRequired;
        }
        return 1f;
    }

    private void DisplayCar(GameObject carPrefab)
    {
        // Same car already on the stand: just put its saved paint back
        if (currentDisplayCar != null && displayedPrefab == carPrefab)
        {
            CarPaint.ApplySaved(currentDisplayCar, carPrefab.name);
            return;
        }
        displayedPrefab = carPrefab;
        if (currentDisplayCar != null)
            Destroy(currentDisplayCar);

        currentDisplayCar = Instantiate(carPrefab, displayAnchor.position, displayAnchor.rotation, displayAnchor);
        currentDisplayCar.transform.localPosition = Vector3.zero;
        currentDisplayCar.transform.localRotation = Quaternion.identity;
        CarPaint.ApplySaved(currentDisplayCar, carPrefab.name);
    }

    public void ExitGarage()
    {
        LoadingScreenManager.Load("MainScene");
    }
}
