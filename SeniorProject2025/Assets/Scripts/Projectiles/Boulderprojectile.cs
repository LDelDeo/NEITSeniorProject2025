using UnityEngine;

public class BoulderProjectile : MonoBehaviour
{
    [Tooltip("Seconds before a boulder that missed is cleaned up")]
    public float lifetime = 5f;

    private RangedOrcEnemy owner;
    private bool hasDealtDamage = false;

    public void SetOwner(RangedOrcEnemy orc)
    {
        owner = orc;
    }

    private void Start()
    {
        // Missed boulders used to live forever
        Destroy(gameObject, lifetime);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasDealtDamage || !other.CompareTag("Player"))
            return;

        hasDealtDamage = true;

        if (owner != null)
            owner.DealDamage();

        Destroy(gameObject);
    }
}
