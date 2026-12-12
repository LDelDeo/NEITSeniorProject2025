using UnityEngine;

/// <summary>
/// A drug dealer's bullet. It stops at walls, buildings and cars (it used to fly straight through
/// them), and looks like a thin glowing tracer along its path instead of a big sphere.
/// </summary>
public class BulletProjectile : MonoBehaviour
{
    [Tooltip("Seconds before a bullet that missed is cleaned up")]
    public float lifetime = 5f;

    private RangedHumanEnemy owner;
    private Transform shooter;
    private bool hasDealtDamage = false;
    private Rigidbody rb;

    private static Material tracer;
    private static readonly RaycastHit[] hits = new RaycastHit[8];

    public void SetOwner(RangedHumanEnemy human, Transform from = null)
    {
        owner = human;
        shooter = from != null ? from : human != null ? human.transform : null;
    }

    private void Start()
    {
        // Missed bullets used to fly forever
        Destroy(gameObject, lifetime);
        rb = GetComponent<Rigidbody>();
        if (rb != null)
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        MakeTracer();
        Face();
    }

    // A thin bright streak with a short fading trail
    private void MakeTracer()
    {
        if (tracer == null)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                tracer = new Material(unlit);
                Color c = new Color(1f, 0.85f, 0.4f);
                if (tracer.HasProperty("_BaseColor")) tracer.SetColor("_BaseColor", c);
                tracer.color = c;
            }
        }
        // Keep the hit box about as big as before, so it hits as often
        Vector3 oldScale = transform.localScale;
        transform.localScale = new Vector3(0.05f, 0.05f, 0.45f);
        if (TryGetComponent(out BoxCollider box))
        {
            Vector3 world = Vector3.Scale(box.size, oldScale);
            box.size = new Vector3(world.x / 0.05f, world.y / 0.05f, Mathf.Max(world.z, 0.45f) / 0.45f);
        }
        if (TryGetComponent(out MeshRenderer mr))
        {
            if (tracer != null) mr.sharedMaterial = tracer;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        TrailRenderer trail = GetComponent<TrailRenderer>();
        if (trail == null)
            trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.08f;
        trail.startWidth = 0.04f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.1f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (tracer != null) trail.sharedMaterial = tracer;
        trail.startColor = new Color(1f, 0.9f, 0.5f, 0.9f);
        trail.endColor = new Color(1f, 0.6f, 0.2f, 0f);
    }

    private void Face()
    {
        if (rb != null && rb.linearVelocity.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(rb.linearVelocity);
    }

    // Look ahead along this step's path: a wall in the way stops it before it can pass through, and
    // you (any part of you, your shield too) in the way is a hit. Your shield and gun have their own
    // colliders, which used to count as a wall: the bullet vanished with no hit and no shield sound.
    private void FixedUpdate()
    {
        if (rb == null)
            return;
        Face();
        Vector3 v = rb.linearVelocity;
        float step = v.magnitude * Time.fixedDeltaTime;
        if (step < 0.0001f)
            return;
        int n = Physics.RaycastNonAlloc(rb.position, v / v.magnitude, hits, step + 0.1f, ~0, QueryTriggerInteraction.Ignore);
        float nearestWall = float.MaxValue, nearestPlayer = float.MaxValue;
        GameObject hitPlayer = null;
        for (int i = 0; i < n; i++)
        {
            GameObject who = PlayerOf(hits[i].collider);
            if (who != null)
            {
                if (hits[i].distance < nearestPlayer) { nearestPlayer = hits[i].distance; hitPlayer = who; }
            }
            else if (hits[i].distance < nearestWall && EnemyUtils.Blocks(hits[i].collider, shooter))
                nearestWall = hits[i].distance;
        }
        if (hitPlayer != null && nearestPlayer <= nearestWall)
            Hit(hitPlayer);
        else if (nearestWall < float.MaxValue)
            Destroy(gameObject);
    }

    // You (or online, a teammate) if this collider is any part of you
    private static GameObject PlayerOf(Collider c)
    {
        if (c == null)
            return null;
        if (c.CompareTag("Player"))
            return LocalPlayer.GameObject;
        Transform me = LocalPlayer.Transform;
        if (me != null && c.transform.IsChildOf(me.root))
            return LocalPlayer.GameObject;
        return EnemyTargets.RemotePlayerOf(c);
    }

    private void OnTriggerEnter(Collider other)
    {
        GameObject target = PlayerOf(other);
        if (target == null)
        {
            // Into a wall or building
            if (EnemyUtils.Blocks(other, shooter))
                Destroy(gameObject);
            return;
        }
        Hit(target);
    }

    private void Hit(GameObject target)
    {
        if (hasDealtDamage)
            return;
        hasDealtDamage = true;

        if (owner != null) // teammates' copies of a shot have no owner and are just for show
            owner.DealDamageTo(target);

        Destroy(gameObject);
    }
}
