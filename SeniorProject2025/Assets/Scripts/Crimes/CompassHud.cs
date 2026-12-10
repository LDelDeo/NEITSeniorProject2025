using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A compass strip across the top of the screen: N/E/S/W and ticks scroll as you turn, and every
/// active crime sits on it as its tier badge, with its name and distance underneath, so you can
/// tell which way to go without opening the map. Crimes behind you wait at the edge.
/// </summary>
public class CompassHud : MonoBehaviour
{
    private const float Width = 760f, Height = 44f, Span = 90f; // degrees either side of straight ahead
    private const float PxPerDeg = Width * 0.5f / Span;

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform strip, markerLayer;
    private readonly List<(RectTransform rect, float angle, TextMeshProUGUI label)> ticks = new List<(RectTransform, float, TextMeshProUGUI)>();

    private class Marker
    {
        public RectTransform rect;
        public Image badge;
        public TextMeshProUGUI tier, label;
        public bool seen;
    }
    private readonly Dictionary<GameObject, Marker> markers = new Dictionary<GameObject, Marker>();

    public static void Ensure(GameObject host)
    {
        if (host.GetComponent<CompassHud>() == null)
            host.AddComponent<CompassHud>();
    }

    private void Start()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("CompassCanvas", 14);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        Image bg = RuntimeUI.Panel("Compass", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(Width, Height), RuntimeUI.PanelColor);
        bg.rectTransform.pivot = new Vector2(0.5f, 1f);
        strip = bg.rectTransform;
        strip.gameObject.AddComponent<RectMask2D>();

