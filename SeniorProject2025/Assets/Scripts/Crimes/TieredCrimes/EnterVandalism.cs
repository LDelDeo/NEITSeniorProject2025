using UnityEngine;

public class EnterVandalism : MonoBehaviour
{
    public GameObject[] enemies;
    public GameObject exclamationPoint;
    public bool crimeFoughtCorrectly = true;

    private CrimeCompletion crimeCompletion;

    private void Start()
    {
        crimeCompletion = FindFirstObjectByType<CrimeCompletion>();
    }

    private void Update()
    {
        if (CrimeUtils.AnyAlive(enemies))
            return;

        if (crimeFoughtCorrectly)
        {
            crimeCompletion.CrimeStopped(crimeCompletion.tierTwoXP, crimeCompletion.tierTwoCredits, false, 2, gameObject);
            SteamAchievementsManager.Unlock("tierTwoCrime");
        }
        else
        {
            crimeCompletion.CrimeStopped(crimeCompletion.failedXP, crimeCompletion.failedCredits, true, 2, gameObject); // No payout, done wrong
        }

        Destroy(exclamationPoint);
        Destroy(gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        foreach (Transform child in transform)
        {
            MeleeHumanEnemy melee = child.GetComponent<MeleeHumanEnemy>();
            if (melee != null)
                melee.BecomeHostile();
        }
    }
}
