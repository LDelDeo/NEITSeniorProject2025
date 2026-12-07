using UnityEngine;
using TMPro;

public class EnterBombPlant : MonoBehaviour
{
    public GameObject[] enemies;
    public GameObject exclamationPoint;
    public AudioSource explosion;

    [Header("Bomb Countdown")]
    public TMP_Text countdownText;
    private float countdownTime = 60f;
    private bool timerStarted = false;
    private bool timerEnded = false;

    private CrimeCompletion crimeCompletion;
    private WireCut wireCut;
    private PlayerHealth playerHealth;

    private void Start()
    {
        countdownText.text = "";

        crimeCompletion = FindFirstObjectByType<CrimeCompletion>();
        wireCut = FindFirstObjectByType<WireCut>();
        playerHealth = FindFirstObjectByType<PlayerHealth>();
    }

    private int shownSeconds = int.MinValue;

    private void Update()
    {
        if (!timerStarted || timerEnded)
            return;

        countdownTime -= Time.deltaTime;
        int secondsLeft = Mathf.CeilToInt(countdownTime);
        if (secondsLeft != shownSeconds)
        {
            shownSeconds = secondsLeft;
            countdownText.text = secondsLeft.ToString();
        }

        if (wireCut != null && wireCut.doneCorrectly)
        {
            // Consume the result so the next bomb doesn't instantly count as defused
            wireCut.doneCorrectly = false;

            crimeCompletion.CrimeStopped(crimeCompletion.tierThreeXP, crimeCompletion.tierThreeCredits, false, 3);
            EndCrime();
        }
        else if (countdownTime <= 0f)
        {
            PlayExplosion();
            playerHealth.playerDied();
            EndCrime();
        }
    }

    private void EndCrime()
    {
        timerEnded = true;
        Destroy(exclamationPoint);
        Destroy(gameObject);
    }

    // The AudioSource lives on this prefab, which is destroyed straight away,
    // so play a detached copy of the clip or the sound gets cut off
    private void PlayExplosion()
    {
        if (explosion == null || explosion.clip == null)
            return;

        AudioSource.PlayClipAtPoint(explosion.clip, Camera.main != null ? Camera.main.transform.position : transform.position, explosion.volume);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        timerStarted = true;

        foreach (Transform child in transform)
        {
            MeleeOrcEnemy melee = child.GetComponent<MeleeOrcEnemy>();
            if (melee != null)
                melee.BecomeHostile();

            RangedOrcEnemy ranged = child.GetComponent<RangedOrcEnemy>();
            if (ranged != null)
                ranged.BecomeHostile();
        }
    }
}
