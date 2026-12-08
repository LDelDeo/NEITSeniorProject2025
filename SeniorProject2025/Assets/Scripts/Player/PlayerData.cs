using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System.Collections;
using UnityEngine.SceneManagement;

public class PlayerData : MonoBehaviour
{
    [Header("Player Stats")]
    public PlayerStats playerStats;
    public int credits;
    public int xp;
    public int level = 1;
    public int xpToNextLevel = 100;

    [Header("Player Position")]
    public Transform playerTransform;

    [Header("Player's Car Position")]
    public Transform carTransform;

    [Header("UI References")]
    public TMP_Text creditsText;
    public Slider xpBar;
    public TMP_Text levelText;

    private const int CreditsCap = 999999999; // 999 Million
    private const int LevelAchievementLevel = 15;
    private const int MillionaireCredits = 1000000;

    // New-game spawn outside the station; online co-op spreads players out from here
    private static readonly Vector3 DefaultSpawn = new Vector3(-0.53f, 0.13f, -11.45f);
    private const float OnlineSpawnSpacing = 1.5f;
    private const float OnlineCarSpacing = 4f;
    private static readonly Vector3 DefaultCarSpawn = new Vector3(2.5f, -1f, -3f);

    void Awake()
    {
        LocalPlayer.Register(this);
    }

    IEnumerator Start()
    {
        credits = PlayerPrefs.GetInt("Credits", 0);
        xp = PlayerPrefs.GetInt("XP", 0);
        level = PlayerPrefs.GetInt("Level", 1);
        xpToNextLevel = GetXPRequiredForLevel(level);

        yield return null;

        LoadPlayerPosition();
        LoadCarPosition();
        UpdateUI();
    }

    /// <summary>Online, after a shop or casino closes on top of the city: it had its own copy of the save.</summary>
    public void ReloadFromSave()
    {
        credits = PlayerPrefs.GetInt("Credits", 0);
        xp = PlayerPrefs.GetInt("XP", 0);
        level = PlayerPrefs.GetInt("Level", 1);
        xpToNextLevel = GetXPRequiredForLevel(level);
        UpdateUI();
    }

    private void OnApplicationQuit()
    {
        // Co-op starts everyone at the station, so don't overwrite the single-player save spot
        if (MultiplayerSession.IsOnline)
            return;

        SavePlayerPosition();
        SaveCarPosition();
        PlayerPrefs.Save();
    }


    void Update()
    {
        // Other scripts (shops, debug console) change these fields directly, so keep checking
        CheckCurrentLvl();

        if (credits > CreditsCap)
            credits = CreditsCap;

        // The achievement manager ignores repeat unlocks, so this is cheap after the first time
        if (level >= LevelAchievementLevel)
            SteamAchievementsManager.Unlock("level15");

        if (credits >= MillionaireCredits)
            SteamAchievementsManager.Unlock("oneMillion");
    }

    public void AddCredits(int amount)
    {
        // Use long math so huge casino wins can't overflow into negative credits
        credits = (int)System.Math.Min((long)credits + amount, CreditsCap);
        PlayerPrefs.SetInt("Credits", credits);
        PlayerPrefs.Save();
        UpdateUI();
    }

    public void SpendCredits(int amount)
    {
        if (credits >= amount)
        {
            credits -= amount;
            PlayerPrefs.SetInt("Credits", credits);
            PlayerPrefs.Save();
            UpdateUI();
        }
    }

    public void AddXP(int amount)
    {
        xp += amount;
        CheckLevelUp();
        PlayerPrefs.SetInt("XP", xp);
        PlayerPrefs.SetInt("XPToNextLevel", xpToNextLevel);
        PlayerPrefs.Save();

        UpdateUI();
    }

    public void CheckLevelUp()
    {
        // Recalculate the requirement every loop, otherwise a big XP reward
        // levels you up several times using the old (cheaper) requirement
        CheckCurrentLvl();
        while (xp >= xpToNextLevel)
        {
            xp -= xpToNextLevel;
            level++;
            CheckCurrentLvl();
        }

        PlayerPrefs.SetInt("Level", level);
        PlayerPrefs.SetInt("XP", xp);
        PlayerPrefs.SetInt("XPToNextLevel", xpToNextLevel);
        PlayerPrefs.Save();
    }

    public int GetXPRequiredForLevel(int level)
    {
        switch (level)
        {
            case 1: return 95;
            case 2: return 195;
            case 3: return 500;
            case 4: return 600;
            case 5: return 700;
            case 6: return 1400;
            default: return 1400 + (level - 6) * 50;
        }
    }

    public void CheckCurrentLvl()
    {
        xpToNextLevel = GetXPRequiredForLevel(level);
    }
    public void UpdateUI()
    {
        if (creditsText != null)
            creditsText.text = "" + credits;

        if (xpBar != null)
        {
            xpBar.maxValue = xpToNextLevel;
            xpBar.value = xp;
        }

        if (levelText != null)
            levelText.text = "Level" + level;
    }

