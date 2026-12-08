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

    // Cached per list item so Update doesn't search the UI hierarchy every frame
    private class CarItem
    {
        public Button purchaseButton;
        public TMP_Text priceText;
        public int price;
        public CarRequirementType requirement;
    }

    private readonly List<CarItem> carItems = new List<CarItem>();

    private void Start()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        // Ensure default car is unlocked
        if (defaultCarIndex >= 0 && defaultCarIndex < purchaseableCars.Length)
        {
            string defaultCarKey = "Car_Purchased_" + purchaseableCars[defaultCarIndex].name;
            PlayerPrefs.SetInt(defaultCarKey, 1);
        }

        string currentlySelectedCar = PlayerPrefs.GetString("SelectedCar", "");
        if (string.IsNullOrEmpty(currentlySelectedCar))
        {
            currentlySelectedCar = purchaseableCars[0].name;
            PlayerPrefs.SetString("SelectedCar", currentlySelectedCar);
        }

        GameObject defaultCar = purchaseableCars[defaultCarIndex];

        for (int i = 0; i < purchaseableCars.Length; i++)
        {
            GameObject car = purchaseableCars[i];
            int carPrice = carPrices.Length > i ? carPrices[i] : 100;
            CarRequirementType requirement = carRequirements.Length > i ? carRequirements[i] : CarRequirementType.None;

            GameObject item = Instantiate(carItemPrefab, carListContainer);

            TMP_Text carNameText = item.transform.Find("CarNameText").GetComponent<TMP_Text>();
            TMP_Text carPriceText = item.transform.Find("CarPriceText").GetComponent<TMP_Text>();
            Button purchaseButton = item.transform.Find("PurchaseButton").GetComponent<Button>();
            Button selectButton = item.transform.Find("SelectButton").GetComponent<Button>();

            string carKey = "Car_Purchased_" + car.name;
            bool isPurchased = PlayerPrefs.GetInt(carKey, 0) == 1 || car.name == purchaseableCars[defaultCarIndex].name;
            bool isSelected = (currentlySelectedCar == car.name);
            if (isSelected) defaultCar = car;

            carNameText.text = car.name;

            if (isPurchased)
            {
                carPriceText.gameObject.SetActive(false);
                purchaseButton.gameObject.SetActive(false);
            }
            else
            {
                carPriceText.gameObject.SetActive(true);
                bool canUnlock = UpdateRequirementText(carPriceText, requirement, carPrice);

                // Locked cars hide the buy button until the goal is met
                purchaseButton.gameObject.SetActive(canUnlock);
                if (canUnlock)
                {
                    bool canAfford = playerData.credits >= carPrice;
                    purchaseButton.interactable = canAfford;
                    UpdatePurchaseButtonColor(purchaseButton, canAfford);
                }

                carItems.Add(new CarItem
                {
                    purchaseButton = purchaseButton,
                    priceText = carPriceText,
                    price = carPrice,
                    requirement = requirement
                });
            }


            selectButton.gameObject.SetActive(isPurchased);
            selectButton.interactable = isPurchased && !isSelected;
            selectButton.GetComponentInChildren<TMP_Text>().text = isSelected ? "Selected" : "Select";

            if (isSelected)
            {
                var colors = selectButton.colors;
                colors.normalColor = Color.gray;
                colors.highlightedColor = Color.gray;
                colors.pressedColor = Color.gray;
                selectButton.colors = colors;
            }

            GameObject currentCar = car;

            purchaseButton.onClick.AddListener(() =>
            {
                if (!purchaseButton.interactable) return;

                if (playerData.credits >= carPrice)
                {
                    playerData.SpendCredits(carPrice);
                    PlayerPrefs.SetInt(carKey, 1);
                    purchaseButton.gameObject.SetActive(false);
                    carPriceText.gameObject.SetActive(false);
                    selectButton.gameObject.SetActive(true);
                    selectButton.interactable = true;
                    UpdatePurchaseButtonColor(purchaseButton, false);

                    purchaseText.text = "- " + carPrice;
                    purchaseAnim.SetTrigger("BoughtCar");

                    if (requirement == CarRequirementType.PlayBlackjack)
                        SteamAchievementsManager.Unlock("truck");
                }
            });

            selectButton.onClick.AddListener(() =>
            {
                PlayerPrefs.SetString("SelectedCar", currentCar.name);

                RefreshSelectButtons();
                DisplayCar(currentCar);
            });

            // TryGetComponent instead of ?? because Unity objects don't work with ??
            if (!item.TryGetComponent(out EventTrigger trigger))
                trigger = item.AddComponent<EventTrigger>();

            EventTrigger.Entry entryEnter = new EventTrigger.Entry
            {
                eventID = EventTriggerType.PointerEnter
            };
            entryEnter.callback.AddListener((data) => { DisplayCar(currentCar); });

            EventTrigger.Entry entryExit = new EventTrigger.Entry
            {
                eventID = EventTriggerType.PointerExit
            };
            entryExit.callback.AddListener((data) =>
            {
                string selectedName = PlayerPrefs.GetString("SelectedCar", "");
                GameObject fallback = purchaseableCars.FirstOrDefault(c => c.name == selectedName);
                if (fallback != null) DisplayCar(fallback);
            });

            trigger.triggers.Add(entryEnter);
            trigger.triggers.Add(entryExit);
        }

        DisplayCar(defaultCar);

        // Paint shop (built in code, under the car list)
        CarPaintShop.Create(this);
    }

    public PlayerData Data => playerData;
    public GameObject CurrentDisplayCar => currentDisplayCar;

    /// <summary>Shows the currently selected car on the stand and returns its name.</summary>
    public string ShowSelectedCar()
    {
        string selectedName = PlayerPrefs.GetString("SelectedCar", "");
        GameObject car = purchaseableCars.FirstOrDefault(c => c.name == selectedName);
        if (car == null && purchaseableCars.Length > 0)
            car = purchaseableCars[0];
        if (car == null)
            return "";
        DisplayCar(car);
        return car.name;
    }

    private void Update()
    {
        creditsAMT.text = playerData.credits.ToString();

        foreach (CarItem item in carItems)
        {
            // Hidden once bought
            if (item.purchaseButton == null || !item.purchaseButton.gameObject.activeSelf)
                continue;

            bool canUnlock = UpdateRequirementText(item.priceText, item.requirement, item.price);
            bool canBuy = canUnlock && playerData.credits >= item.price;
            item.purchaseButton.interactable = canBuy;
            UpdatePurchaseButtonColor(item.purchaseButton, canBuy);
        }
    }

    // Shows either the price or what's left to unlock the car. Returns true if it can be bought.
    private bool UpdateRequirementText(TMP_Text priceText, CarRequirementType requirement, int price)
    {
        switch (requirement)
        {
            case CarRequirementType.PlayBlackjack:
                int handsPlayed = PlayerPrefs.GetInt("HandsPlayedBJ", 0);
                if (handsPlayed < BlackjackHandsRequired)
                {
                    priceText.text = $"Play {BlackjackHandsRequired - handsPlayed} more blackjack hands to unlock";
                    return false;
                }
                break;

            case CarRequirementType.CompleteTier1Crimes:
                int tier1Completed = PlayerPrefs.GetInt("Tier1CrimesCompleted", 0);
                if (tier1Completed < Tier1CrimesRequired)
                {
                    priceText.text = $"Complete {Tier1CrimesRequired - tier1Completed} more Tier 1 Crimes to unlock";
                    return false;
                }
                break;

            case CarRequirementType.DefeatRangedOrcs:
                int orcsDefeated = PlayerPrefs.GetInt("RangedOrcsDefeated", 0);
                if (orcsDefeated < RangedOrcsRequired)
                {
                    priceText.text = $"Defeat {RangedOrcsRequired - orcsDefeated} more ranged orcs to unlock";
                    return false;
                }
                break;

            case CarRequirementType.DriveDistance:
                float driveDistance = PlayerPrefs.GetFloat("TotalDriveDistance", 0f);
                if (driveDistance < DriveDistanceRequired)
                {
                    priceText.text = $"Drive {Mathf.CeilToInt(DriveDistanceRequired - driveDistance)} more meters to unlock";
                    return false;
                }
                break;
        }

        priceText.text = $"Price: {price}";
        return true;
    }

    private void DisplayCar(GameObject carPrefab)
    {
        if (currentDisplayCar != null)
            Destroy(currentDisplayCar);

        currentDisplayCar = Instantiate(carPrefab, displayAnchor.position, displayAnchor.rotation, displayAnchor);
        currentDisplayCar.transform.localPosition = Vector3.zero;
        currentDisplayCar.transform.localRotation = Quaternion.identity;
        CarPaint.ApplySaved(currentDisplayCar, carPrefab.name);
    }

    private void RefreshSelectButtons()
    {
        string selectedCarName = PlayerPrefs.GetString("SelectedCar", "");
        
        foreach (Transform item in carListContainer)
        {
            Button selectButton = item.Find("SelectButton").GetComponent<Button>();
            TMP_Text buttonText = selectButton.GetComponentInChildren<TMP_Text>();
            TMP_Text carNameText = item.Find("CarNameText").GetComponent<TMP_Text>();

            string carName = carNameText.text;

            // Treat default car (index 0) as purchased always
            bool isDefaultCar = carName == purchaseableCars[0].name;
            bool isPurchased = PlayerPrefs.GetInt("Car_Purchased_" + carName, 0) == 1 || isDefaultCar;
            bool isSelected = (selectedCarName == carName);

            if (!isPurchased)
            {
                selectButton.gameObject.SetActive(false);
            }
            else
            {
                selectButton.gameObject.SetActive(true);

                if (isSelected)
                {
                    // Gray out and disable interaction like all other selected cars
                    selectButton.interactable = false;
                    buttonText.text = "Selected";

                    ColorBlock colors = selectButton.colors;
                    colors.normalColor = Color.gray;
                    colors.highlightedColor = Color.gray;
                    colors.pressedColor = Color.gray;
                    selectButton.colors = colors;
                }
                else
                {
                    selectButton.interactable = true;
                    buttonText.text = "Select";

                    ColorBlock colors = selectButton.colors;
                    colors.normalColor = Color.white;
                    colors.highlightedColor = new Color(0.78f, 0.78f, 0.78f);
                    colors.pressedColor = new Color(0.58f, 0.58f, 0.58f);
                    selectButton.colors = colors;
                }
            }
        }
    }


    private void UpdatePurchaseButtonColor(Button purchaseButton, bool canAfford)
    {
        ColorBlock colors = purchaseButton.colors;
        colors.normalColor = canAfford ? Color.green : Color.red;
        colors.highlightedColor = canAfford ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.6f, 0.6f);
        purchaseButton.colors = colors;
    }

    public void ExitGarage()
    {
        LoadingScreenManager.Instance.LoadSceneWithLoadingScreen("MainScene");
    }
}
