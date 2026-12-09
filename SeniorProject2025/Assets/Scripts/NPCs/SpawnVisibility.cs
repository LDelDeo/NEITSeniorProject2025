using UnityEngine;

/// <summary>
/// "Could a player see this spot right now?" Used so traffic and pedestrians only appear (and
/// wrecks only disappear) where nobody is looking, so the city refills on its own without things
/// popping in or out in front of you.
///
/// A spot counts as seen if it's close to a player (pop-ins right behind you feel wrong too), or if
/// it's in a player's view and nothing solid (buildings, walls, ground) is in the way. Your own view
/// uses your camera; teammates' views are guessed from which way their officer is facing.
/// </summary>
public static class SpawnVisibility
{
    private const float MinDistance = 25f;   // never closer than this to any player
    private const float ViewDistance = 160f; // further than this is too far to notice
    private const float TeammateHalfFov = 70f;

    private static readonly Plane[] planes = new Plane[6];
    private static int planesFrame = -1;
    private static Camera planesCamera;
    private static int blockMask = -1;

    private static int BlockMask
    {
        get
        {
            if (blockMask == -1)
                blockMask = LayerMask.GetMask("Default", "Buildings", "Wall", "Ground");
            return blockMask;
        }
    }

    /// <summary>True if no player can see something <paramref name="height"/> tall standing at <paramref name="point"/>.</summary>
    /// <param name="ignore">The thing being checked (e.g. a wreck): its own colliders don't count as "in the way".</param>
    public static bool IsHidden(Vector3 point, float height = 2f, float width = 3f, Transform ignore = null)
    {
        Vector3 top = point + Vector3.up * height;

        Camera cam = Camera.main;
        if (cam != null && cam.isActiveAndEnabled)
        {
            Vector3 eye = cam.transform.position;
            float distance = Vector3.Distance(eye, point);
            if (distance < MinDistance)
                return false;
            if (distance < ViewDistance)
            {
                if (planesFrame != Time.frameCount || planesCamera != cam)
                {
                    GeometryUtility.CalculateFrustumPlanes(cam, planes);
                    planesFrame = Time.frameCount;
                    planesCamera = cam;
                }
                var box = new Bounds(point + Vector3.up * (height * 0.5f), new Vector3(width, height, width));
                if (GeometryUtility.TestPlanesAABB(planes, box) && !Blocked(eye, top, ignore) && !Blocked(eye, point + Vector3.up * 0.3f, ignore))
                    return false;
            }
        }

        if (MultiplayerSession.IsOnline)
        {
            foreach (NetworkPlayer p in NetworkPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.IsOwner || !p.InCity.Value)
                    continue;
                Vector3 eye = p.transform.position + Vector3.up * 1.6f;
                Vector3 to = point - eye;
                float distance = to.magnitude;
                if (distance < MinDistance)
                    return false;
                if (distance >= ViewDistance)
                    continue;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                Vector3 facing = p.transform.forward;
                facing.y = 0f;
                if (Vector3.Angle(facing, flat) < TeammateHalfFov && !Blocked(eye, top, ignore))
                    return false;
            }
        }
        return true;
    }

    private static readonly RaycastHit[] hits = new RaycastHit[16];

    private static bool Blocked(Vector3 from, Vector3 to, Transform ignore)
    {
        if (ignore == null)
            return Physics.Linecast(from, to, BlockMask, QueryTriggerInteraction.Ignore);

        // A wreck's own body is on Default and used to "block" the view of itself, so it counted as
        // hidden and vanished in plain sight. Only other things count, and
        // not the car it crashed into either.
        Vector3 dir = to - from;
        int count = Physics.RaycastNonAlloc(from, dir.normalized, hits, dir.magnitude, BlockMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!hits[i].transform.IsChildOf(ignore) && hits[i].transform.GetComponentInParent<NPCCarRoute>() == null)
                return true;
        return false;
    }
}
