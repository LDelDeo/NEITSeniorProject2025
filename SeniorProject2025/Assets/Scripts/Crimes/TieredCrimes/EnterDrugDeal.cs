using UnityEngine;

public class EnterDrugDeal : MonoBehaviour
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
            crimeCompletion.CrimeStopped(crimeCompletion.tierTwoXP, crimeCompletion.tierTwoCredits, false, 2, gameObject);
        else
            crimeCompletion.CrimeStopped(crimeCompletion.failedXP, crimeCompletion.failedCredits, true, 2, gameObject); // No payout, done wrong

        Destroy(exclamationPoint);
        Destroy(gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        foreach (Transform child in transform)
        {
            RangedHumanEnemy ranged = child.GetComponent<RangedHumanEnemy>();
            if (ranged != null)
                ranged.BecomeHostile();
        }
    }
}
