using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Your hired officers on the minimap and the big map: a small badge in their tier colour (the
/// police station's badge when it can be found) with their name over it and a line of stats under
/// the name (tier, district, what they're doing).
///
/// On a call they're shown where their car (or they, once out of it) really are. Between calls
/// their squad car cruises the roads of the district they patrol, under the badge.
/// Sized from your own map arrow, so they shrink and grow with it when the big map opens.
/// </summary>
public class OfficerMapMarkers : MonoBehaviour
{
    private const float Height = 20.8f;   // a hair under your own arrow (MapMarkerFollow), so yours draws on top
    private const float PatrolSpeed = 9f; // metres per second along the roads between calls

    private class Marker
    {
        public GameObject root;
        public Transform badge;
        public SpriteRenderer sprite;
        public TextMeshPro glyph, label;
        public string shown;
        public Vector3 at;
        public bool placed;
        public WaypointNode from, to;
        public GameObject car;       // their squad car cruising the district between calls
        public float groundTimer;
        public Vector3 roadNormal = Vector3.up;
        public Light[] red, blue;
    }

    private readonly Marker[] markers = new Marker[PoliceBots.Tiers + 1];
    private float age;
    private Camera mapCamera;
    private float nextCameraSearch;
    private Sprite badgeSprite;
    private Material badgeMaterial;
    private WaypointNode[] nodes;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name == MultiplayerSession.GameScene && FindFirstObjectByType<OfficerMapMarkers>() == null)
            new GameObject("OfficerMapMarkers").AddComponent<OfficerMapMarkers>();
    }

    private void OnDestroy()
    {
        foreach (Marker m in markers)
            if (m != null && m.root != null)
                Destroy(m.root);
        foreach (Marker m in markers)
            if (m != null && m.car != null)
                Destroy(m.car);
    }

    private void LateUpdate()
    {
        // A moment after the city loads, so the minimap's own name shrinking (MinimapLabels) has
        // already picked its labels and leaves these alone: they size themselves
        age += Time.deltaTime;
        if (age < 1f)
            return;
        PlayerMap map = LocalPlayer.Map;
        Transform arrow = map != null && map.playerMapMarker != null ? map.playerMapMarker.transform : null;
        if (arrow == null)
            return;

        if (mapCamera == null && Time.unscaledTime >= nextCameraSearch)
        {
            nextCameraSearch = Time.unscaledTime + 1f;
            mapCamera = RemoteMapMarker.FindMapCamera(arrow.gameObject.layer);
        }
        Quaternion facing = mapCamera != null ? mapCamera.transform.rotation : Quaternion.Euler(90f, 0f, 0f);
        Vector3 screenUp = facing * Vector3.up;
        screenUp.y = 0f;
        screenUp = screenUp.sqrMagnitude > 0.0001f ? screenUp.normalized : Vector3.forward;
        // Your arrow's size on the ground (it doubles when the big map opens)
        SpriteRenderer arrowSprite = arrow.GetComponentInChildren<SpriteRenderer>();
        float size = arrowSprite != null && arrowSprite.sprite != null
            ? Mathf.Max(arrowSprite.sprite.bounds.size.x, arrowSprite.sprite.bounds.size.y) * Mathf.Abs(arrowSprite.transform.lossyScale.x)
            : arrow.localScale.x;
        size = Mathf.Max(1f, size);

        for (int tier = 1; tier <= PoliceBots.Tiers; tier++)
        {
            Marker m = markers[tier];
            bool show = PoliceBots.OnDuty(tier);
            if (!show)
            {
                if (m != null && m.root.activeSelf) m.root.SetActive(false);
                if (m != null && m.car != null) { Destroy(m.car); m.car = null; }
                continue;
            }
            if (m == null)
                m = markers[tier] = Make(tier, arrow.gameObject.layer);
            if (!m.root.activeSelf) m.root.SetActive(true);

            int district = PoliceBots.DistrictOf(tier);
            string doing;
            if (PoliceBotCar.TryFind(tier, out Vector3 real, out bool onScene))
            {
                m.at = real;
                m.placed = true;
                m.from = m.to = null; // back on patrol from wherever the call ends
                doing = onScene ? "ON SCENE" : "RESPONDING";
                if (m.car != null) { Destroy(m.car); m.car = null; } // the call has its own car
            }
            else
            {
                Patrol(m, district);
                DrivePatrolCar(m);
                doing = "PATROLLING";
            }

            // Badge
            float badgeSize = size * 0.62f;
            Vector3 centre = new Vector3(m.at.x, Height, m.at.z);
            m.badge.SetPositionAndRotation(centre, facing);
            if (m.sprite != null && m.sprite.sprite != null)
            {
                Vector3 b = m.sprite.sprite.bounds.size;
                m.badge.localScale = Vector3.one * (badgeSize / Mathf.Max(0.0001f, Mathf.Max(b.x, b.y)));
            }
            else
            {
                m.badge.localScale = Vector3.one;
                m.glyph.fontSize = badgeSize * 2.5f;
                m.glyph.rectTransform.sizeDelta = new Vector2(badgeSize * 2f, badgeSize * 1.4f);
            }

            // Name over the badge, stats under the name
            string text = PoliceBots.NameOf(tier) + "\n<size=62%><color=#" + ColorUtility.ToHtmlStringRGB(CrimesHud.TierColor(tier)) + ">TIER "
                          + CrimesHud.TierLabel(tier) + "</color>  " + Districts.Names[district].ToUpperInvariant() + "  " + doing + "</size>";
            if (text != m.shown)
            {
                m.shown = text;
                m.label.text = text;
                m.label.ForceMeshUpdate();
            }
            // A name tag: a little smaller on the minimap, which is zoomed right in
            bool bigMap = map.isMapOpen;
            float fontSize = size * (bigMap ? 1.6f : 1.1f);
            if (!Mathf.Approximately(m.label.fontSize, fontSize))
            {
                m.label.fontSize = fontSize;
                m.label.rectTransform.sizeDelta = new Vector2(size * 8f, size * 0.35f);
                m.label.ForceMeshUpdate();
            }
            // The bottom of the text just over the top of the badge (measured from the text itself:
            // the box it sits in doesn't say where the letters end up)
            float under = m.label.textBounds.size.y > 0f ? m.label.textBounds.min.y : 0f;
            // (the badge picture has empty space round it: its drawn top is about 0.2 of its size above the middle)
            float badgeTop = m.sprite != null ? badgeSize * 0.21f : badgeSize * 0.4f;
            Vector3 top = centre + Vector3.up * 0.2f + screenUp * (badgeTop + size * 0.03f);
            m.label.transform.SetPositionAndRotation(top - (facing * Vector3.up) * under, facing);
        }
    }

    // Between calls: drive the district's roads, node to node, never into another district
    // The badge used to cruise with no car in the city, so officers looked invisible. Now their
    // squad car (light bar on, no siren) drives the same roads under the badge.
    private void DrivePatrolCar(Marker m)
    {
        if (!m.placed)
            return;
        if (m.car == null)
        {
            m.car = PoliceBotCar.BuildVisual(out _);
            m.car.name = "PoliceOfficerCar (patrol)";
            foreach (AudioSource a in m.car.GetComponentsInChildren<AudioSource>(true))
                a.enabled = false;
            m.red = m.blue = null;
            m.groundTimer = 0f;
            m.car.transform.position = m.at;
        }
        Transform t = m.car.transform;
        Vector3 p = new Vector3(m.at.x, t.position.y, m.at.z);
        if ((m.groundTimer -= Time.deltaTime) <= 0f)
        {
            m.groundTimer = 0.1f;
            float top = m.at.y;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, top + 4f, p.z), Vector3.down, 14f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (RaycastHit h in hits)
            {
                if (h.rigidbody != null || h.transform.IsChildOf(t) || h.collider.GetComponentInParent<NPCCarRoute>() != null)
                    continue;
                if (h.point.y > top + 1.5f || Vector3.Angle(h.normal, Vector3.up) > 40f)
                    continue;
                if (h.distance < best)
                {
                    best = h.distance;
                    p.y = h.point.y;
                    m.roadNormal = Vector3.Angle(h.normal, Vector3.up) <= 35f ? h.normal : Vector3.up;
                }
            }
            if (best == float.MaxValue)
                p.y = m.at.y;
        }
        Vector3 heading = m.to != null ? m.to.transform.position - m.at : t.forward;
        heading.y = 0f;
        if (heading.sqrMagnitude > 0.01f)
        {
            Vector3 along = Vector3.ProjectOnPlane(heading.normalized, m.roadNormal);
            Quaternion look = along.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(along.normalized, m.roadNormal) : Quaternion.LookRotation(heading);
            t.rotation = Quaternion.RotateTowards(t.rotation, look, 180f * Time.deltaTime);
        }
        t.position = p;
        PoliceBotCar.Flash(t, ref m.red, ref m.blue);
    }

    private void Patrol(Marker m, int district)
    {
        if (nodes == null || nodes.Length == 0)
            nodes = FindObjectsByType<WaypointNode>(FindObjectsSortMode.None);
        if (m.to == null)
        {
            m.from = Nearest(m.placed ? m.at : Districts.BoundsOf(district).center, district);
            m.to = Next(m.from, null, district);
            if (m.from == null)
                return;
            if (!m.placed || Districts.Of(m.at) != district)
                m.at = m.from.transform.position; // starts (or moves to) their own district
            m.placed = true;
        }
        if (m.to == null)
            return;
        Vector3 target = m.to.transform.position;
        m.at = Vector3.MoveTowards(m.at, target, PatrolSpeed * Time.deltaTime);
        if ((m.at - target).sqrMagnitude < 0.25f)
        {
            WaypointNode next = Next(m.to, m.from, district);
            m.from = m.to;
            m.to = next;
        }
    }

    private WaypointNode Nearest(Vector3 p, int district)
    {
        WaypointNode best = null;
        float bestD = float.MaxValue;
        foreach (WaypointNode n in nodes)
        {
            if (n == null || n.neighbors == null || n.neighbors.Length == 0 || Districts.Of(n.transform.position) != district)
                continue;
            float d = (n.transform.position - p).sqrMagnitude;
            if (d < bestD)
            {
                bestD = d;
                best = n;
            }
        }
        return best;
    }

    private static readonly List<WaypointNode> choices = new List<WaypointNode>();

    private static WaypointNode Next(WaypointNode at, WaypointNode came, int district)
    {
        if (at == null || at.neighbors == null)
            return null;
        choices.Clear();
        foreach (WaypointNode n in at.neighbors)
            if (n != null && n != came && Districts.Of(n.transform.position) == district)
                choices.Add(n);
        if (choices.Count == 0 && came != null)
            return came; // dead end: turn round
        return choices.Count > 0 ? choices[Random.Range(0, choices.Count)] : null;
    }

    private Marker Make(int tier, int layer)
    {
        FindStationBadge(layer);
        var m = new Marker { root = new GameObject("OfficerMarker " + tier) };
        m.root.layer = layer; // the map marker layer: only the map cameras draw it
        Color tc = CrimesHud.TierColor(tier);

        var badge = new GameObject("Badge");
        badge.layer = layer;
        badge.transform.SetParent(m.root.transform, false);
        m.badge = badge.transform;
        if (badgeSprite != null)
        {
            m.sprite = badge.AddComponent<SpriteRenderer>();
            m.sprite.sprite = badgeSprite;
            if (badgeMaterial != null) m.sprite.sharedMaterial = badgeMaterial;
            m.sprite.color = Color.Lerp(Color.white, tc, 0.55f);
            m.sprite.sortingOrder = 4;
        }
        else
        {
            m.glyph = badge.AddComponent<TextMeshPro>();
            Style(m.glyph);
            m.glyph.text = "◆"; // a diamond badge
            m.glyph.color = tc;
            m.glyph.alignment = TextAlignmentOptions.Center;
            m.glyph.GetComponent<MeshRenderer>().sortingOrder = 4;
        }

        var name = new GameObject("Name");
        name.layer = layer;
        name.transform.SetParent(m.root.transform, false);
        m.label = name.AddComponent<TextMeshPro>();
        Style(m.label);
        m.label.alignment = TextAlignmentOptions.Bottom;
        m.label.rectTransform.pivot = new Vector2(0.5f, 0f);
        m.label.color = Color.white;
        m.label.GetComponent<MeshRenderer>().sortingOrder = 6;
        return m;
    }

    private static void Style(TextMeshPro t)
    {
        TMP_FontAsset font = MultiplayerUIStyle.Current.mainFont;
        if (font != null) t.font = font;
        t.fontStyle = FontStyles.Bold;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.outlineWidth = 0.3f;
        t.outlineColor = new Color32(0, 0, 0, 255);
    }

    // The police station's own map badge (an icon under its map name), to give officers the same look
    private void FindStationBadge(int layer)
    {
        if (badgeSprite != null)
            return;
        foreach (TextMeshPro t in FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.gameObject.layer != layer || t.text == null || t.text.IndexOf("station", System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            SpriteRenderer sr = t.GetComponentInChildren<SpriteRenderer>(true);
            if (sr == null || sr.sprite == null)
                continue;
            badgeSprite = sr.sprite;
            badgeMaterial = sr.sharedMaterial;
            return;
        }
    }
}
