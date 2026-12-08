using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class UpgradeManager : MonoBehaviour
{
    [Header("References")]
    public PlayerData playerData;
    public PlayerStats playerStats;

    [Header("Progress Bars")]
    public Slider gunDamageSlider;
    public Slider batonDamageSlider;
    public Slider ammoSlider;

    [Header("UI - Credits")]
    public TMP_Text creditsText;

    [Header("UI - Gun Damage")]
    public TMP_Text gunCostText;
    public TMP_Text gunLevelText;
    public Button gunUpgradeButton;

    [Header("UI - Baton Damage")]
    public TMP_Text batonCostText;
    public TMP_Text batonLevelText;
    public Button batonUpgradeButton;

    [Header("UI - Gun Ammo")]
    public TMP_Text ammoCostText;
    public TMP_Text ammoLevelText;
    public Button ammoUpgradeButton;

    [Header("UI - Max Health (built from the gun damage row if left empty)")]
    public TMP_Text healthCostText;
    public TMP_Text healthLevelText;
    public Button healthUpgradeButton;
    public Slider healthSlider;
    public Animator animHealth;

    [Header("Upgrade Effects")]
    public AudioSource upgradeSoundEffects;
    public AudioClip upgradeSound;
    public Animator animGun;
    public Animator animBaton;
    public Animator animAmmo;

    // Levels, effects and costs live in UpgradeLevels so the game uses the same numbers
    private const int maxUpgradeLevel = UpgradeLevels.MaxDamageLevel;
    private const int MaxHealthLevel = UpgradeLevels.MaxHealthLevel;
    private const int MaxAmmoLevel = UpgradeLevels.MaxAmmoLevel;

    private int gunLevel;
    private int batonLevel;
    private int ammoLevel;
    private int healthLevel;

    void Start()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (PlayerPrefs.GetInt("ResetUpgrades", 0) == 1)
        {
            ResetUpgrades();
            PlayerPrefs.SetInt("ResetUpgrades", 0);
            PlayerPrefs.Save();
        }

        BuildHealthRow();
        LoadUpgrades();
        UpdateUI();
        CheckAchievements(); // In case the gun was maxed before achievements existed
    }

    private void CheckAchievements()
    {
        if (gunLevel >= maxUpgradeLevel)
            SteamAchievementsManager.Unlock("maxLethal");
    }

    public void UpgradeGunDamage()
    {
        if (gunLevel >= maxUpgradeLevel)
            return;

        int cost = GetUpgradeCost(gunLevel);
        if (playerData.credits >= cost)
        {
            playerData.credits -= cost;
            gunLevel++;
            playerStats.playerRangedDamage = UpgradeLevels.GunDamage(gunLevel);
            upgradeSoundEffects.PlayOneShot(upgradeSound);
            animGun.SetTrigger("upgrade");
            SaveUpgrades();
            UpdateUI();
            CheckAchievements();
        }
    }

    public void UpgradeBatonDamage()
    {
        if (batonLevel >= maxUpgradeLevel)
            return;

        int cost = GetUpgradeCost(batonLevel);
        if (playerData.credits >= cost)
        {
            playerData.credits -= cost;
            batonLevel++;
            playerStats.playerMeleeDamage = UpgradeLevels.BatonDamage(batonLevel);
            upgradeSoundEffects.PlayOneShot(upgradeSound);
            animBaton.SetTrigger("upgrade");
            SaveUpgrades();
            UpdateUI();
        }
    }

    public void UpgradeGunAmmo()
    {
        if (ammoLevel >= MaxAmmoLevel)
            return;

        int cost = UpgradeLevels.AmmoCost(ammoLevel);
        if (playerData.credits >= cost)
        {
            playerData.credits -= cost;
            ammoLevel++;
            upgradeSoundEffects.PlayOneShot(upgradeSound);
            animAmmo.SetTrigger("upgrade");
            SaveUpgrades();
            UpdateUI();
        }
    }

    public void UpgradeMaxHealth()
    {
        if (healthLevel >= MaxHealthLevel)
            return;

        int cost = GetUpgradeCost(healthLevel);
        if (playerData.credits >= cost)
        {
            playerData.credits -= cost;
            healthLevel++;
            playerStats.maxHealth = UpgradeLevels.MaxHealth(healthLevel);
            upgradeSoundEffects.PlayOneShot(upgradeSound);
            if (animHealth != null)
                animHealth.SetTrigger("upgrade");
            SaveUpgrades();
            UpdateUI();
        }
    }

    /// <summary>
    /// The store scene only has rows for gun damage, baton damage and ammo. If no health row was
    /// set up in the scene, copy the gun damage row (button, text and slider) and place the copy
    /// one row above it, in the empty space under the title.
    /// </summary>
    private void BuildHealthRow()
    {
        if (healthUpgradeButton != null || gunUpgradeButton == null || gunLevelText == null)
            return;

        // One row's spacing in each column, from the gun row to the baton row
        Vector2 Step(Component gun, Component baton)
        {
            if (gun == null || baton == null)
                return new Vector2(0f, 72f);
            return ((RectTransform)gun.transform).anchoredPosition - ((RectTransform)baton.transform).anchoredPosition;
        }

        GameObject Copy(Component original, Vector2 step, string name)
        {
            GameObject copy = Instantiate(original.gameObject, original.transform.parent);
            copy.name = name;
            ((RectTransform)copy.transform).anchoredPosition = ((RectTransform)original.transform).anchoredPosition + step;
            return copy;
        }

        // Button
        GameObject button = Copy(gunUpgradeButton, Step(gunUpgradeButton, batonUpgradeButton), "UpgradeMaxHealthBtn");
        healthUpgradeButton = button.GetComponent<Button>();
        healthUpgradeButton.onClick = new Button.ButtonClickedEvent(); // drop the copied "upgrade gun" click
        healthUpgradeButton.onClick.AddListener(UpgradeMaxHealth);

        // Title + level + cost texts (the gun row's title object holds the other two)
        Transform gunRow = gunLevelText.transform.parent;
        Transform batonRow = batonLevelText != null ? batonLevelText.transform.parent : null;
        GameObject row = Copy(gunRow, Step(gunRow, batonRow), "UpgradeMaxHealthTxt");
        TMP_Text title = row.GetComponent<TMP_Text>();
        if (title != null)
            title.text = "Max Health";
        Transform level = row.transform.Find(gunLevelText.name);
        if (level != null)
        {
            healthLevelText = level.GetComponent<TMP_Text>();
            animHealth = level.GetComponent<Animator>();
        }
        if (gunCostText != null)
        {
            Transform cost = row.transform.Find(gunCostText.name);
            if (cost != null)
                healthCostText = cost.GetComponent<TMP_Text>();
        }

        // Progress bar
        if (gunDamageSlider != null)
            healthSlider = Copy(gunDamageSlider, Step(gunDamageSlider, batonDamageSlider), "MaxHealthSlider").GetComponent<Slider>();
    }

    public void OnExit()
    {
        SceneHelper.SaveAndLoadScene("MainScene");
    }

    private int GetUpgradeCost(int level)
    {
        return UpgradeLevels.Cost(level);
    }

    private void UpdateUI()
    {
        if (creditsText != null)
            creditsText.text = $"Credits: {playerData.credits}";

        // Gun
        if (gunLevelText != null)
        {
            if (gunLevel >= maxUpgradeLevel)
            {
                gunLevelText.text = "MAX";
                gunLevelText.color = Color.green; //This color wont change because of the animator forcing it white
            }
            else
            {
                gunLevelText.text = $"Level: {gunLevel}";
                gunLevelText.color = Color.white;
            }
        }


        if (gunLevel >= maxUpgradeLevel)
        {
            if (gunUpgradeButton != null)
            {
                Destroy(gunUpgradeButton.gameObject);
                gunUpgradeButton = null;
            }
            if (gunCostText != null)
            {
                Destroy(gunCostText.gameObject);
                gunCostText = null;
            }
        }
        else
        {
            if (gunCostText != null)
                gunCostText.text = $"Cost: {GetUpgradeCost(gunLevel)}";
            if (gunUpgradeButton != null)
                gunUpgradeButton.interactable = playerData.credits >= GetUpgradeCost(gunLevel);
        }

        // Baton
        if (batonLevelText != null)
        {
            if (batonLevel >= maxUpgradeLevel)
            {
                batonLevelText.text = "MAX";
                batonLevelText.color = Color.green;
            }
            else
            {
                batonLevelText.text = $"Level: {batonLevel}";
                batonLevelText.color = Color.white;
            }
        }


        if (batonLevel >= maxUpgradeLevel)
        {
            if (batonUpgradeButton != null)
            {
                Destroy(batonUpgradeButton.gameObject);
                batonUpgradeButton = null;
            }
            if (batonCostText != null)
            {
                Destroy(batonCostText.gameObject);
                batonCostText = null;
            }
        }
        else
        {
            if (batonCostText != null)
                batonCostText.text = $"Cost: {GetUpgradeCost(batonLevel)}";
            if (batonUpgradeButton != null)
                batonUpgradeButton.interactable = playerData.credits >= GetUpgradeCost(batonLevel);
        }

        // Ammo
        if (ammoLevelText != null)
        {
            if (ammoLevel >= MaxAmmoLevel)
            {
                ammoLevelText.text = "MAX";
                ammoLevelText.color = Color.green;
            }
            else
            {
                ammoLevelText.text = $"Level: {ammoLevel}";
                ammoLevelText.color = Color.white;
            }
        }


        if (ammoLevel >= MaxAmmoLevel)
        {
            if (ammoUpgradeButton != null)
            {
                Destroy(ammoUpgradeButton.gameObject);
                ammoUpgradeButton = null;
            }
            if (ammoCostText != null)
            {
                Destroy(ammoCostText.gameObject);
                ammoCostText = null;
            }
        }
        else
        {
            if (ammoCostText != null)
                ammoCostText.text = $"Cost: {UpgradeLevels.AmmoCost(ammoLevel)}";
            if (ammoUpgradeButton != null)
                ammoUpgradeButton.interactable = playerData.credits >= UpgradeLevels.AmmoCost(ammoLevel);
        }

        // Max health
        if (healthLevelText != null)
        {
            if (healthLevel >= MaxHealthLevel)
            {
                healthLevelText.text = "MAX";
                healthLevelText.color = Color.green;
            }
            else
            {
                healthLevelText.text = $"Level: {healthLevel}";
                healthLevelText.color = Color.white;
            }
        }

        if (healthLevel >= MaxHealthLevel)
        {
            if (healthUpgradeButton != null)
            {
                Destroy(healthUpgradeButton.gameObject);
                healthUpgradeButton = null;
            }
            if (healthCostText != null)
            {
                Destroy(healthCostText.gameObject);
                healthCostText = null;
            }
        }
        else
        {
            if (healthCostText != null)
                healthCostText.text = $"Cost: {GetUpgradeCost(healthLevel)}";
            if (healthUpgradeButton != null)
                healthUpgradeButton.interactable = playerData.credits >= GetUpgradeCost(healthLevel);
        }

        if (healthSlider != null)
        {
            healthSlider.maxValue = MaxHealthLevel;
            healthSlider.value = healthLevel;
        }

        if (gunDamageSlider != null)
        {
            gunDamageSlider.maxValue = maxUpgradeLevel;
            gunDamageSlider.value = gunLevel;
        }

        if (batonDamageSlider != null)
        {
            batonDamageSlider.maxValue = maxUpgradeLevel;
            batonDamageSlider.value = batonLevel;
        }

        if (ammoSlider != null)
        {
            ammoSlider.maxValue = MaxAmmoLevel;
            ammoSlider.value = ammoLevel;
        }
    }

    private void SaveUpgrades()
    {
        PlayerPrefs.SetInt("GunLevel", gunLevel);
        PlayerPrefs.SetInt("BatonLevel", batonLevel);
        PlayerPrefs.SetInt("AmmoLevel", ammoLevel);
        PlayerPrefs.SetInt("HealthLevel", healthLevel);
        PlayerPrefs.SetInt("Credits", playerData.credits);
        PlayerPrefs.Save();
    }

    private void LoadUpgrades()
    {
        gunLevel = PlayerPrefs.GetInt("GunLevel", 0);
        batonLevel = PlayerPrefs.GetInt("BatonLevel", 0);
        ammoLevel = PlayerPrefs.GetInt("AmmoLevel", 0);
        healthLevel = UpgradeLevels.HealthLevel;
        playerData.credits = PlayerPrefs.GetInt("Credits", 0);

        playerStats.playerRangedDamage = UpgradeLevels.GunDamage(gunLevel);
        playerStats.playerMeleeDamage = UpgradeLevels.BatonDamage(batonLevel);
        playerStats.maxHealth = UpgradeLevels.MaxHealth(healthLevel);
    }

    public void ResetUpgrades()
    {
        gunLevel = 0;
        batonLevel = 0;
        ammoLevel = 0;
        healthLevel = 0;

        PlayerPrefs.DeleteKey("GunLevel");
        PlayerPrefs.DeleteKey("HealthLevel");
        PlayerPrefs.DeleteKey("BatonLevel");
        PlayerPrefs.DeleteKey("AmmoLevel");
        PlayerPrefs.DeleteKey("Bullets");

        playerStats.playerRangedDamage = 1f;
        playerStats.playerMeleeDamage = 1f;
        playerStats.maxHealth = UpgradeLevels.BaseMaxHealth;
        playerStats.bullets = 16;

        PlayerPrefs.Save();
        UpdateUI();
    }
}
