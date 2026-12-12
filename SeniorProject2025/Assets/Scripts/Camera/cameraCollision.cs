using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Keeps the car camera out of walls. When something comes between the car and the camera the
/// camera moves in at once, and when the way clears it eases back out instead of jumping. (It used to
/// snap in and out every frame while backing into a building, so the view shook.)
/// </summary>
[DefaultExecutionOrder(10000)]
public class cameraCollision : MonoBehaviour
{
    public Transform target;
    public float radius = 0.6f;
    public LayerMask collideAgainst;
    public float skin = 0.05f;

    private const float EaseOutSpeed = 4f;   // metres a second back out once the way is clear
    private const float MinDistance = 1.2f;  // never right inside the car

    CinemachineCamera vcam;
    private float current = -1f;
    private static readonly RaycastHit[] hits = new RaycastHit[16];

    void Awake()
    {
        vcam = GetComponent<CinemachineCamera>();
        if (target == null && vcam != null)
            target = vcam.Target.TrackingTarget;
    }

    void LateUpdate()
    {
        if (target == null) return;

        Vector3 desired = transform.position; // where Cinemachine put it this frame
        Vector3 origin = target.position;
        Vector3 dir = desired - origin;
        float dist = dir.magnitude;
        if (dist <= Mathf.Epsilon) return;
        dir /= dist;

        // The nearest solid thing in the way that isn't the car itself (or anything moving)
        float allowed = dist;
        int n = Physics.SphereCastNonAlloc(origin, radius, dir, hits, dist, collideAgainst, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = hits[i];
            if (h.distance <= 0f || h.collider.transform.IsChildOf(target.root) || h.rigidbody != null && !h.rigidbody.isKinematic)
                continue;
            allowed = Mathf.Min(allowed, h.distance - skin);
        }
        allowed = Mathf.Clamp(allowed, Mathf.Min(MinDistance, dist), dist);

        if (current < 0f || allowed < current)
            current = allowed;                       // in at once: never see through the wall
        else
            current = Mathf.MoveTowards(current, allowed, EaseOutSpeed * Time.deltaTime);

        if (current < dist - 0.001f)
            transform.position = origin + dir * current;
    }

    void OnDisable() => current = -1f;
}
