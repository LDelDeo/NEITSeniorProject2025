using UnityEngine;

public class RangedSpawnBoulder : MonoBehaviour
{
    private RangedOrcEnemy orc;
    private Animator animator;
    public GameObject BoulderGrab;
    public ParticleSystem groundSmash;
    private float checkTimer;

    private void Start()
    {
        orc = GetComponentInParent<RangedOrcEnemy>();
        animator = GetComponent<Animator>();
        if (animator == null) animator = GetComponentInParent<Animator>();
        // The idle pose holds a boulder up on the shoulder: show it, or the arm is raised around nothing
        BoulderGrab.SetActive(InIdle());
    }

    // Back in the idle pose after a throw (or not fighting yet): the boulder is back in hand
    private void Update()
    {
        if ((checkTimer -= Time.deltaTime) > 0f)
            return;
        checkTimer = 0.2f;
        if (orc != null && !BoulderGrab.activeSelf && InIdle()) // (not once it's down)
            BoulderGrab.SetActive(true);
    }

    private bool InIdle()
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            return true;
        if (animator.IsInTransition(0))
            return false;
        AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
        return clips.Length == 0 || clips[0].clip == null || clips[0].clip.name.Contains("Idle");
    }

    // Animation events
    private void SpawnBoulder()
    {
        if (orc != null) // Removed when the orc dies
            orc.ShootProjectile();
        BoulderGrab.SetActive(false);
    }

    private void GrabbingBoulder()
    {
        BoulderGrab.SetActive(true);
    }

    private void CrackGround()
    {
        groundSmash.Play();
    }
}
