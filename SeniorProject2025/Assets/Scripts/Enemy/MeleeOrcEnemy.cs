using UnityEngine;
using UnityEngine.AI;
using System.Collections;

public class MeleeOrcEnemy : MonoBehaviour
{
    [Header("Enemy Values")]
    private float health;
    // Tier 3 enemy: tough on purpose, so damage and max health upgrades matter.
    // Base gun damage needs 18 hits; a fully upgraded gun (6x) needs 3.
    private float maxHealth = 18f;
    private float attackDamage = 50.0f; // 4 hits with no health upgrades, 10 at max health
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

    [Header("Knockback Settings")]
    public float knockbackForce = 5f;
    public float knockbackDuration = 0.2f;
    private bool isKnockedBack = false;

    [Header("Audio Settings")]
    [SerializeField] private AudioSource healthAudioSource;
    [SerializeField] private AudioClip[] takeDamageSound;
    [SerializeField] private AudioClip[] deathSound;

    [Header("Attack Settings")]
    public float attackRange = 1.3f;
    public float attackCooldown = 2.0f;
    private bool canDealDamage = false;
    private float attackTimer = 0f;
    private bool isAttacking = false;

    private void Start()
    {
        health = maxHealth;
        EnemyLook.Apply(gameObject); // random shirt and pants colours
        animator = GetComponentInChildren<Animator>();
        agent = GetComponent<NavMeshAgent>();
        playerTransform = LocalPlayer.GameObject;
        playerHealth = LocalPlayer.Health;
        fpShooting = LocalPlayer.Shooting;

        agent.stoppingDistance = attackRange * 0.85f;
    }

    private void Update()
    {
        playerTransform = EnemyTargets.Pick(transform.position, playerTransform); // online: nearest teammate on foot
        if (!isHostile && playerTransform != null && Notices(playerTransform.transform.position))
            BecomeHostile();
        if (playerTransform == null || isKnockedBack || !isHostile)
            return;

        Vector3 playerPos = playerTransform.transform.position;
        EnemyUtils.FaceTowards(transform, playerPos, 5f);

        attackTimer += Time.deltaTime;

        if (Vector3.Distance(transform.position, playerPos) <= attackRange)
        {
            if (!isAttacking && attackTimer >= attackCooldown)
                StartAttack();

            agent.isStopped = true;
            agent.velocity = Vector3.zero;

            animator.SetBool("isMoving", false);
        }
        else
        {
            StopAttack();
            FollowPlayer();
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

    private void FollowPlayer()
    {
        if (agent.enabled && !agent.pathPending && playerTransform != null)
        {
            agent.SetDestination(playerTransform.transform.position);
            animator.SetBool("isMoving", true);
        }
    }

    // Melee orcs used to wait until you stepped into the crime's trigger (right on top of them).
    // Now they notice you on foot from further off, if they can see you.
    private const float NoticeRange = 20f;
    private float noticeTimer;

    private bool Notices(Vector3 target)
    {
        if ((noticeTimer -= Time.deltaTime) > 0f) return false;
        noticeTimer = 0.25f;
        Vector3 eye = transform.position + Vector3.up * 1.6f;
        Vector3 to = target + Vector3.up * 1.2f - eye;
        if (to.sqrMagnitude > NoticeRange * NoticeRange) return false;
        EnterCarScript car = LocalPlayer.Car;
        if (car != null && car.isInCar && target == LocalPlayer.Transform.position) return false; // not while you drive past
        foreach (RaycastHit h in Physics.RaycastAll(eye, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (h.rigidbody == null && !h.transform.IsChildOf(transform) && h.collider.GetComponentInParent<CharacterController>() == null)
                return false; // a wall in the way
        return true;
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

    // Orcs can only be hurt by the gun
    public void TakeDamage(float damageToTake)
    {
        health -= damageToTake;
        bloodShed.Play();
        bloodSplat.Play();
        isHostile = true;

        if (health <= 0)
        {
            gameObject.tag = "Untagged";
            EnemyUtils.PlayRandom(healthAudioSource, deathSound);
            fpShooting.Deathmarker();
            if (alertIconInstance != null)
                Destroy(alertIconInstance);
            GetComponent<NPCRagdoll>().Die();
            Destroy(this);
            return;
        }

        fpShooting.Hitmarker();
        EnemyUtils.PlayRandomReplacing(healthAudioSource, takeDamageSound);
        StartCoroutine(ApplyKnockback(EnemySync.HitFrom(transform))); // pushed away from whoever hit it
    }

    private IEnumerator ApplyKnockback(Vector3 hitFrom)
    {
        isKnockedBack = true;
        yield return EnemyUtils.Knockback(transform, agent, hitFrom, knockbackForce, knockbackDuration);
        isKnockedBack = false;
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
}