    public void ResetData()
    {
        // Reloads the scene on this machine only, which would split us from the room
        if (MultiplayerSession.IsOnline)
        {
            MultiplayerToast.Show("Can't reset your save during online co-op");
            return;
        }

        PlayerPrefs.DeleteKey("Credits");
        PlayerPrefs.DeleteKey("XP");
        PlayerPrefs.DeleteKey("Level");
        PlayerPrefs.DeleteKey("XPToNextLevel");
        PlayerPrefs.DeleteKey("PlayerPosX");
        PlayerPrefs.DeleteKey("PlayerPosY");
        PlayerPrefs.DeleteKey("PlayerPosZ");
        PlayerPrefs.DeleteKey("CarPosX");
        PlayerPrefs.DeleteKey("CarPosY");
        PlayerPrefs.DeleteKey("CarPosZ");
        PlayerPrefs.DeleteKey("AmmoLevel");
        PlayerPrefs.DeleteKey("GunLevel");
        PlayerPrefs.DeleteKey("BatonLevel");
        PlayerPrefs.DeleteKey("HealthLevel");
        PlayerPrefs.DeleteKey("Bullets");
        PlayerPrefs.DeleteKey("HasStarted");
        PlayerPrefs.DeleteKey("TimeOfDay");
        PlayerPrefs.DeleteKey("SelectedCar");
        PlayerPrefs.DeleteKey("SelectedCamo");
        PlayerPrefs.DeleteKey("HandsPlayedBJ");
        PlayerPrefs.DeleteKey("Tier1CrimesCompleted");

        PlayerPrefs.Save();

        credits = 0;
        xp = 0;
        level = 1;
        xpToNextLevel = GetXPRequiredForLevel(level);

        playerStats.bullets = 16;
        playerStats.playerRangedDamage = 1f;
        playerStats.playerMeleeDamage = 1f;
        playerStats.maxHealth = UpgradeLevels.BaseMaxHealth;

        PlayerPrefs.SetInt("ResetUpgrades", 1);
        PlayerPrefs.Save();
        UpdateUI();
        
        SceneManager.LoadScene("MainScene");
    }

    public void SavePlayerPosition()
    {
        if (playerTransform != null)
        {
            PlayerPrefs.SetFloat("PlayerPosX", playerTransform.position.x);
            PlayerPrefs.SetFloat("PlayerPosY", playerTransform.position.y);
            PlayerPrefs.SetFloat("PlayerPosZ", playerTransform.position.z);

            PlayerPrefs.Save();
        }
    }

    public void LoadPlayerPosition()
    {
        if (playerTransform != null && MultiplayerSession.IsOnline)
        {
            // Everyone starts together at the station, side by side
            playerTransform.position = new Vector3(DefaultSpawn.x + MultiplayerSession.LocalSlot * OnlineSpawnSpacing, DefaultSpawn.y, DefaultSpawn.z);
            return;
        }

        if (playerTransform != null)
        {
            float posX = PlayerPrefs.GetFloat("PlayerPosX", DefaultSpawn.x);
            float posY = PlayerPrefs.GetFloat("PlayerPosY", DefaultSpawn.y);
            float posZ = PlayerPrefs.GetFloat("PlayerPosZ", DefaultSpawn.z);
            Vector3 loadedPos = new Vector3(posX, posY, posZ);
            playerTransform.position = loadedPos;
        }
    }


    public void SaveCarPosition()
    {
        if (carTransform != null)
        {
            PlayerPrefs.SetFloat("CarPosX", carTransform.position.x);
            PlayerPrefs.SetFloat("CarPosY", carTransform.position.y);
            PlayerPrefs.SetFloat("CarPosZ", carTransform.position.z);

            PlayerPrefs.SetFloat("CarRotX", carTransform.rotation.x);
            PlayerPrefs.SetFloat("CarRotY", carTransform.rotation.y);
            PlayerPrefs.SetFloat("CarRotZ", carTransform.rotation.z);
            PlayerPrefs.SetFloat("CarRotW", carTransform.rotation.w);

            PlayerPrefs.Save();
        }
    }

    public void LoadCarPosition()
    {
        if (carTransform != null && MultiplayerSession.IsOnline)
        {
            // Everyone's car waits at the station, parked side by side (teammates see each other's cars)
            Vector3 spot = DefaultCarSpawn + new Vector3(MultiplayerSession.LocalSlot * OnlineCarSpacing, 0f, 0f);
            carTransform.SetPositionAndRotation(spot, Quaternion.identity);
            return;
        }

        if (carTransform != null)
        {
            float posX1 = PlayerPrefs.GetFloat("CarPosX", DefaultCarSpawn.x);
            float posY1 = PlayerPrefs.GetFloat("CarPosY", DefaultCarSpawn.y);
            float posZ1 = PlayerPrefs.GetFloat("CarPosZ", DefaultCarSpawn.z);
            Vector3 loadedPosCar = new Vector3(posX1, posY1, posZ1);
            carTransform.position = loadedPosCar;

            float rotX = PlayerPrefs.GetFloat("CarRotX", 0f);
            float rotY = PlayerPrefs.GetFloat("CarRotY", 0f);
            float rotZ = PlayerPrefs.GetFloat("CarRotZ", 0f);
            float rotW = PlayerPrefs.GetFloat("CarRotW", 1f);
            Quaternion loadedRot = new Quaternion(rotX, rotY, rotZ, rotW);
            carTransform.rotation = loadedRot;
        }
    }
   

}

