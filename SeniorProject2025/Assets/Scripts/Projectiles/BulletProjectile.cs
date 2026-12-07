using UnityEngine;

public class BulletProjectile : MonoBehaviour
{
    [Tooltip("Seconds before a bullet that missed is cleaned up")]
    public float lifetime = 5f;

    private RangedHumanEnemy owner;
    private bool hasDealtDamage = false;

    public void SetOwner(RangedHumanEnemy human)
    {
        owner = human;
    }

    private void Start()
    {
        // Missed bullets used to fly forever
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
