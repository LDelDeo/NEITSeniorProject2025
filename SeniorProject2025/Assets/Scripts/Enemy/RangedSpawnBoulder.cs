using UnityEngine;

public class RangedSpawnBoulder : MonoBehaviour
{
    private RangedOrcEnemy orc;
    public GameObject BoulderGrab;
    public ParticleSystem groundSmash;

    private void Start()
    {
        orc = GetComponentInParent<RangedOrcEnemy>();
        BoulderGrab.SetActive(false);
    }

    // Animation events
    private void SpawnBoulder()
    {
        if (orc != null) // Removed when the orc dies
            orc.ShootProjectile();
        BoulderGrab.SetActive(false);
    }

    private void GrabbingBoulder()
    {
        BoulderGrab.SetActive(true);
    }

    private void CrackGround()
    {
        groundSmash.Play();
    }
}

