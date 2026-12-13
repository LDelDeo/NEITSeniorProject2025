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

    private Vector3 last;
    private Rigidbody body;

    private void Start()
    {
        // Missed boulders used to live forever
        Destroy(gameObject, lifetime);
    }

    // It's a trigger, so it used to fly straight through buildings: sweep its path each step and stop
    // it on anything solid that isn't a person (players have a rigidbody, people a NavMeshAgent)
    private void OnEnable()
    {
        last = transform.position;
        body = GetComponent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        Vector3 now = body != null ? body.position : transform.position;
        Vector3 step = now - last;
        float len = step.magnitude;
        if (len > 0.001f)
            foreach (RaycastHit h in Physics.RaycastAll(last, step / len, len, ~0, QueryTriggerInteraction.Ignore))
                if (h.rigidbody == null && h.collider.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() == null
                    && h.collider.GetComponentInParent<CharacterController>() == null
                    && (owner == null || !h.transform.IsChildOf(owner.transform)))
                {
                    Destroy(gameObject);
                    return;
                }
        last = now;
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
