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
        // You, or (online) a teammate's body
        GameObject target = other.CompareTag("Player") ? LocalPlayer.GameObject : EnemyTargets.RemotePlayerOf(other);
        if (hasDealtDamage || target == null)
            return;

        hasDealtDamage = true;

        if (owner != null) // teammates' copies of a shot have no owner and are just for show
            owner.DealDamageTo(target);

        Destroy(gameObject);
    }
}
