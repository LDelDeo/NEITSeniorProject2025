using UnityEngine;

public class EnterGraffiti : MonoBehaviour
{
    public GameObject[] artist;
    public GameObject exclamationPoint;
    public bool crimeFoughtCorrectly = true;

    private CrimeCompletion crimeCompletion;

    private void Start()
    {
        crimeCompletion = FindFirstObjectByType<CrimeCompletion>();
    }

    private void Update()
    {
        if (CrimeUtils.AnyAlive(artist))
            return;

        if (crimeFoughtCorrectly)
        {
            crimeCompletion.CrimeStopped(crimeCompletion.tierOneXP, crimeCompletion.tierOneCredits, false, 1, gameObject);
            CrimeUtils.IncrementTier1Completed();
        }
        else
        {
            crimeCompletion.CrimeStopped(crimeCompletion.failedXP, crimeCompletion.failedCredits, true, 1, gameObject); // No payout, done wrong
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
            GoblinGraffitiEnemy goblin = child.GetComponent<GoblinGraffitiEnemy>();
            if (goblin != null)
                goblin.BecomeSpooked();
        }
    }
}
