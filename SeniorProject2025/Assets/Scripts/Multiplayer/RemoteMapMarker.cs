using TMPro;
using UnityEngine;

/// <summary>
/// A teammate's arrow on the minimap and the big map.
///
/// It's a copy of your own map marker (same sprite, layer and size) tinted with the teammate's
/// colour, so it shows up on both map cameras with no extra setup. It follows the teammate and
/// matches your marker's size when the big map is opened or closed. On the big map their name is
/// written above the arrow, so you can tell who's who without going by colour.
/// </summary>
public class RemoteMapMarker : MonoBehaviour
{
    // Same height the local marker uses (MapMarkerFollow), a hair lower so yours draws on top
    private const float MarkerHeight = 20.9f;

    private NetworkPlayer player;
    private Transform localMarker;
    private SpriteRenderer sprite;

    // Name label (big map only): flat on the map, upright for the map camera, above the arrow
    private TextMeshPro label;
    private string shownName;
    private Camera mapCamera;
    private float nextCameraSearch;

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
        marker.sprite = copy.GetComponentInChildren<SpriteRenderer>(true);
        marker.MakeLabel(copy.layer);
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

        UpdateLabel(p);
    }

    void OnDestroy()
    {
        if (label != null)
            Destroy(label.gameObject);
    }

    private void MakeLabel(int layer)
    {
        var go = new GameObject("MapName " + player.DisplayName);
        go.layer = layer; // the map marker layer: only the map cameras draw it
        label = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = MultiplayerUIStyle.Current.mainFont;
        if (font != null)
            label.font = font;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Bottom;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.pivot = new Vector2(0.5f, 0f);
        label.color = player.SlotColor;
        label.outlineWidth = 0.3f;
        label.outlineColor = new Color32(0, 0, 0, 255);
        if (sprite != null)
            go.GetComponent<MeshRenderer>().sortingOrder = sprite.sortingOrder + 2;
        go.SetActive(false);
    }

    private void UpdateLabel(Vector3 playerPosition)
    {
        if (label == null)
            return;
        PlayerMap map = LocalPlayer.Map;
        bool show = map != null && map.isMapOpen;
        if (label.gameObject.activeSelf != show)
            label.gameObject.SetActive(show);
        if (!show)
            return;

        string name = player.DisplayName;
        if (name != shownName)
        {
            shownName = name;
            label.text = name;
        }

        // The map camera looks straight down; "up" on the map is its up direction on the ground
        if (mapCamera == null && Time.unscaledTime >= nextCameraSearch)
        {
            nextCameraSearch = Time.unscaledTime + 1f;
            mapCamera = FindMapCamera(gameObject.layer);
        }
        // Faces the map camera exactly (so it reads upright on screen), centred over the arrow's
        // middle (the sprite's own centre, not the player's position)
        Quaternion facing = mapCamera != null ? mapCamera.transform.rotation : Quaternion.Euler(90f, 0f, 0f);
        Vector3 screenUp = facing * Vector3.up;
        screenUp.y = 0f;
        screenUp = screenUp.sqrMagnitude > 0.0001f ? screenUp.normalized : Vector3.forward;

        // Sized from the arrow, so it scales with the map like the arrow does
        Bounds sb = sprite != null ? sprite.bounds : new Bounds(playerPosition, Vector3.one * transform.localScale.x);
        // (its own size, not the box around it, which grows as the arrow turns)
        float arrow = sprite != null && sprite.sprite != null
            ? Mathf.Max(sprite.sprite.bounds.size.x, sprite.sprite.bounds.size.y) * Mathf.Abs(sprite.transform.lossyScale.x)
            : Mathf.Max(sb.size.x, sb.size.z);
        arrow = Mathf.Max(arrow, 1f);
        label.fontSize = arrow * 1.1f; // small: a name tag, not a headline
        label.rectTransform.sizeDelta = new Vector2(arrow * 12f, arrow);

        Vector3 centre = new Vector3(sb.center.x, MarkerHeight + 0.2f, sb.center.z);
        Vector3 above = centre + screenUp * (arrow * 0.5f + arrow * 0.08f); // just over the arrow's top edge
        label.transform.SetPositionAndRotation(above, facing);
    }

    internal static Camera FindMapCamera(int layer)
    {
        Camera best = null;
        foreach (Camera cam in Camera.allCameras)
        {
            if ((cam.cullingMask & (1 << layer)) == 0)
                continue;
            if (cam.name == "MapCamera")
                return cam; // the big map's own camera
            if (!cam.orthographic)
                continue;
            if (best == null || cam.orthographicSize > best.orthographicSize)
                best = cam; // the big map zooms out further than the minimap
        }
        return best;
    }
}
