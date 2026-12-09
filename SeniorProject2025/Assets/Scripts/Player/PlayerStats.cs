using UnityEngine;

public class PlayerStats : MonoBehaviour
{
    [Header("Damage")]
    public float playerRangedDamage = 1f;
    public float playerMeleeDamage = 1f;

    [Header("Range")]
    public float playerRangedRange = 10f;
    public float playerMeleeRange = 2f;

    [Header("Health")]
    public float maxHealth = 200f;
    public float health;

    [Header("Ammo")]
    public int bullets = 16;

    [Header("Shield")]
    public bool isBlocking = false;
    public bool canBlock = true;
    public float shieldUpTime = 3f;
    public float shieldDownTime = 3f;
    public bool isShieldCooldown = false;
    public int blockAmt = 0;
    public int maxBlockAmt = 3;

    [Header("Respawn")]
    public bool isRespawning = false;

    [Header("Upgrades")]
    public int UpgradesAvailable = 0;

    void Awake()
    {
        LocalPlayer.Register(this);
        maxHealth = UpgradeLevels.MaxHealth(UpgradeLevels.HealthLevel); // max health upgrade
        raceStatsOn = Races.StatsActive;
    }

    // Race health only counts online: going online or offline in this scene redoes max health
    private bool raceStatsOn;

    void Update()
    {
        if (Races.StatsActive == raceStatsOn)
            return;
        raceStatsOn = Races.StatsActive;
        ReloadUpgrades();
    }

    /// <summary>Online, after the upgrade store closes on top of the city: pick up a new max health.</summary>
    public void ReloadUpgrades()
    {
        float newMax = UpgradeLevels.MaxHealth(UpgradeLevels.HealthLevel);
        if (newMax > maxHealth && !isRespawning)
            health += newMax - maxHealth; // the extra health comes filled in
        maxHealth = newMax;
        health = Mathf.Min(health, maxHealth);
    }
}
