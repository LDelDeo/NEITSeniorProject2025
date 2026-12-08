using UnityEngine;

public class EnterArmedRobbery : MonoBehaviour
{
    public GameObject[] enemies;
    public GameObject exclamationPoint;

    private CrimeCompletion crimeCompletion;

    private void Start()
    {
        crimeCompletion = FindFirstObjectByType<CrimeCompletion>();
    }

    private void Update()
    {
        if (CrimeUtils.AnyAlive(enemies))
            return;

        crimeCompletion.CrimeStopped(crimeCompletion.tierThreeXP, crimeCompletion.tierThreeCredits, false, 3, gameObject);

        Destroy(exclamationPoint);
        Destroy(gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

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
