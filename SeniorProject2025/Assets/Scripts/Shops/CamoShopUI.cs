using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections.Generic;

public class CamoShopUI : MonoBehaviour
{
    [Header("Camo Settings")]
    public Material[] purchaseableCamoMaterials;
    public GameObject camoItemPrefab;
    public Transform camoListContainer;
    public int[] camoPrices;
    public int[] camoRequiredLevels;

    [Header("UI Elements")]
    public TMP_Text creditsAMT;
    public TMP_Text levelAMT;

    [Header("Script Grabs")]
    public PlayerData playerData;

    [Header("Showcase Gun")]
    public List<MeshRenderer> showcaseGunRenderers;

    [Header("Purchase Animation")]
    public TMP_Text animationText;
    public Animator purchaseAnim;

    private Material currentSelectedCamo;
    private int playerLevel;

    private class CamoItemData
    {
        public Button purchaseButton;
        public int price;
        public string camoKey;
        public bool isPurchased;
        public int requiredLevel;
    }

    private List<CamoItemData> camoButtons = new List<CamoItemData>();

    // Pistol and baton camos are bought and selected separately (toggle at the top)
    private bool baton;
    private TMP_Text toggleLabel;
    private string PurchasedPrefix => baton ? BatonCamos.PurchasedPrefix : "Camo_Purchased_";
    private string SelectedKey => baton ? BatonCamos.SelectedKey : "SelectedCamo";

