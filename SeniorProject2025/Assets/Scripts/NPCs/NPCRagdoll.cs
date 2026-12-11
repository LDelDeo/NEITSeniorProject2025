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

        // Don't pose the skeleton of NPCs nobody can see (state machine + animation events still run)
        if (animator != null && animator.cullingMode == AnimatorCullingMode.AlwaysAnimate)
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        agent = GetComponent<NavMeshAgent>();
        rootCollider = GetComponent<Collider>();
        BodyFit.Fit(gameObject); // the hit capsule fitted to the model (see BodyFit)

        ragdollBodies = GetComponentsInChildren<Rigidbody>();
        ragdollColliders = GetComponentsInChildren<Collider>();

        DisableRagdoll(); 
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
}