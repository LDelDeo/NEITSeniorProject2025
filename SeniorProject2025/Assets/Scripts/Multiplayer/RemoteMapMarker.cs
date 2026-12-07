using UnityEngine;

/// <summary>
/// A teammate's arrow on the minimap and the big map.
///
/// It's a copy of your own map marker (same sprite, layer and size) tinted with the teammate's
/// colour, so it shows up on both map cameras with no extra setup. It follows the teammate and
/// matches your marker's size when the big map is opened or closed.
/// </summary>
public class RemoteMapMarker : MonoBehaviour
{
    // Same height the local marker uses (MapMarkerFollow), a hair lower so yours draws on top
    private const float MarkerHeight = 20.9f;

    private NetworkPlayer player;
    private Transform localMarker;

    public static RemoteMapMarker Create(NetworkPlayer player)
    {
        PlayerMap map = LocalPlayer.Map;
        if (map == null || map.playerMapMarker == null)
            return null;

        GameObject original = map.playerMapMarker;
        GameObject copy = Instantiate(original);
        copy.name = "MapMarker " + player.DisplayName;

        // Keep only the visuals; the scripts on the original follow *you*
        foreach (MapMarkerFollow follow in copy.GetComponentsInChildren<MapMarkerFollow>(true))
            Destroy(follow);
        foreach (MinimapIcon icon in copy.GetComponentsInChildren<MinimapIcon>(true))
            Destroy(icon);
        foreach (Animator anim in copy.GetComponentsInChildren<Animator>(true))
            Destroy(anim);

        foreach (SpriteRenderer sr in copy.GetComponentsInChildren<SpriteRenderer>(true))
        {
            sr.color = player.SlotColor;
            sr.sortingOrder -= 1;
        }

        RemoteMapMarker marker = copy.AddComponent<RemoteMapMarker>();
        marker.player = player;
        marker.localMarker = original.transform;
        marker.LateUpdate();
        return marker;
    }

    void LateUpdate()
    {
        if (player == null)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 p = player.transform.position;
        transform.SetPositionAndRotation(
            new Vector3(p.x, MarkerHeight, p.z),
            Quaternion.Euler(90f, player.transform.eulerAngles.y, 0f));

        if (localMarker != null)
            transform.localScale = localMarker.localScale;
    }
}