    private void Start()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        BuildWeaponToggle();
        BuildList();
    }

    // A copy of the shop's Exit button: switches the list between pistol and baton camos
    private void BuildWeaponToggle()
    {
        Transform exit = null;
        Canvas canvas = camoListContainer.GetComponentInParent<Canvas>(true);
        if (canvas != null)
            foreach (Button b in canvas.rootCanvas.GetComponentsInChildren<Button>(true))
                if (b.name == "ExitBTN") { exit = b.transform; break; }
        Button toggle;
        if (exit != null)
        {
            GameObject copy = Instantiate(exit.gameObject, exit.parent);
            copy.name = "WeaponToggle";
            var rect = (RectTransform)copy.transform;
            rect.anchoredPosition = ((RectTransform)exit).anchoredPosition + new Vector2(-330f, 0f);
            rect.sizeDelta = new Vector2(200f, rect.sizeDelta.y);
            toggle = copy.GetComponent<Button>();
            toggle.onClick = new Button.ButtonClickedEvent(); // drop Exit's own click
            toggleLabel = copy.GetComponentInChildren<TMP_Text>();
            if (toggleLabel != null)
            {
                toggleLabel.enableAutoSizing = true;
                toggleLabel.fontSizeMin = 8f;
                toggleLabel.fontSizeMax = toggleLabel.fontSize;
            }
        }
        else
        {
            toggle = RuntimeUI.Button("WeaponToggle", camoListContainer.parent, "", new Vector2(0.5f, 0.5f),
                new Vector2(30f, 198f), new Vector2(150f, 44f), null);
            toggleLabel = toggle.GetComponentInChildren<TMP_Text>();
        }
        toggle.onClick.AddListener(() =>
        {
            baton = !baton;
            BuildList();
        });
    }

    private void BuildList()
    {
        // Make it obvious which weapon you're buying for: the title says it, the button says
        // what it switches to, and the showcase shows that weapon
        if (toggleLabel != null)
            toggleLabel.text = baton ? "SWITCH TO PISTOL" : "SWITCH TO BATON";
        SetTitle();
        SetShowcase();

        foreach (Transform old in camoListContainer)
            Destroy(old.gameObject);
        camoButtons.Clear();

        string firstCamoKey = PurchasedPrefix + purchaseableCamoMaterials[0].name;
        if (!GameSave.HasKey(firstCamoKey))
        {
            GameSave.SetInt(firstCamoKey, 1);
        }

        if (!GameSave.HasKey(SelectedKey))
        {
            GameSave.SetString(SelectedKey, purchaseableCamoMaterials[0].name);
        }

        string selectedCamoName = GameSave.GetString(SelectedKey, "");
        Material defaultCamo = purchaseableCamoMaterials[0];
        playerLevel = GameSave.GetInt("Level", 1);

        for (int i = 0; i < purchaseableCamoMaterials.Length; i++)
        {
            Material camoMat = purchaseableCamoMaterials[i];
            int camoPrice = camoPrices.Length > i ? camoPrices[i] : 100;
            int requiredLevel = camoRequiredLevels.Length > i ? camoRequiredLevels[i] : 1;

            GameObject item = Instantiate(camoItemPrefab, camoListContainer);

            TMP_Text nameText = item.transform.Find("CamoNameText").GetComponent<TMP_Text>();
            TMP_Text priceText = item.transform.Find("CamoPriceText").GetComponent<TMP_Text>();
            Button purchaseButton = item.transform.Find("PurchaseButton").GetComponent<Button>();
            Button selectButton = item.transform.Find("SelectButton").GetComponent<Button>();

            string camoKey = PurchasedPrefix + camoMat.name;
            bool isPurchased = GameSave.GetInt(camoKey, 0) == 1;
            bool isSelected = (selectedCamoName == camoMat.name);
            if (isSelected) defaultCamo = camoMat;

            nameText.text = camoMat.name;

            if (isPurchased)
            {
                priceText.gameObject.SetActive(false);
                purchaseButton.gameObject.SetActive(false);
            }
            else
            {
                priceText.gameObject.SetActive(true);

                if (playerLevel >= requiredLevel)
                {
                    priceText.text = "Price: " + camoPrice;
                    purchaseButton.gameObject.SetActive(true);
                    purchaseButton.interactable = true;
                }
                else
                {
                    priceText.text = "Level " + requiredLevel + " required";
                    purchaseButton.gameObject.SetActive(false);
                }
            }

            selectButton.gameObject.SetActive(isPurchased);

            Material currentCamo = camoMat;

            purchaseButton.onClick.AddListener(() =>
            {
                if (playerData.credits >= camoPrice && playerLevel >= requiredLevel)
                {
                    playerData.SpendCredits(camoPrice);
                    GameSave.SetInt(camoKey, 1);
                    purchaseButton.gameObject.SetActive(false);
                    priceText.gameObject.SetActive(false);
                    selectButton.gameObject.SetActive(true);
                    selectButton.interactable = true;

                    animationText.text = "- " + camoPrice + (baton ? " (baton)" : " (pistol)");
                    purchaseAnim.SetTrigger("Bought");

                    SteamAchievementsManager.Unlock("paintWeapon");
                }
            });

            selectButton.onClick.AddListener(() =>
            {
                GameSave.SetString(SelectedKey, currentCamo.name);
                currentSelectedCamo = currentCamo;
                RefreshSelectButtons();
                ApplyCamoToGun(currentCamo);
            });

            selectButton.interactable = isPurchased && !isSelected;
            selectButton.GetComponentInChildren<TMP_Text>().text = isSelected ? "Selected" : "Select";

            if (isSelected)
            {
                selectButton.interactable = false;
                SetButtonGray(selectButton);
                currentSelectedCamo = currentCamo;
            }

            // TryGetComponent instead of ?? because Unity objects don't work with ??
            if (!item.TryGetComponent(out EventTrigger trigger))
                trigger = item.AddComponent<EventTrigger>();

            EventTrigger.Entry entryEnter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            entryEnter.callback.AddListener((data) => { ApplyCamoToGun(currentCamo); });

            EventTrigger.Entry entryExit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            entryExit.callback.AddListener((data) =>
            {
                if (currentSelectedCamo != null)
                    ApplyCamoToGun(currentSelectedCamo);
            });

            trigger.triggers.Add(entryEnter);
            trigger.triggers.Add(entryExit);

            camoButtons.Add(new CamoItemData
            {
                purchaseButton = purchaseButton,
                price = camoPrice,
                camoKey = camoKey,
                isPurchased = isPurchased,
                requiredLevel = requiredLevel
            });
        }

        ApplyCamoToGun(defaultCamo);
    }

    private void Update()
    {
        creditsAMT.text = playerData.credits.ToString();
        levelAMT.text = "Level: " + playerData.level;

        foreach (var camoItem in camoButtons)
        {
            if (!camoItem.isPurchased && camoItem.purchaseButton != null)
            {
                bool canAfford = playerData.credits >= camoItem.price;
                bool meetsLevel = playerLevel >= camoItem.requiredLevel;
                camoItem.purchaseButton.interactable = canAfford && meetsLevel;

                ColorBlock colors = camoItem.purchaseButton.colors;

                if (!meetsLevel)
                {
                    colors.normalColor = Color.gray;
                    colors.highlightedColor = Color.gray;
                    colors.pressedColor = Color.gray;
                }
                else if (canAfford)
                {
                    colors.normalColor = Color.green;
                    colors.highlightedColor = new Color(0.5f, 1f, 0.5f);
                    colors.pressedColor = new Color(0.3f, 0.7f, 0.3f);
                }
                else
                {
                    colors.normalColor = Color.red;
                    colors.highlightedColor = new Color(1f, 0.5f, 0.5f);
                    colors.pressedColor = new Color(0.7f, 0.3f, 0.3f);
                }

                camoItem.purchaseButton.colors = colors;
            }
        }
    }

    // ---------------------------------------------------------------- Pistol or baton

    private TMP_Text title;
    private GameObject showcaseBaton;
    private Material batonDefault;
    private Bounds gunBounds;
    private bool gunMeasured;

    private void SetTitle()
    {
        if (title == null)
        {
            Canvas canvas = camoListContainer.GetComponentInParent<Canvas>(true);
            if (canvas != null)
                foreach (TMP_Text t in canvas.rootCanvas.GetComponentsInChildren<TMP_Text>(true))
                    if (t.name == "Title") { title = t; break; }
            if (title == null)
                return;
            title.rectTransform.sizeDelta = new Vector2(Mathf.Max(320f, title.rectTransform.sizeDelta.x), title.rectTransform.sizeDelta.y);
            title.enableAutoSizing = true;
            title.fontSizeMin = 8f;
            title.fontSizeMax = title.fontSize;
            title.textWrappingMode = TextWrappingModes.NoWrap;
        }
        title.text = baton ? "BATON CAMOS" : "PISTOL CAMOS";
        title.color = baton ? new Color(0.45f, 0.7f, 1f) : new Color(1f, 0.6f, 0.35f);
    }

    // The showcase shows the pistol or a baton, whichever you're buying for
    private void SetShowcase()
    {
        if (!gunMeasured)
            MeasureGun();
        if (baton && showcaseBaton == null)
            BuildShowcaseBaton();
        if (showcaseGunRenderers != null)
            foreach (MeshRenderer r in showcaseGunRenderers)
                if (r != null) r.enabled = !baton || showcaseBaton == null;
        if (showcaseBaton != null)
            showcaseBaton.SetActive(baton);
    }

    private void MeasureGun()
    {
        gunMeasured = true;
        bool any = false;
        if (showcaseGunRenderers != null)
            foreach (MeshRenderer r in showcaseGunRenderers)
            {
                if (r == null) continue;
                if (!any) { gunBounds = r.bounds; any = true; }
                else gunBounds.Encapsulate(r.bounds);
            }
    }

    private void BuildShowcaseBaton()
    {
        GameObject prefab = Resources.Load<GameObject>("Multiplayer/NetworkPlayer");
        NetworkPlayerCombat combat = prefab != null ? prefab.GetComponentInChildren<NetworkPlayerCombat>(true) : null;
        if (combat == null || combat.BatonModel == null || showcaseGunRenderers == null || showcaseGunRenderers.Count == 0 || showcaseGunRenderers[0] == null)
            return;

        // Copy it while switched off, so none of its scripts run
        var holder = new GameObject("BatonHolder");
        holder.SetActive(false);
        GameObject copy = Instantiate(combat.BatonModel, holder.transform);
        foreach (MonoBehaviour b in copy.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(b);
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);

        // Turns with the showcase gun, centred where the gun is
        Transform gun = showcaseGunRenderers[0].transform;
        ShowcaseSpinner spinner = gun.GetComponentInParent<ShowcaseSpinner>();
        var pivot = new GameObject("ShowcaseBaton");
        pivot.transform.SetParent(spinner != null ? spinner.transform : gun.parent, true);
        pivot.transform.position = gunBounds.center;
        pivot.transform.rotation = spinner != null ? spinner.transform.rotation : gun.rotation;

        copy.transform.SetParent(pivot.transform, false);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one;
        copy.SetActive(true);
        Destroy(holder);
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = gun.gameObject.layer;

        // Lie it down the gun's long way, as big as the gun, centred
        Bounds bb = Measure(copy);
        Vector3 size = bb.size;
        Vector3 gunSize = gunBounds.size;
        Vector3 batonLong = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
        Vector3 gunLong = gunSize.x >= gunSize.z ? Vector3.right : Vector3.forward;
        copy.transform.rotation = Quaternion.FromToRotation(copy.transform.TransformDirection(batonLong), gunLong) * copy.transform.rotation;
        bb = Measure(copy);
        float longest = Mathf.Max(bb.size.x, bb.size.y, bb.size.z);
        float want = Mathf.Max(gunSize.x, gunSize.y, gunSize.z) * 1.15f;
        if (longest > 0.0001f)
            copy.transform.localScale *= want / longest;
        bb = Measure(copy);
        copy.transform.position += gunBounds.center - bb.center;

        showcaseBaton = pivot;
        Renderer first = copy.GetComponentInChildren<MeshRenderer>(true);
        if (first != null && first.sharedMaterial != null)
            batonDefault = new Material(first.sharedMaterial) { color = new Color(0.12f, 0.12f, 0.13f) };
    }

    private static Bounds Measure(GameObject go)
    {
        Bounds b = new Bounds(go.transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    private void ApplyCamoToGun(Material camoMaterial)
    {
        if (baton && showcaseBaton != null)
        {
            // The first, free camo is the baton's own look
            Material m = camoMaterial == purchaseableCamoMaterials[0] && batonDefault != null ? batonDefault : camoMaterial;
            foreach (MeshRenderer r in showcaseBaton.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
            }
            return;
        }
        if (showcaseGunRenderers != null)
        {
            foreach (var renderer in showcaseGunRenderers)
            {
                if (renderer != null)
                    renderer.material = camoMaterial;
            }
        }
    }

    private void RefreshSelectButtons()
    {
        string selectedCamo = GameSave.GetString(SelectedKey, "");

        foreach (Transform item in camoListContainer)
        {
            TMP_Text nameText = item.Find("CamoNameText").GetComponent<TMP_Text>();
            Button selectButton = item.Find("SelectButton").GetComponent<Button>();
            TMP_Text buttonText = selectButton.GetComponentInChildren<TMP_Text>();

            string camoName = nameText.text;
            bool isPurchased = GameSave.GetInt(PurchasedPrefix + camoName, 0) == 1;
            bool isSelected = selectedCamo == camoName;

            selectButton.gameObject.SetActive(isPurchased);
            selectButton.interactable = isPurchased && !isSelected;
            buttonText.text = isSelected ? "Selected" : "Select";

            if (isSelected) SetButtonGray(selectButton);
            else ResetButtonColor(selectButton);
        }
    }

    private void SetButtonGray(Button btn)
    {
        var colors = btn.colors;
        colors.normalColor = Color.gray;
        colors.highlightedColor = Color.gray;
        colors.pressedColor = Color.gray;
        btn.colors = colors;
    }

    private void ResetButtonColor(Button btn)
    {
        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.78f, 0.78f, 0.78f);
        colors.pressedColor = new Color(0.58f, 0.58f, 0.58f);
        btn.colors = colors;
    }

    public void ExitCamoShop()
    {
        //SceneManager.LoadScene("MainScene");
        LoadingScreenManager.Load("MainScene");
    }
}
