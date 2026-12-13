using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerHealth : MonoBehaviour
{
    [Header("Script Grabs")]
    public PlayerStats playerStats;
    public FPShooting fpsShooting;
    public FPController fPController;
    public Rigidbody rb;

    [Header("Health Effects")]
    public TMP_Text HealthText;
    public Image bloodSplatter;
    private float previousHealth;
    private float flashAlpha = 1f;
    private float flashDuration = 0.2f;
    private float flashTimer = 0f;

    [Header("Shield UI")]
    public Image[] shieldIcons;
    public GameObject shieldObject;

    [Header("Stim Shot")]
    public Animator stimAnim;
    public GameObject stimObject;
    public Image stimCooldownIcon;
    public TMP_Text stimStatus;
    private Color originalTextColor;
    private float stimCooldownTime = 30f;
    private float currentStimCooldown = 0f;
    private bool isStimReady = true;
    private float stimShotAnimTime = 0.75f;
    public Animator stimStunAnim;
    private Coroutine healRoutine;

    [Header("Fade & Respawn")]
    public Image fadeImage;
    public float fadeDuration = 1.5f;
    public GameObject car;
    public GameObject player;
    public GameObject medicalBill;

    [Header("Audio")]
    [SerializeField] private AudioSource ShieldAudioSource;
    [SerializeField] private AudioClip blockSound;
    [SerializeField] private AudioSource healthAudioSource;
    [SerializeField] private AudioClip[] takeDamageSound;
    [SerializeField] private AudioClip[] deathSound;
    [SerializeField] private AudioClip stimSound;
    [SerializeField] private AudioClip stimStunned;

    private bool wasBlocking = false;

    // Every crime prefab is tagged with one of these, so respawning can clear them all
    private static readonly string[] CrimeTags =
    {
        "crimeOne", "crimeTwo", "crimeThree", "crimeFour",
        "crimeFive", "crimeSix", "crimeSeven", "crimeEight"
    };

    private const float OnlineRespawnSpacing = 1.5f;

    void Awake()
    {
        LocalPlayer.Register(this);
    }

    void Start()
    {
        // The stim flash is on the HUD, which the big map hides. Without this the flash froze
        // half way (white screen) when the map opened during it: now it carries on where it was.
        if (stimAnim != null)
            stimAnim.keepAnimatorStateOnDisable = true;
        // Same for the white stun fade: getting in a car hides the player HUD, and without this the
        // fade froze white when you got back out
        if (stimStunAnim != null)
            stimStunAnim.keepAnimatorStateOnDisable = true;

        //Health
        playerStats.health = playerStats.maxHealth;
        HealthText.text = "HP: " + Mathf.CeilToInt(playerStats.health);
        previousHealth = playerStats.health;
        flashAlpha = 0f;

        //Shield
        SetShieldIconsVisible(false);

        //Stim
        stimObject.SetActive(false);
        originalTextColor = stimStatus.color;

        // The death fade and hospital bill, in the HUD style
        DeathSkin.Ensure(this);
        AudioTrim.Trim(blockSound); // ready before the first hit
    }

    void Update()
    {
        // Shield Block Stuff
        if (playerStats.isBlocking)
        {
            if (!wasBlocking)
            {
                SetShieldIconsVisible(true);
                ResetShieldIcons(); 
                playerStats.blockAmt = 0;
            }
        }
        else
        {
            if (wasBlocking)
            {
                SetShieldIconsVisible(false);
            }
        }

        wasBlocking = playerStats.isBlocking;

        // Stim Shot Stuff
        if (!isStimReady)
        {
            currentStimCooldown -= Time.deltaTime;
            stimCooldownIcon.fillAmount = 1 - (currentStimCooldown / stimCooldownTime);

            if (currentStimCooldown <= 0)
            {
                isStimReady = true;
                stimCooldownIcon.fillAmount = 1f;
            }

            stimStatus.text = "Recharging";
            stimStatus.color = Color.yellow;
        }
        else
        {
            stimStatus.text = "Ready";
            stimStatus.color = originalTextColor;
        }

        // Q is also the siren key in the car, so only allow the stim while on foot and in control
        bool canUseStim = fpsShooting == null || fpsShooting.enabled;
        if (canUseStim && !playerStats.isBlocking && !playerStats.isRespawning && (GameInput.Down(GameAction.Use) && !ChatBox.BlocksKeys))
        {
            if (isStimReady && playerStats.health < playerStats.maxHealth && playerStats.health > 0)
                StimShot();
        }

        // Blood Splatter Stuff
        bloodSplatterBorder();
    }

    // Blood Splatter
    private void bloodSplatterBorder()
    {
        float currentHealth = playerStats.health;
        float maxHealth = playerStats.maxHealth;
        float healthPercent = currentHealth / maxHealth;

        if (currentHealth < previousHealth)
        {
            flashTimer = flashDuration;
            flashAlpha = 1f; 
        }
      

        if (flashTimer > 0f)
        {
            flashTimer -= Time.deltaTime;
        }
        else
        {
            float targetAlpha = Mathf.Clamp01(1f - healthPercent);
            flashAlpha = Mathf.Lerp(flashAlpha, targetAlpha, Time.deltaTime * 3f);
        }

        Color color = bloodSplatter.color;
        color.a = flashAlpha;
        bloodSplatter.color = color;

        previousHealth = currentHealth;
    }

    // Heal Stuff
    private void UpdateHealthUI()
    {
        if (HealthText != null)
            HealthText.text = "HP: " + Mathf.CeilToInt(playerStats.health);
    }

    public void TakeDamage(float damageToTake)
    {
        // Already dead and fading out: ignore further hits so we don't respawn twice
        if (playerStats.isRespawning)
            return;

        // Online, while a shop or casino game is open you're standing outside it, immune to everything
        if (OnlineOverlay.IsOpen)
            return;

        if (playerStats.isBlocking)
        {
            if (blockSound != null && ShieldAudioSource != null)
                ShieldAudioSource.PlayOneShot(AudioTrim.Trim(blockSound), 5f); // (trimmed: it used to land late)

            playerStats.blockAmt++;
            UpdateShieldIcons();

            if (playerStats.blockAmt >= playerStats.maxBlockAmt)
            {
                if (fpsShooting != null)
                    fpsShooting.Unblock();

                playerStats.blockAmt = 0;
                SetShieldIconsVisible(false);
            }
            return;
        }

        // Not blocking, take damage
        if (playerStats.health > 0)
        {
            PlayRandomClip(takeDamageSound);
            playerStats.blockAmt = 0;
            SetShieldIconsVisible(false);
            playerStats.health = Mathf.Max(0f, playerStats.health - damageToTake);
            Juice.Damaged(); // red arc toward whoever hit you
        }
        UpdateHealthUI();

        if (playerStats.health <= 0)
        {
            playerDied();
            PlayRandomClip(deathSound);
        }
    }

    private void PlayRandomClip(AudioClip[] clips)
    {
        if (clips != null && clips.Length > 0)
            healthAudioSource.PlayOneShot(clips[Random.Range(0, clips.Length)], 1.0f);
    }

    // Player Death
    public void playerDied()
    {
        // Bomb, wrong wire and enemies can all call this; only respawn once
        if (playerStats.isRespawning)
            return;

        // Online, in a shop or casino game: immune (e.g. a teammate's bomb going off)
        if (OnlineOverlay.IsOpen)
            return;

        playerStats.isRespawning = true;

        // Online with a teammate around: down, not out (they can pick you up)
        if (Revive.TryGoDown(this))
            return;
        StartCoroutine(FadeOutAndRespawn());
    }

    /// <summary>Downed: no moving or shooting while you wait for a teammate.</summary>
    public void GoDown()
    {
        fPController.enabled = false;
        fpsShooting.CancelReload();
        fpsShooting.enabled = false;
        rb.linearVelocity = Vector3.zero;
    }

    /// <summary>Nobody came (or you gave up): the normal respawn and medical bill.</summary>
    public void BleedOut()
    {
        StartCoroutine(FadeOutAndRespawn());
    }

    /// <summary>A teammate picked you up: back on your feet with some health.</summary>
    public void GetUp(float healthFraction)
    {
        playerStats.health = Mathf.Max(1f, Mathf.Round(playerStats.maxHealth * healthFraction));
        UpdateHealthUI();
        playerStats.isRespawning = false;
        fPController.enabled = true;
        fpsShooting.enabled = true;
    }

    // Stim Stuff
    private void StimShot()
    {
        // Stim Cooldown Stuff
        isStimReady = false;
        currentStimCooldown = stimCooldownTime;
        stimCooldownIcon.fillAmount = 0f;

        // Stim Animation & Healing Stuff
        shieldObject.SetActive(false);
        stimObject.SetActive(true);
        stimAnim.SetTrigger("stimShot");
        healRoutine = StartCoroutine(PlayerHeal(playerStats.health));
    }

    private IEnumerator PlayerHeal(float healthAtStart)
    {
        yield return new WaitForSeconds(stimShotAnimTime);
        healthAudioSource.PlayOneShot(stimSound, 1.5f);
        stimStunAnim.SetTrigger("Stunned");
        shieldObject.SetActive(true);
        healthAudioSource.PlayOneShot(stimStunned, 2.0f);
        
        // Heals 1 HP every 0.05s instead of all at once, never past max health
        float healthToHeal = playerStats.maxHealth - healthAtStart;
        WaitForSeconds tick = new WaitForSeconds(0.05f);
        for (int healed = 0; healed < healthToHeal && playerStats.health < playerStats.maxHealth; healed++)
        {
            playerStats.health = Mathf.Min(playerStats.health + 1f, playerStats.maxHealth);
            UpdateHealthUI();
            yield return tick;
        }
        stimObject.SetActive(false);
        healRoutine = null;
    }

    // Shield Stuff
    private void UpdateShieldIcons()
    {
        for (int i = 0; i < shieldIcons.Length; i++)
        {
            float alpha = (i >= playerStats.blockAmt) ? 1f : 0.3f;
            Color c = shieldIcons[i].color;
            c.a = alpha;
            shieldIcons[i].color = c;
        }
    }

    private void ResetShieldIcons()
    {
        foreach (Image icon in shieldIcons)
        {
            icon.enabled = true;
            Color c = icon.color;
            c.a = 1f;
            icon.color = c;
        }
    }

    private void SetShieldIconsVisible(bool visible)
    {
        foreach (Image icon in shieldIcons)
        {
            icon.enabled = visible;
        }
    }

    private IEnumerator FadeOutAndRespawn()
    {
        float t = 0f;
        Color c = fadeImage.color;

        // Fade to black
        while (t < fadeDuration)
        {
            t += Time.deltaTime;
            c.a = Mathf.Lerp(0f, 1f, t / fadeDuration);
            fadeImage.color = c;
            yield return null;
        }

        // Reset Mouse
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        // Disable movement & respawn
        CharacterController controller = GetComponent<CharacterController>();
        controller.enabled = false;
        // Online, respawn side by side instead of everyone on the same spot
        transform.position = MultiplayerSession.IsOnline
            ? WorldSpawns.Player + new Vector3(MultiplayerSession.LocalSlot * OnlineRespawnSpacing, 0f, 0f)
            : WorldSpawns.Player;
        controller.enabled = true;

        // Stop any heal in progress so it can't push health past max after the reset
        if (healRoutine != null)
        {
            StopCoroutine(healRoutine);
            healRoutine = null;
            stimObject.SetActive(false);
            shieldObject.SetActive(true);
        }
        isStimReady = true;
        currentStimCooldown = 0;
        stimCooldownIcon.fillAmount = 1f;

        // Reset health
        playerStats.health = playerStats.maxHealth;
        UpdateHealthUI();

        // Reset Mag
        playerStats.bullets = GameSave.GetInt("Bullets", fpsShooting.GetMaxBullets());

        // Reset Shield
        fpsShooting.CancelShieldCooldown();


        // Reset Car Position
        car.transform.position = WorldSpawns.Car + Vector3.up * 2f; // dropped onto the road

        // Destroy Current Crimes
        DestroyAllCrimes();

        // Fade back in
        t = 0f;
        while (t < fadeDuration)
        {
            t += Time.deltaTime;
            c.a = Mathf.Lerp(1f, 0f, t / fadeDuration);
            fadeImage.color = c;
            yield return null;
        }
        playerStats.isRespawning = false;
        MedicalBill bill = FindFirstObjectByType<MedicalBill>(FindObjectsInactive.Include);
        if (bill != null)
            bill.RefreshFee();
        medicalBill.SetActive(true);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        fPController.enabled = false;
        fpsShooting.enabled = false;
        fpsShooting.CancelReload();
        fpsShooting.ResetWeaponState();
    }

    public void DestroyAllCrimes()
    {
        foreach (string crimeTag in CrimeTags)
            DestroyCrime(crimeTag);
    }

    public void DestroyCrime(string crimeTag)
    {
        GameObject crime = GameObject.FindWithTag(crimeTag);
        if (crime != null)
            Destroy(crime);
    }
}
