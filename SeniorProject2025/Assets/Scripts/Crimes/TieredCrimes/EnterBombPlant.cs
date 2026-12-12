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
        // The timer turns to face you, like the casino table names
        if (countdownText.GetComponent<BillboardingText>() == null)
            countdownText.gameObject.AddComponent<BillboardingText>();

        crimeCompletion = FindFirstObjectByType<CrimeCompletion>();
        wireCut = TheWireGame();
        playerHealth = LocalPlayer.Health;
    }

    // The wire game the bomb actually opens (Minigames' own): there's more than one WireCut in
    // the scene, and watching another one meant a correct cut was never seen, so the bomb stayed
    // and asked for the wires again and again
    private static WireCut TheWireGame()
    {
        Minigames m = Minigames.Find();
        return m != null && m.cutWireGame != null ? m.cutWireGame : FindFirstObjectByType<WireCut>();
    }

    private int shownSeconds = int.MinValue;

    private const float DefuseRange = 40f;

    private void Update()
    {
        if (timerEnded)
            return;
        if (wireCut == null || wireCut != TheWireGame())
            wireCut = TheWireGame();

        // Defused without the timer having started (e.g. you drove into the area and the trigger
        // never saw you on foot): still this bomb's win, so the win screen shows instead of
        // leaving you stuck with the controls off
        if (!timerStarted)
        {
            if (Defused() && LocalPlayer.Transform != null
                && (LocalPlayer.Transform.position - transform.position).sqrMagnitude < DefuseRange * DefuseRange)
                timerStarted = true;
            else
                return;
        }

        countdownTime -= Time.deltaTime;
        int secondsLeft = Mathf.CeilToInt(countdownTime);
        if (secondsLeft != shownSeconds)
        {
            shownSeconds = secondsLeft;
            countdownText.text = secondsLeft.ToString();
        }

        if (Defused())
        {
            // Consume the result so the next bomb doesn't instantly count as defused
            if (wireCut != null) wireCut.doneCorrectly = false;
            WireCut.LastDefusedAt = -100f;

            crimeCompletion.CrimeStopped(crimeCompletion.tierThreeXP, crimeCompletion.tierThreeCredits, false, 3, gameObject);
            EndCrime();
        }
        else if (countdownTime <= 0f)
        {
            PlayExplosion();
            playerHealth.playerDied();
            EndCrime();
        }
    }

    // A correct cut just now, on the bomb's own wire game or any other copy of it
    private bool Defused() =>
        (wireCut != null && wireCut.doneCorrectly) || (Time.time - WireCut.LastDefusedAt < 3f && LocalPlayer.Transform != null
            && (LocalPlayer.Transform.position - transform.position).sqrMagnitude < DefuseRange * DefuseRange);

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
