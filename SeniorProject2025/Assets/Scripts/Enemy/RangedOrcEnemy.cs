using UnityEngine;
using UnityEngine.AI;

public class RangedOrcEnemy : MonoBehaviour
{
    [Header("Enemy Values")]
    private float health;
    // Tier 3 enemy: tough on purpose, so damage and max health upgrades matter.
    // Base gun damage needs 12 hits; a fully upgraded gun (6x) needs 2.
    private float maxHealth = 12f;
    private float attackDamage = 50.0f; // 4 hits with no health upgrades, 10 at max health
    public bool isHostile = false;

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

    [Header("Ranged Attack")]
    public GameObject projectilePrefab; // Assign this in the Inspector
    public Transform firePoint;         // Empty GameObject used as the spawn point
    public float attackRange = 30f;
    public float projectileSpeed = 25f;

    [Header("Audio Settings")]
    [SerializeField] private AudioSource healthAudioSource;
    [SerializeField] private AudioClip[] takeDamageSound;
    [SerializeField] private AudioClip[] deathSound;

    // The orc model faces sideways, so rotate it -90 degrees to look at the player
    private const float ModelYawOffset = -90f;

    private static readonly int IsHostileParam = Animator.StringToHash("isHostile");

    private void Start()
    {
        health = maxHealth;
        EnemyLook.Apply(gameObject); // random shirt and pants colours
        animator = GetComponentInChildren<Animator>();
        agent = GetComponent<NavMeshAgent>();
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
        animator.SetBool(IsHostileParam, isHostile);

        if (!isHostile)
            return;

        if (playerTransform == null)
            CacheReferences();
        playerTransform = EnemyTargets.Pick(transform.position, playerTransform); // online: nearest teammate on foot

        if (playerTransform == null)
            return;

        EnemyUtils.FaceTowards(transform, playerTransform.transform.position, 5f, ModelYawOffset);
        AttackPlayer();
    }

    // Will Attack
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

            // Tracked for the car shop unlock
            int orcsDefeated = GameSave.GetInt("RangedOrcsDefeated", 0);
            GameSave.SetInt("RangedOrcsDefeated", orcsDefeated + 1);

            fpShooting.Deathmarker();

            if (alertIconInstance != null)
                Destroy(alertIconInstance);

            GetComponent<NPCRagdoll>().Die();
            Destroy(this);
            return;
        }

        fpShooting.Hitmarker();
        EnemyUtils.PlayRandomReplacing(healthAudioSource, takeDamageSound);
    }

    // Movement. The boulder throw itself is triggered by the animation (RangedSpawnBoulder)
    private void AttackPlayer()
    {
        if (agent == null || !agent.enabled) return;

        Vector3 playerPos = playerTransform.transform.position;
        bool outOfRange = Vector3.Distance(transform.position, playerPos) > attackRange;
        if ((sightTimer -= Time.deltaTime) <= 0f)
        {
            sightTimer = 0.25f;
            canSee = ClearThrow(playerPos);
        }

        // Walk toward the player if out of range or behind a building, otherwise stand still and throw
        agent.destination = outOfRange || !canSee ? playerPos : transform.position;
    }

    private float sightTimer;
    private bool canSee = true;

    // Nothing solid (a building, a wall, the ground) between the hand and the target
    private bool ClearThrow(Vector3 target)
    {
        Vector3 from = firePoint != null ? firePoint.position : transform.position + Vector3.up * 2f;
        Vector3 to = target + Vector3.up * 1.2f - from;
        foreach (RaycastHit h in Physics.RaycastAll(from, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (h.rigidbody == null && !h.transform.IsChildOf(transform) && h.collider.GetComponentInParent<CharacterController>() == null
                && h.collider.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() == null)
                return false;
        return true;
    }

    public void ShootProjectile()
    {
        if (EnemySync.IsPuppetEnemy(this)) return; // online, the host's copy does the hitting
        if (projectilePrefab == null || firePoint == null)
        {
            Debug.LogWarning("Projectile Prefab or FirePoint not assigned!");
            return;
        }

        if (playerTransform == null || !canSee)
            return; // no throwing through buildings

        GameObject projectile = Instantiate(projectilePrefab, firePoint.position, Quaternion.identity);
        if (projectile.TryGetComponent(out Rigidbody rb))
        {
            rb.linearVelocity = Lob(firePoint.position, EnemyTargets.AimPoint(playerTransform), rb.useGravity);
            EnemySync.ReportShot(this, firePoint.position, rb.linearVelocity); // teammates see it too
        }

        if (projectile.TryGetComponent(out BoulderProjectile boulder))
            boulder.SetOwner(this); // Pass this enemy as the source of damage
    }

    // A throw that lands on the player: aimed up enough to make up for the boulder falling on the way
    // (aimed straight at them it dropped at their feet), and a little ahead of where they're running
    private Vector3 Lob(Vector3 from, Vector3 target, bool falls)
    {
        Rigidbody body = playerTransform != null ? playerTransform.GetComponentInParent<Rigidbody>() : null;
        Vector3 moving = body != null ? body.linearVelocity : Vector3.zero;
        moving.y = 0f;
        float v = projectileSpeed, g = falls ? -Physics.gravity.y : 0f;
        Vector3 velocity = (target - from).normalized * v;
        for (int pass = 0; pass < 2; pass++)
        {
            Vector3 d = target - from;
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            float h = flat.magnitude;
            if (h < 0.5f || g <= 0f)
                return d.normalized * v;
            float disc = v * v * v * v - g * (g * h * h + 2f * d.y * v * v);
            float angle = disc >= 0f ? Mathf.Atan((v * v - Mathf.Sqrt(disc)) / (g * h)) : Mathf.PI / 4f; // out of reach: as far as it goes
            velocity = flat / h * (v * Mathf.Cos(angle)) + Vector3.up * (v * Mathf.Sin(angle));
            float time = h / Mathf.Max(0.1f, v * Mathf.Cos(angle));
            target += moving * time * (pass == 0 ? 0.6f : 0f); // lead them a bit, once
        }
        return velocity;
    }
}
