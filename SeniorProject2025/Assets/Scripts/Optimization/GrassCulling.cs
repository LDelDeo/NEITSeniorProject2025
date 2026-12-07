using UnityEngine;

/// <summary>
/// Hides grass that's far from the camera.
///
/// The old version used Camera.current (only valid while rendering, so usually null in Update)
/// and turned the whole GameObject off, which also stopped this script, so culled grass could
/// never come back. This version keeps the object active, toggles its renderers instead, and
/// only checks a few times a second (staggered so hundreds of patches don't all check at once).
/// </summary>
public class GrassCulling : MonoBehaviour
{
    public float cullDistance = 50f;

    private const float CheckInterval = 0.25f;

    private Renderer[] renderers;
    private bool isVisible = true;
    private float nextCheckTime;

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        nextCheckTime = Time.time + Random.Range(0f, CheckInterval);
    }

    void Update()
    {
        if (Time.time < nextCheckTime)
            return;
        nextCheckTime = Time.time + CheckInterval;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        float sqrDistance = (transform.position - cam.transform.position).sqrMagnitude;
        bool shouldBeVisible = sqrDistance < cullDistance * cullDistance;

        if (shouldBeVisible == isVisible)
            return;

        isVisible = shouldBeVisible;
        foreach (Renderer r in renderers)
        {
            if (r != null)
                r.enabled = shouldBeVisible;
        }
    }
}
