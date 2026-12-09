using UnityEngine;
using UnityEngine.AI;
using TMPro;
using System.Collections;

public class GoblinGraffitiEnemy : MonoBehaviour
{
    [Header("Running Away")]
    private GameObject policeOfficer;
    private NavMeshAgent agent;
    private bool isSpooked = false;
    public bool hasBeenCaught = false;
    private float runDistance = 10f;
    public TMP_Text pressE;
    public bool canBeCuffed = false;

    [Header("Enemy Values")]
    private float health;
    private float maxHealth = 1f;

    [Header("Script & Player Grabs")]
    private FPShooting fpShooting;
    public GameObject alertIconPrefab;
    private GameObject alertIconInstance;
    public ParticleSystem bloodShed;
    private EnterCarScript enterCarScript;
    public Animator anim;
    public GoblinGraffitiSprayPaint sprayPaint;

    [Header("Knockback Settings")]
    public float knockbackForce = 6f;
    public float knockbackDuration = 0.2f;
    private bool isKnockedBack = false;

    [Header("Audio Settings")]
    [SerializeField] private AudioSource healthAudioSource;
    [SerializeField] private AudioClip[] takeDamageSound;
    [SerializeField] private AudioClip[] deathSound;

    private const string HandcuffPrompt = "Press [E] to Handcuff";
    private const float DespawnDelay = 8f;
    private const int EscapeAttempts = 10;

    void Start()
    {
        EnemyLook.Apply(gameObject); // random shirt and pants colours
        agent = GetComponent<NavMeshAgent>();
        enterCarScript = LocalPlayer.Car;
        fpShooting = LocalPlayer.Shooting;
        policeOfficer = LocalPlayer.GameObject;
        FindPrompt();

        health = maxHealth;

        if (!enterCarScript.isInCar && pressE != null)
            pressE.text = "";
    }

    // The handcuff prompt lives on the player HUD, which can be hidden, so look it up again if needed
    private void FindPrompt()
    {
        GameObject pressEObject = GameObject.FindGameObjectWithTag("handcuffText");
        if (pressEObject != null)
            pressE = pressEObject.GetComponent<TMP_Text>();
        HudTheme.TrackPrompt(pressE); // shows as the same E chip as "E to Enter"
    }

    void Update()
    {
        if (pressE == null)
            FindPrompt();

        if (enterCarScript.isInCar || isKnockedBack || hasBeenCaught) return;

        if (isSpooked)
        {
            sprayPaint.StopPainting();

            if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
                RunAway();
        }

        if (!canBeCuffed)
            return;

        if (pressE != null)
            pressE.text = HandcuffPrompt;

        if ((GameInput.Down(GameAction.Interact) && !ChatBox.BlocksKeys))
            GetCaught();
    }

    private void GetCaught()
    {
        // "Untagged" rather than "", which isn't a valid tag
        gameObject.tag = "Untagged";

        hasBeenCaught = true;
        canBeCuffed = false;
        Juice.Tag("ARREST");
        Juice.Arrest(true); // cuff click
        isSpooked = false;
        if (pressE != null)
            pressE.text = "";

        agent.ResetPath();
        agent.velocity = Vector3.zero;
        agent.isStopped = true;

        anim.SetBool("gotCaught", true);
        anim.applyRootMotion = false;

        Collider col = GetComponent<Collider>();
        if (col != null) col.enabled = false;

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.isKinematic = true;
        }

        if (alertIconInstance != null)
            Destroy(alertIconInstance);

        StartCoroutine(Despawn());
    }

    public IEnumerator Despawn()
    {
        yield return new WaitForSeconds(DespawnDelay);
        Destroy(gameObject);
    }

    public void BecomeSpooked()
    {
        if (hasBeenCaught) return;

        isSpooked = true;

        if (alertIconInstance == null)
            alertIconInstance = EnemyUtils.SpawnAlertIcon(alertIconPrefab, transform);
    }

    private void RunAway()
    {
        if (hasBeenCaught) return;

        anim.SetBool("isSpooked", true);

        Vector3 directionAwayFromThreat = (transform.position - policeOfficer.transform.position).normalized;
        Vector3 runToPosition = transform.position + directionAwayFromThreat * runDistance;

        if (!TrySetEscapeDestination(runToPosition, 10f))
            TryRandomEscapeDirection();
    }

    private bool TrySetEscapeDestination(Vector3 target, float sampleRadius)
    {
        if (!NavMesh.SamplePosition(target, out NavMeshHit navHit, sampleRadius, NavMesh.AllAreas))
            return false;

        NavMeshPath path = new NavMeshPath();
        if (!agent.CalculatePath(navHit.position, path) || path.status != NavMeshPathStatus.PathComplete)
            return false;

        agent.SetDestination(navHit.position);
        return true;
    }

    private void TryRandomEscapeDirection()
    {
        for (int i = 0; i < EscapeAttempts; i++)
        {
            Vector3 randomDirection = Random.insideUnitSphere * runDistance;
            randomDirection.y = 0;

            if (TrySetEscapeDestination(transform.position + randomDirection, 5f))
                return;
        }
    }

    public void TakeDamageFromGun()
    {
        if (hasBeenCaught) return;

        bloodShed.Play();
        Die();
    }

    public void TakeDamageFromBaton(float damageToTake)
    {
        if (hasBeenCaught) return;

        health -= damageToTake;
        bloodShed.Play();

        if (!isSpooked)
            BecomeSpooked();

        if (health <= 0)
        {
            Die();
            return;
        }

        fpShooting.Hitmarker();
        EnemyUtils.PlayRandom(healthAudioSource, takeDamageSound);
        StartCoroutine(ApplyKnockback());
    }

    private void Die()
    {
        GetComponent<NPCRagdoll>().Die();
        gameObject.tag = "Untagged";

        if (agent != null && agent.enabled)
        {
            agent.ResetPath();
            agent.velocity = Vector3.zero;
            agent.isStopped = true;
        }

        fpShooting.Deathmarker();
        EnemyUtils.PlayRandom(healthAudioSource, deathSound);

        if (alertIconInstance != null)
            Destroy(alertIconInstance);

        if (pressE != null)
            pressE.text = "";

        Destroy(this);
    }

    private IEnumerator ApplyKnockback()
    {
        isKnockedBack = true;
        yield return EnemyUtils.Knockback(transform, agent, policeOfficer.transform.position, knockbackForce, knockbackDuration);
        isKnockedBack = false;
    }
}
