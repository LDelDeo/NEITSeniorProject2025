using UnityEngine;
using System.Collections;
using UnityEngine.AI;

public class MeleeHumanEnemy : MonoBehaviour
{
    [Header("Enemy Values")]
    private float health;
    // Tier 2 enemy: tougher than before (like the tier 3 orcs), so baton and health upgrades matter.
    // A base baton needs 12 hits, level 3 needs 3, a fully upgraded baton (11x) needs 2 (was 9 health).
    private float maxHealth = 12f;
    private float attackDamage = 25.0f; // 4 hits with no health upgrades
    private bool isHostile = false;

    [Header("Script & Player Grabs")]
    private PlayerHealth playerHealth;
    private FPShooting fpShooting;
    private GameObject playerTransform;
    private NavMeshAgent agent;
    public GameObject alertIconPrefab;
    private GameObject alertIconInstance;
    public ParticleSystem bloodShed;
    public ParticleSystem bloodSplat;
    private Animator animator;
    public MonoBehaviour crimeScript;

    [Header("Knockback Settings")]
    public float knockbackForce = 6f;
    public float knockbackDuration = 0.2f;
    private bool isKnockedBack = false;

    [Header("Audio Settings")]
    [SerializeField] private AudioSource healthAudioSource;
    [SerializeField] private AudioClip[] takeDamageSound;
    [SerializeField] private AudioClip[] deathSound;

    [Header("Attack Settings")]
    public float attackRange = 1.2f;
    public float attackCooldown = 1.8f;
    private float attackTimer = 0f;
    private bool isAttacking = false;
    private bool canDealDamage = false;

    private void Start()
    {
        health = maxHealth;
        EnemyLook.Apply(gameObject, eyes: true); // random shirt and pants colours (and the eyes this model lacks)
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        playerTransform = LocalPlayer.GameObject;
        playerHealth = LocalPlayer.Health;
        fpShooting = LocalPlayer.Shooting;

        agent.stoppingDistance = attackRange * 0.85f;
    }

    private void Update()
    {
        playerTransform = EnemyTargets.Pick(transform.position, playerTransform); // online: nearest teammate on foot
        if (!isHostile || isKnockedBack || playerTransform == null) return;

        Vector3 playerPos = playerTransform.transform.position;
        EnemyUtils.FaceTowards(transform, playerPos, 5f);

        attackTimer += Time.deltaTime;

        if (Vector3.Distance(transform.position, playerPos) <= attackRange)
        {
            if (!isAttacking && attackTimer >= attackCooldown)
                StartAttack();

            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
        else
        {
            StopAttack();
            FollowPlayer();
        }
    }

    // Shooting this enemy fails whichever crime it belongs to (Assault or Vandalism)
    public void ReportImproperKill()
    {
        if (crimeScript is EnterAssault assault)
            assault.crimeFoughtCorrectly = false;
        else if (crimeScript is EnterVandalism vandalism)
            vandalism.crimeFoughtCorrectly = false;
    }

    private void FollowPlayer()
    {
        if (agent.enabled && !agent.pathPending && playerTransform != null)
        {
            agent.SetDestination(playerTransform.transform.position);
            animator.SetTrigger("isMoving");
        }
    }

    private void StartAttack()
    {
        isAttacking = true;
        attackTimer = 0f;
        if (animator != null)
            animator.SetBool("isAttacking", true);
    }

    private void StopAttack()
    {
        if (isAttacking)
        {
            isAttacking = false;
            if (animator != null)
                animator.SetBool("isAttacking", false);
        }

        if (agent.enabled && playerTransform != null)
            agent.isStopped = false;
    }

    public void BecomeHostile()
    {
        isHostile = true;

        if (alertIconInstance == null)
            alertIconInstance = EnemyUtils.SpawnAlertIcon(alertIconPrefab, transform);
    }

    public void DealDamage()
    {
        DealDamageTo(playerTransform);
    }

    // Online the host's enemies can hit any player; a teammate is hurt on their own machine
    public void DealDamageTo(GameObject target)
    {
        EnemyTargets.Damage(target, attackDamage, playerHealth, transform.position);
    }

    // Called via animation event (beginning of punch wind-up)
    public void EnableDamageWindow()
    {
        if (EnemySync.IsPuppetEnemy(this)) return; // online, the host's copy does the hitting
        canDealDamage = true;
    }

    // Called via animation event (at impact frame)
    public void TryDealDamage()
    {
        if (EnemySync.IsPuppetEnemy(this)) return; // online, the host's copy does the hitting
        if (!canDealDamage || playerTransform == null) return;

        float distance = Vector3.Distance(transform.position, playerTransform.transform.position);
        if (distance <= attackRange + 0.2f)
            DealDamage();

        canDealDamage = false;
    }

    // Guns kill humans instantly
    public void TakeDamageFromGun()
    {
        bloodShed.Play();
        bloodSplat.Play();
        Die();
    }

    public void TakeDamageFromBaton(float damageToTake)
    {
        health -= damageToTake;
        bloodShed.Play();
        bloodSplat.Play();
        isHostile = true;

        if (health <= 0)
        {
            Die();
            return;
        }

        fpShooting.Hitmarker();
        EnemyUtils.PlayRandomReplacing(healthAudioSource, takeDamageSound);
        StartCoroutine(ApplyKnockback(EnemySync.HitFrom(transform))); // pushed away from whoever hit it
    }

    private void Die()
    {
        GetComponent<NPCRagdoll>().Die();
        gameObject.tag = "Untagged";
        if (alertIconInstance != null)
            Destroy(alertIconInstance);

        fpShooting.Deathmarker();
        EnemyUtils.PlayRandom(healthAudioSource, deathSound);

        Destroy(this);
    }

    private IEnumerator ApplyKnockback(Vector3 hitFrom)
    {
        isKnockedBack = true;
        yield return EnemyUtils.Knockback(transform, agent, hitFrom, knockbackForce, knockbackDuration);
        isKnockedBack = false;
    }
}
