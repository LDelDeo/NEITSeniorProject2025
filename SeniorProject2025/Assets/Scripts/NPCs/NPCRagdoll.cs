using UnityEngine;
using UnityEngine.AI;

public class NPCRagdoll : MonoBehaviour
{
    private Animator animator;
    private Rigidbody[] ragdollBodies;
    private Collider[] ragdollColliders;
    private Collider rootCollider;
    private NavMeshAgent agent;
    public Collider bodyCollider;
    private bool isDead = false;

    [Header("Death Effects")]
    public AudioSource npcVoiceSource;
    public AudioSource deathSFX;
    public AudioClip[] deathArray;
    public ParticleSystem bloodCloud;
    public ParticleSystem bloodSplat;


    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        // City people (the idle orcs by the gang, walkers) get their own shirt, pants and orc skin
        // colours like crime enemies do, instead of every one of them looking the same
        EnemyLook.Apply(gameObject);

        // Don't pose the skeleton of NPCs nobody can see (state machine + animation events still run)
        if (animator != null && animator.cullingMode == AnimatorCullingMode.AlwaysAnimate)
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        agent = GetComponent<NavMeshAgent>();
        rootCollider = GetComponent<Collider>();
        BodyFit.Fit(gameObject); // the hit capsule fitted to the model (see BodyFit)

        ragdollBodies = GetComponentsInChildren<Rigidbody>();
        ragdollColliders = GetComponentsInChildren<Collider>();

