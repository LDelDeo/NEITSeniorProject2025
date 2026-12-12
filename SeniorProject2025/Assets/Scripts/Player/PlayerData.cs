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
    // (the PlayerSpawn / CarSpawn objects in the scene, see WorldSpawns)

    void Awake()
    {
        LocalPlayer.Register(this);
    }

    IEnumerator Start()
    {
        credits = GameSave.GetInt("Credits", 0);
        xp = GameSave.GetInt("XP", 0);
        level = GameSave.GetInt("Level", 1);
        xpToNextLevel = GetXPRequiredForLevel(level);

        yield return null;

        LoadPlayerPosition();
        LoadCarPosition();
        UpdateUI();
    }

    /// <summary>Online, after a shop or casino closes on top of the city: it had its own copy of the save.</summary>
    public void ReloadFromSave()
    {
        credits = GameSave.GetInt("Credits", 0);
        xp = GameSave.GetInt("XP", 0);
        level = GameSave.GetInt("Level", 1);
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
        GameSave.Save();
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
        GameSave.SetInt("Credits", credits);
        GameSave.Save();
        UpdateUI();
    }

    public void SpendCredits(int amount)
    {
        if (credits >= amount)
        {
            credits -= amount;
            GameSave.SetInt("Credits", credits);
            GameSave.Save();
            UpdateUI();
        }
    }

    public void AddXP(int amount)
    {
        xp += amount;
        CheckLevelUp();
        GameSave.SetInt("XP", xp);
        GameSave.SetInt("XPToNextLevel", xpToNextLevel);
        GameSave.Save();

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

        GameSave.SetInt("Level", level);
        GameSave.SetInt("XP", xp);
        GameSave.SetInt("XPToNextLevel", xpToNextLevel);
        GameSave.Save();
    }

    public int GetXPRequiredForLevel(int level)
    {
        switch (level)
        {
            case 1: return 150;  // two tickets: the start lasts a little longer
            case 2: return 320;
            case 3: return 700;
            case 4: return 950;
            case 5: return 1200;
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

        GameSave.DeleteKey("Credits");
        GameSave.DeleteKey("XP");
        GameSave.DeleteKey("Level");
        GameSave.DeleteKey("XPToNextLevel");
        GameSave.DeleteKey("PlayerPosX");
        GameSave.DeleteKey("PlayerPosY");
        GameSave.DeleteKey("PlayerPosZ");
        GameSave.DeleteKey("CarPosX");
        GameSave.DeleteKey("CarPosY");
        GameSave.DeleteKey("CarPosZ");
        GameSave.DeleteKey("AmmoLevel");
        GameSave.DeleteKey("GunLevel");
        GameSave.DeleteKey("BatonLevel");
        GameSave.DeleteKey("HealthLevel");
        GameSave.DeleteKey("Bullets");
        GameSave.DeleteKey("HasStarted");
        GameSave.DeleteKey("TimeOfDay");
        GameSave.DeleteKey("SelectedCar");
        PoliceBots.ForgetSave();
        Districts.ForgetSave();
        FirstShift.ForgetSave();
        GameSave.DeleteKey("SelectedCamo");
        GameSave.DeleteKey(BatonCamos.SelectedKey);
        GameSave.DeleteKey(ShieldColors.SelectedKey);
        GameSave.DeleteKey(StationSiege.WonKey);
        GameSave.DeleteKey("HandsPlayedBJ");
        GameSave.DeleteKey("Tier1CrimesCompleted");

        GameSave.Save();

        credits = 0;
        xp = 0;
        level = 1;
        xpToNextLevel = GetXPRequiredForLevel(level);

        playerStats.bullets = 16;
        playerStats.playerRangedDamage = 1f;
        playerStats.playerMeleeDamage = 1f;
        playerStats.maxHealth = UpgradeLevels.BaseMaxHealth;

        GameSave.SetInt("ResetUpgrades", 1);
        GameSave.Save();
        UpdateUI();

        LoadingScreenManager.Load("MainScene");
    }

    public void SavePlayerPosition()
    {
        if (playerTransform != null)
        {
            GameSave.SetFloat("PlayerPosX", playerTransform.position.x);
            GameSave.SetFloat("PlayerPosY", playerTransform.position.y);
            GameSave.SetFloat("PlayerPosZ", playerTransform.position.z);
            GameSave.SetInt(WorldSpawns.PositionVersionKey, WorldSpawns.PositionVersion);

            GameSave.Save();
        }
    }

    public void LoadPlayerPosition()
    {
        if (playerTransform != null && MultiplayerSession.IsOnline)
        {
            // The host starts at the station, everyone else in their own town by their car (see CoopSpawns)
            playerTransform.position = CoopSpawns.PlayerSpot(CoopSpawns.LocalSlot);
            return;
        }

        if (playerTransform != null)
        {
            // A spot saved in the old flat city may be under the hills now: start at the station then
            Vector3 spawn = WorldSpawns.Player;
            bool valid = WorldSpawns.SavedPositionsValid;
            float posX = valid ? GameSave.GetFloat("PlayerPosX", spawn.x) : spawn.x;
            float posY = valid ? GameSave.GetFloat("PlayerPosY", spawn.y) : spawn.y;
            float posZ = valid ? GameSave.GetFloat("PlayerPosZ", spawn.z) : spawn.z;
            Vector3 loadedPos = WorldSpawns.NotUnderground(new Vector3(posX, posY, posZ), spawn);
            playerTransform.position = loadedPos;
        }
    }


    public void SaveCarPosition()
    {
        if (carTransform != null)
        {
            GameSave.SetFloat("CarPosX", carTransform.position.x);
            GameSave.SetFloat("CarPosY", carTransform.position.y);
            GameSave.SetFloat("CarPosZ", carTransform.position.z);
            GameSave.SetInt(WorldSpawns.PositionVersionKey, WorldSpawns.PositionVersion);

            GameSave.SetFloat("CarRotX", carTransform.rotation.x);
            GameSave.SetFloat("CarRotY", carTransform.rotation.y);
            GameSave.SetFloat("CarRotZ", carTransform.rotation.z);
            GameSave.SetFloat("CarRotW", carTransform.rotation.w);

            GameSave.Save();
        }
    }

    public void LoadCarPosition()
    {
        if (carTransform != null && MultiplayerSession.IsOnline)
        {
            // Your car waits at your start spot: the station for the host, a town for the others (CoopSpawns)
            CoopSpawns.CarSpot(CoopSpawns.LocalSlot, out Vector3 spot, out Quaternion facing);
            carTransform.SetPositionAndRotation(spot, facing);
            if (carTransform.TryGetComponent(out Rigidbody carBody))
            {
                // Move the physics body too, so it can't snap back or land inside another car
                carBody.position = spot;
                carBody.rotation = facing;
                carBody.linearVelocity = Vector3.zero;
                carBody.angularVelocity = Vector3.zero;
            }
            return;
        }

        if (carTransform != null)
        {
            Vector3 carSpawn = WorldSpawns.Car;
            bool valid = WorldSpawns.SavedPositionsValid;
            float posX1 = valid ? GameSave.GetFloat("CarPosX", carSpawn.x) : carSpawn.x;
            float posY1 = valid ? GameSave.GetFloat("CarPosY", carSpawn.y) : carSpawn.y;
            float posZ1 = valid ? GameSave.GetFloat("CarPosZ", carSpawn.z) : carSpawn.z;
            Vector3 loadedPosCar = WorldSpawns.NotUnderground(new Vector3(posX1, posY1, posZ1), carSpawn);
            carTransform.position = loadedPosCar;

            float rotX = valid ? GameSave.GetFloat("CarRotX", 0f) : 0f;
            float rotY = valid ? GameSave.GetFloat("CarRotY", 0f) : 0f;
            float rotZ = valid ? GameSave.GetFloat("CarRotZ", 0f) : 0f;
            float rotW = valid ? GameSave.GetFloat("CarRotW", 1f) : 1f;
            Quaternion loadedRot = new Quaternion(rotX, rotY, rotZ, rotW);
            carTransform.rotation = loadedRot;
        }
    }
   

}

