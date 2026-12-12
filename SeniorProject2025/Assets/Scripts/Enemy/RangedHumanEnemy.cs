using UnityEngine;
using System.Collections;
using UnityEngine.AI;

public class RangedHumanEnemy : MonoBehaviour
{
    [Header("Enemy Values")]
    private float health;
    // Tier 2 enemy: tougher than before (like the tier 3 orcs), so baton and health upgrades matter.
    // A base baton needs 10 hits, level 4 needs 2, a fully upgraded baton (11x) needs 1 (was 7 health).
    private float maxHealth = 10f;
    private float attackDamage = 30.0f; // 4 hits with no health upgrades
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

    [Header("Knockback Settings")]
    public float knockbackForce = 6f;
    public float knockbackDuration = 0.2f;
    private bool isKnockedBack = false;

    [Header("Ranged Attack")]
    public GameObject projectilePrefab; // Assign this in the Inspector
    public Transform firePoint;         // Empty GameObject used as the spawn point
    public float attackRange = 25f;
    public float projectileSpeed = 20f;
    private float attackCooldown = 2f;
    private float nextAttackTime = 0f;

    [Header("Audio Settings")]
    [SerializeField] private AudioSource healthAudioSource;
    [SerializeField] private AudioClip[] takeDamageSound;
    [SerializeField] private AudioClip[] deathSound;
    [SerializeField] private AudioClip shootSound;

    [Header("Animation")]
    private Animator animator;
    public GameObject pistol;

    // Aim a little to the side while shooting so the pistol lines up with the player
    private const float AttackingYawOffset = -35f;

    private void Start()
    {
        health = maxHealth;
        EnemyLook.Apply(gameObject); // random shirt and pants colours
        animator = GetComponentInChildren<Animator>();
        agent = GetComponent<NavMeshAgent>();
        if (pistol != null) pistol.SetActive(false);
        CacheReferences();
    }

    private void CacheReferences()
    {
        if (playerTransform == null) playerTransform = LocalPlayer.GameObject;
        if (playerHealth == null) playerHealth = LocalPlayer.Health;
        if (fpShooting == null) fpShooting = LocalPlayer.Shooting;
    }

    private void Update()
    {
        if (!isHostile)
            return;

        if (playerTransform == null)
            CacheReferences();
        playerTransform = EnemyTargets.Pick(transform.position, playerTransform); // online: nearest teammate on foot

        FacePlayer();

        if (!isKnockedBack)
            AttackPlayer();
    }

    // Will Attack
    public void BecomeHostile()
    {
        isHostile = true;
        if (pistol != null) pistol.SetActive(true);

        if (alertIconInstance == null)
            alertIconInstance = EnemyUtils.SpawnAlertIcon(alertIconPrefab, transform);
    }

    private void FacePlayer()
    {
        if (playerTransform == null) return;

        bool isAttacking = animator != null && animator.GetBool("isAttacking");
        EnemyUtils.FaceTowards(transform, playerTransform.transform.position, 5f, isAttacking ? AttackingYawOffset : 0f);
    }

    // Dealing & Taking Damage
    public void DealDamage()
    {
        DealDamageTo(playerTransform);
    }

    // Online the host's enemies can hit any player; a teammate is hurt on their own machine
    public void DealDamageTo(GameObject target)
    {
        EnemyTargets.Damage(target, attackDamage, playerHealth, transform.position);
    }

    // Instant death from gun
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
        EnemyUtils.PlayRandom(healthAudioSource, deathSound);
        fpShooting.Deathmarker();
        gameObject.tag = "Untagged";
        if (alertIconInstance != null)
            Destroy(alertIconInstance);

        GetComponent<NPCRagdoll>().Die();
        Destroy(this);
    }

    // Movement and Attacking
    private void AttackPlayer()
    {
        if (playerTransform == null || agent == null || !agent.enabled) return;

        Vector3 playerPos = playerTransform.transform.position;

        // Out of range, or a wall or building in the way: walk closer instead of shooting through it
        bool clearShot = firePoint == null
            || EnemyUtils.CanSee(transform, firePoint.position, playerTransform, EnemyTargets.AimPoint(playerTransform) + Vector3.up * 0.4f);
        if (Vector3.Distance(transform.position, playerPos) > attackRange || !clearShot)
        {
            // Move toward player (unless still finishing a shot)
            if (Time.time >= nextAttackTime)
            {
                agent.isStopped = false;
                agent.destination = playerPos;

                if (animator != null)
                {
                    animator.SetTrigger("isMoving");
                    animator.SetBool("isAttacking", false);
                }
            }
        }
        else
        {
            // Stop and attack. The shot itself is fired by an animation event (ShootProjectile)
            agent.isStopped = true;
            agent.destination = transform.position;

            if (animator != null)
            {
                animator.ResetTrigger("isMoving");
                animator.SetBool("isAttacking", true);
            }

            if (Time.time >= nextAttackTime)
                nextAttackTime = Time.time + attackCooldown;
        }
    }

    // Called by the shooting animation event (RangedHumanDamageEvent)
    public void ShootProjectile()
    {
        if (EnemySync.IsPuppetEnemy(this)) return; // online, the host's copy does the hitting
        if (projectilePrefab == null || firePoint == null)
        {
            Debug.LogWarning("Projectile Prefab or FirePoint not assigned!");
            return;
        }

        if (playerTransform == null)
            return;

        Vector3 aim = EnemyTargets.AimPoint(playerTransform);
        if (!EnemyUtils.CanSee(transform, firePoint.position, playerTransform, aim + Vector3.up * 0.4f))
            return; // the player ducked behind something since the shot was lined up

        GameObject projectile = Instantiate(projectilePrefab, firePoint.position, Quaternion.identity);
        Vector3 direction = (aim - firePoint.position).normalized;
        healthAudioSource.PlayOneShot(shootSound, 1.0f);

        if (projectile.TryGetComponent(out Rigidbody rb))
        {
            rb.linearVelocity = direction * projectileSpeed;
            EnemySync.ReportShot(this, firePoint.position, rb.linearVelocity); // teammates see it too
        }

        if (projectile.TryGetComponent(out BulletProjectile bullet))
            bullet.SetOwner(this, transform); // Pass this enemy as the source of damage
    }

    private IEnumerator ApplyKnockback(Vector3 hitFrom)
    {
        isKnockedBack = true;
        yield return EnemyUtils.Knockback(transform, agent, hitFrom, knockbackForce, knockbackDuration);
        isKnockedBack = false;
    }
}