        DisableRagdoll(); 
        StashRagdoll();
    }

    private void DisableRagdoll()
    {
        foreach (var rb in ragdollBodies)
        {
            if (rb != null) rb.isKinematic = true;
        }

        foreach (var col in ragdollColliders)
        {
            if (col != null && col.gameObject != this.gameObject)
                col.enabled = false;
        }

        if (animator != null) animator.enabled = true;
        if (rootCollider != null) rootCollider.enabled = true;
        if (agent != null) agent.enabled = true;
    }
    public Rigidbody GetMainRagdollBody()
    {
        return ragdollBodies.Length > 0 ? ragdollBodies[0] : null;
    }
    public bool IsDead => isDead;

    public void Die()
    {
        // Can be hit again after death (car, bullets); only die once
        if (isDead)
            return;
        isDead = true;
        AmbientSync.PedestrianDied(gameObject); // online: it dies for everyone

        if (npcVoiceSource != null)
        {
            npcVoiceSource.Stop();
            npcVoiceSource.enabled = false;
        }

        if (deathSFX != null && deathArray.Length > 0)
        {
            int rand = Random.Range(0, deathArray.Length);
            deathSFX.PlayOneShot(deathArray[rand], 1.0f);
        }

        if (bloodCloud != null)
            bloodCloud.Play();

        if (bloodSplat != null)
            bloodSplat.Play();

        gameObject.layer = LayerMask.NameToLayer("DeadNpc");

        if (animator != null) animator.enabled = false;
        if (agent != null) agent.enabled = false;
        if (rootCollider != null) rootCollider.enabled = false;
        if (bodyCollider != null) bodyCollider.enabled = false;
        RestoreRagdoll();

        foreach (var rb in ragdollBodies)
        {
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
            }
        }

        // Only the limbs: switching the body's hit capsule back on (it's in this list too) left a big
        // capsule inside the ragdoll's limbs, and the two shoved each other so the body flipped out
        foreach (var col in ragdollColliders)
        {
            if (col != null && col != rootCollider && col != bodyCollider && col.gameObject != gameObject)
            {
                col.enabled = true;
            }
        }

        Destroy(gameObject, 8f);
    }

    // ---------------------------------------------------------------- Ragdoll kept aside
    // A living pedestrian's ragdoll bones (a rigidbody and joint on each limb) did nothing but cost:
    // every walker dragged a dozen rigidbodies through the physics scene each step, about a third of
    // the city's frame time in physics. They're taken off while it's alive and put back when it dies.

    [System.Serializable]
    private struct BodyInfo
    {
        public GameObject go;
        public float mass, drag, angularDrag;
        public RigidbodyInterpolation interpolation;
        public CollisionDetectionMode detection;
        public bool hasJoint;
        public int connectedTo; // index into stash, -1 for none
        public Vector3 anchor, axis, swingAxis, connectedAnchor;
        public bool autoConnect, projection, preprocessing;
        public SoftJointLimit lowTwist, highTwist, swing1, swing2;
        public SoftJointLimitSpring twistSpring, swingSpring;
    }

    // Serialized so copies of a pedestrian (respawns, extra walkers) carry it: their bones were
    // already cleared on the one they were copied from
    [SerializeField, HideInInspector] private BodyInfo[] stash;

    private void StashRagdoll()
    {
        if (stash != null && stash.Length > 0)
            return; // a copy of one already done
        var bodies = new System.Collections.Generic.List<Rigidbody>();
        foreach (Rigidbody rb in ragdollBodies)
            if (rb != null && rb.gameObject != gameObject)
                bodies.Add(rb);
        if (bodies.Count == 0)
            return;
        stash = new BodyInfo[bodies.Count];
        for (int i = 0; i < bodies.Count; i++)
        {
            Rigidbody rb = bodies[i];
            var info = new BodyInfo
            {
                go = rb.gameObject, mass = rb.mass, drag = rb.linearDamping, angularDrag = rb.angularDamping,
                interpolation = rb.interpolation, detection = rb.collisionDetectionMode, connectedTo = -1,
            };
            CharacterJoint j = rb.GetComponent<CharacterJoint>();
            if (j != null)
            {
                info.hasJoint = true;
                info.connectedTo = j.connectedBody != null ? bodies.IndexOf(j.connectedBody) : -1;
                info.anchor = j.anchor; info.axis = j.axis; info.swingAxis = j.swingAxis;
                info.connectedAnchor = j.connectedAnchor; info.autoConnect = j.autoConfigureConnectedAnchor;
                info.projection = j.enableProjection; info.preprocessing = j.enablePreprocessing;
                info.lowTwist = j.lowTwistLimit; info.highTwist = j.highTwistLimit;
                info.swing1 = j.swing1Limit; info.swing2 = j.swing2Limit;
                info.twistSpring = j.twistLimitSpring; info.swingSpring = j.swingLimitSpring;
            }
            stash[i] = info;
        }
        // Any other joint on the model that points at these bodies would block removing them
        foreach (Joint j in GetComponentsInChildren<Joint>(true))
            DestroyImmediate(j);
        foreach (Rigidbody rb in bodies)
            DestroyImmediate(rb);
        var keep = new System.Collections.Generic.List<Rigidbody>();
        foreach (Rigidbody rb in ragdollBodies)
            if (rb != null) keep.Add(rb);
        ragdollBodies = keep.ToArray();
    }

    private void RestoreRagdoll()
    {
        if (stash == null)
            return;
        var made = new Rigidbody[stash.Length];
        for (int i = 0; i < stash.Length; i++)
        {
            if (stash[i].go == null) continue;
            Rigidbody rb = stash[i].go.GetComponent<Rigidbody>();
            if (rb == null) rb = stash[i].go.AddComponent<Rigidbody>();
            rb.mass = stash[i].mass; rb.linearDamping = stash[i].drag; rb.angularDamping = stash[i].angularDrag;
            rb.interpolation = stash[i].interpolation; rb.collisionDetectionMode = stash[i].detection;
            rb.isKinematic = true;
            made[i] = rb;
        }
        for (int i = 0; i < stash.Length; i++)
        {
            if (!stash[i].hasJoint || made[i] == null) continue;
            CharacterJoint j = made[i].gameObject.AddComponent<CharacterJoint>();
            j.autoConfigureConnectedAnchor = stash[i].autoConnect;
            j.connectedBody = stash[i].connectedTo >= 0 ? made[stash[i].connectedTo] : null;
            j.anchor = stash[i].anchor; j.axis = stash[i].axis; j.swingAxis = stash[i].swingAxis;
            if (!stash[i].autoConnect) j.connectedAnchor = stash[i].connectedAnchor;
            j.enableProjection = stash[i].projection; j.enablePreprocessing = stash[i].preprocessing;
            j.lowTwistLimit = stash[i].lowTwist; j.highTwistLimit = stash[i].highTwist;
            j.swing1Limit = stash[i].swing1; j.swing2Limit = stash[i].swing2;
            j.twistLimitSpring = stash[i].twistSpring; j.swingLimitSpring = stash[i].swingSpring;
        }
        var all = new System.Collections.Generic.List<Rigidbody>(ragdollBodies);
        foreach (Rigidbody rb in made) if (rb != null && !all.Contains(rb)) all.Add(rb);
        ragdollBodies = all.ToArray();
        stash = null;
    }
}