        // Ticks every 15 degrees, letters on the main ones
        string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        for (int a = 0; a < 360; a += 15)
        {
            bool main = a % 45 == 0;
            TextMeshProUGUI label = null;
            RectTransform r;
            if (main)
            {
                label = RuntimeUI.Text("Dir", strip, names[a / 45], a % 90 == 0 ? 24 : 18, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(50f, Height));
                label.fontStyle = a % 90 == 0 ? FontStyles.Bold : FontStyles.Normal;
                label.color = a == 0 ? new Color(1f, 0.35f, 0.3f) : Color.white;
                r = label.rectTransform;
            }
            else
            {
                Image tick = RuntimeUI.Panel("Tick", strip, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 12f), new Color(1f, 1f, 1f, 0.35f));
                r = tick.rectTransform;
            }
            ticks.Add((r, a, label));
        }

        markerLayer = RuntimeUI.Rect("Markers", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(Width + 80f, Height));
        markerLayer.pivot = new Vector2(0.5f, 1f);

        // Straight ahead
        Image notch = RuntimeUI.Panel("Ahead", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -12f - Height + 4f), new Vector2(4f, 14f),
            MultiplayerUIStyle.Current.accentColor);
        notch.rectTransform.pivot = new Vector2(0.5f, 1f);
    }

    private readonly List<Marker> stack = new List<Marker>();
    private readonly float[] rowEnds = new float[3];

    private void Update()
    {
        Camera cam = Camera.main;
        Transform me = LocalPlayer.IsInCar && LocalPlayer.Car.car != null ? LocalPlayer.Car.car.transform : LocalPlayer.Transform;
        bool show = cam != null && me != null && CrimeSpawner.Instance != null && !PauseMenu.IsPausedNow && !OnlineOverlay.IsOpen
                    && !(LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen) && !SettingsScreen.BlocksEscape && !ProgressScreen.IsOpen
                    && !StationScreen.IsOpen && !OfficersScreen.IsOpen; // it peeked out above their headers
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        if (cam == null || me == null)
            return;

        Vector3 f = cam.transform.forward;
        float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;

        foreach (var (rect, angle, label) in ticks)
        {
            float d = Mathf.DeltaAngle(yaw, angle);
            bool on = Mathf.Abs(d) <= Span + 10f;
            if (rect.gameObject.activeSelf != on)
                rect.gameObject.SetActive(on);
            if (!on) continue;
            rect.anchoredPosition = new Vector2(d * PxPerDeg, label != null ? 0f : -10f);
            // Fade towards the ends
            float edge = 1f - Mathf.Clamp01((Mathf.Abs(d) - Span * 0.6f) / (Span * 0.4f));
            if (label != null) label.alpha = 0.25f + 0.75f * edge;
        }

        // Crimes
        foreach (Marker m in markers.Values) m.seen = false;
        foreach (var (crime, name, tier) in CrimesHud.Found)
        {
            if (crime == null) continue;
            if (!markers.TryGetValue(crime, out Marker m))
                markers[crime] = m = MakeMarker(tier);
            m.seen = true;

            Vector3 to = crime.transform.position - me.position;
            float bearing = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float d = Mathf.DeltaAngle(yaw, bearing);
            bool behind = Mathf.Abs(d) > Span;
            float x = Mathf.Clamp(d, -Span, Span) * PxPerDeg;
            m.rect.anchoredPosition = new Vector2(x, -Height * 0.5f);
            float dist = new Vector2(to.x, to.z).magnitude;
            m.label.text = behind ? (d < 0 ? "< " : "") + name + (d > 0 ? " >" : "") : name + "  <color=#C8CDD6>" + Mathf.RoundToInt(dist) + "m</color>";
            // Ahead and close: bigger. Behind: smaller and faded at the edge
            float near = Mathf.Clamp01(1f - dist / 400f);
            m.rect.localScale = Vector3.one * (behind ? 0.75f : 0.9f + 0.25f * near);
            float a = behind ? 0.5f : 1f;
            m.badge.color = new Color(m.badge.color.r, m.badge.color.g, m.badge.color.b, a);
            m.label.alpha = a;
            m.tier.alpha = a;
        }

        // Two crimes in nearly the same direction: their names would print on top of each other,
        // so each one that's too close to a name already placed drops a line lower
        stack.Clear();
        foreach (Marker m in markers.Values) if (m.seen) stack.Add(m);
        stack.Sort((p, q) => p.rect.anchoredPosition.x.CompareTo(q.rect.anchoredPosition.x));
        for (int i = 0; i < rowEnds.Length; i++) rowEnds[i] = float.MinValue;
        foreach (Marker m in stack)
        {
            float half = Mathf.Min(m.label.preferredWidth, 220f) * 0.5f * m.rect.localScale.x;
            float x = m.rect.anchoredPosition.x;
            int row = 0;
            while (row < rowEnds.Length - 1 && x - half < rowEnds[row] + 8f) row++;
            rowEnds[row] = x + half;
            m.label.rectTransform.anchoredPosition = new Vector2(0f, -34f - 20f * row);
        }

        // Crimes that ended
        List<GameObject> gone = null;
        foreach (var kv in markers)
            if (!kv.Value.seen)
                (gone ??= new List<GameObject>()).Add(kv.Key);
        if (gone != null)
            foreach (GameObject g in gone)
            {
                if (markers[g].rect != null) Destroy(markers[g].rect.gameObject);
                markers.Remove(g);
            }
    }

    private Marker MakeMarker(int tier)
    {
        var m = new Marker();
        m.rect = RuntimeUI.Rect("Crime", markerLayer, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(30f, 30f));
        m.badge = RuntimeUI.Panel("Badge", m.rect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30f, 26f), CrimesHud.TierColor(tier));
        m.tier = RuntimeUI.Text("Tier", m.badge.transform, CrimesHud.TierLabel(tier), 16, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30f, 26f));
        m.tier.color = new Color(0.08f, 0.08f, 0.1f);
        m.tier.fontStyle = FontStyles.Bold;
        m.label = RuntimeUI.Text("Name", m.rect, "", 16, new Vector2(0.5f, 0.5f), new Vector2(0f, -34f), new Vector2(220f, 24f));
        m.label.textWrappingMode = TextWrappingModes.NoWrap;
        m.label.richText = true;
        m.label.outlineWidth = 0.2f;
        m.label.outlineColor = new Color32(0, 0, 0, 220);
        return m;
    }
}
