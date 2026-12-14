using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Squad pings: middle-click marks whatever you're looking at (an enemy, a crime, a car, or just a
/// spot) for the whole squad. Each ping shows a marker in your colour with what it is, who pinged it
/// and how far away it is, held at the screen edge when it's off screen, for 8 seconds. Enemies and
/// cars are followed while they move. One ping per player: a new one replaces your last.
/// Also used for "DOWNED" markers over teammates who need picking up.
/// </summary>
public class Pings : MonoBehaviour
{
    public enum Kind { Spot, Enemy, Crime, Vehicle, Downed }

    private const float Life = 8f;
    private const float Range = 400f;
    private const float MoveSendInterval = 0.25f;
    private static readonly string[] KindIcons = { "▼", "!", "*", "■", "+" }; // no font here has a star (★ showed as an empty box)

    private class Ping
    {
        public Vector3 position;
        public Transform follow;
        public string label, who;
        public Kind kind;
        public Color color;
        public float age, life;
        public RectTransform ui;
        public Image icon;
        public TextMeshProUGUI glyph, text;
        public SpriteRenderer mapIcon; // on the minimap and big map, in the pinger's colour
    }

    private static Pings instance;
    private readonly Dictionary<int, Ping> pings = new Dictionary<int, Ping>();
    private Canvas canvas;
    private RectTransform canvasRect;
    private AudioSource audioSource;
    private float moveTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init() => Ensure();

    private static Pings Ensure()
    {
        if (instance == null)
        {
            var go = new GameObject("Pings");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Pings>();
        }
        return instance;
    }

    private void Awake()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("PingCanvas", 14);
        canvas.transform.SetParent(transform, false);
        canvasRect = (RectTransform)canvas.transform;
        canvas.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        SceneManager.sceneLoaded += (s, m) => ClearAll();
    }

    private void ClearAll()
    {
        foreach (Ping p in pings.Values)
        {
            if (p.ui != null) Destroy(p.ui.gameObject);
            if (p.mapIcon != null) Destroy(p.mapIcon.gameObject);
        }
        pings.Clear();
    }

    private static int LocalSlot => MultiplayerSession.IsOnline ? MultiplayerSession.LocalSlot : 0;
    private static Color SlotColor(int slot) => NetworkPlayer.SlotColors[Mathf.Abs(slot) % NetworkPlayer.SlotColors.Length];

    // ---------------------------------------------------------------- Making pings

    private static bool CanPing =>
        LocalPlayer.Transform != null && !ChatBox.BlocksKeys && !PauseMenu.IsPausedNow && !OnlineOverlay.IsOpen
        && !ProgressScreen.IsOpen && !(OfficersScreen.IsOpen || StationScreen.IsOpen) && !CrimeStoppedCard.AnyOpen && !Revive.IsDowned
        && SceneManager.GetActiveScene().name == MultiplayerSession.GameScene;

    private void PingWhatYouSee()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return;
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        RaycastHit[] hits = Physics.RaycastAll(ray, Range, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        Transform me = LocalPlayer.Transform;
        foreach (RaycastHit h in hits)
        {
            if (me != null && h.transform.IsChildOf(me))
                continue;
            if (LocalPlayer.Car != null && h.transform.IsChildOf(LocalPlayer.Car.transform))
                continue; // your own cop car
            Kind kind = Classify(h.collider, out string label, out Transform follow);
            Vector3 at = follow != null ? follow.position : h.point;
            Place(LocalSlot, at, label, kind, "You", follow, true);

            NetworkPlayer local = NetworkPlayer.Local;
            if (MultiplayerSession.IsOnline && local != null && local.IsSpawned)
                local.PingRpc(LocalSlot, at, label, (int)kind);
            return;
        }
    }

    private static Kind Classify(Collider c, out string label, out Transform follow)
    {
        follow = null;
        for (Transform t = c.transform; t != null; t = t.parent)
        {
            if (t.GetComponent<PursuitCrime>() != null)
            {
                label = "SUSPECT CAR";
                follow = t;
                return Kind.Vehicle;
            }
            foreach (MonoBehaviour b in t.GetComponents<MonoBehaviour>())
            {
                if (b != null && b.GetType().Name.Contains("Enemy"))
                {
                    label = "ENEMY";
                    follow = t;
                    return Kind.Enemy;
                }
            }
            if (t.tag.StartsWith("crime"))
            {
                string name = CrimesHud.NameForTag(t.tag);
                label = name == "a crime" ? "CRIME" : name.ToUpperInvariant();
                return Kind.Crime;
            }
            if (t.GetComponent<NPCCarRoute>() != null || t.GetComponent<RemoteCar>() != null)
            {
                label = "VEHICLE";
                follow = t;
                return Kind.Vehicle;
            }
        }
        label = "LOOK HERE";
        return Kind.Spot;
    }

    // ---------------------------------------------------------------- From the network

    public static void Receive(int slot, Vector3 position, string label, int kind, string who)
    {
        Ensure().Place(slot, position, label, (Kind)Mathf.Clamp(kind, 0, 4), who, null, true);
    }

    public static void ReceiveMove(int slot, Vector3 position)
    {
        if (instance != null && instance.pings.TryGetValue(slot, out Ping p))
            p.position = position;
    }

    /// <summary>A marker kept up by code (e.g. a downed teammate): refresh it every frame you want it shown.</summary>
    public static void Mark(int key, Vector3 position, string label, Color color)
    {
        Pings p = Ensure();
        if (!p.pings.TryGetValue(key, out Ping ping))
        {
            p.Place(key, position, label, Kind.Downed, "", null, false);
            ping = p.pings[key];
        }
        ping.position = position;
        ping.label = label;
        ping.color = color;
        ping.age = 0f;
        ping.life = 0.25f; // gone a moment after the code stops refreshing it
    }

    private void Place(int slot, Vector3 position, string label, Kind kind, string who, Transform follow, bool sound)
    {
        if (!pings.TryGetValue(slot, out Ping p))
        {
            p = new Ping();
            pings[slot] = p;
            p.ui = RuntimeUI.Rect("Ping" + slot, canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
            p.icon = RuntimeUI.Panel("Icon", p.ui, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30f, 30f), Color.white);
            p.icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            p.glyph = RuntimeUI.Text("Glyph", p.ui, "", 20, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
            p.glyph.color = new Color(0.05f, 0.05f, 0.08f);
            p.glyph.fontStyle = FontStyles.Bold;
            p.text = RuntimeUI.Text("Label", p.ui, "", 20, new Vector2(0.5f, 0.5f), new Vector2(0f, 46f), new Vector2(320f, 52f));
            p.text.textWrappingMode = TextWrappingModes.NoWrap;
            p.text.outlineWidth = 0.2f;
            p.text.outlineColor = new Color32(0, 0, 0, 200);
        }
        p.position = position;
        p.follow = follow;
        p.label = label;
        p.who = who;
        p.kind = kind;
        p.color = kind == Kind.Downed ? new Color(1f, 0.3f, 0.3f) : SlotColor(slot);
        p.age = 0f;
        p.life = Life;
        p.glyph.text = KindIcons[(int)kind];

        if (sound && audioSource != null)
        {
            AudioClip clip = MultiplayerUIStyle.Current.resultsTick;
            if (clip != null)
            {
                audioSource.pitch = kind == Kind.Enemy ? 1.35f : 1.15f;
                audioSource.PlayOneShot(clip, 0.9f);
            }
        }
    }

    // ---------------------------------------------------------------- Update

    private void Update()
    {
        if (GameInput.Down(GameAction.Ping) && CanPing)
            PingWhatYouSee();

        // The big map covers the screen: the ping shows there as a map icon instead, not on top of it
        PlayerMap map = LocalPlayer.Map;
        bool mapOpen = map != null && map.isMapOpen;
        bool hidden = mapOpen || PauseMenu.IsPausedNow || OnlineOverlay.IsOpen || ProgressScreen.IsOpen || (OfficersScreen.IsOpen || StationScreen.IsOpen)
                      || LocalPlayer.Transform == null;
        canvas.enabled = !hidden;

        float dt = Time.unscaledDeltaTime;
        Camera cam = Camera.main;
        bool sendMove = (moveTimer -= dt) <= 0f;
        if (sendMove)
            moveTimer = MoveSendInterval;

        var expired = new List<int>();
        foreach (KeyValuePair<int, Ping> kv in pings)
        {
            Ping p = kv.Value;
            p.age += dt;
            if (p.age >= p.life)
            {
                expired.Add(kv.Key);
                continue;
            }

            // Your own ping on something moving: follow it, and tell the squad where it went
            if (p.follow != null)
            {
                p.position = p.follow.position;
                NetworkPlayer local = NetworkPlayer.Local;
                if (sendMove && kv.Key == LocalSlot && MultiplayerSession.IsOnline && local != null && local.IsSpawned)
                    local.PingMoveRpc(kv.Key, p.position);
            }
            if (cam != null && !hidden)
                Draw(p, cam);
            DrawOnMap(p, map);
        }
        foreach (int k in expired)
        {
            if (pings[k].ui != null) Destroy(pings[k].ui.gameObject);
            if (pings[k].mapIcon != null) Destroy(pings[k].mapIcon.gameObject);
            pings.Remove(k);
        }
    }

    private void Draw(Ping p, Camera cam)
    {
        Vector3 world = p.position + Vector3.up * (p.kind == Kind.Enemy ? 2.4f : p.kind == Kind.Downed ? 1.2f : 1.5f);
        Vector3 screen = cam.WorldToScreenPoint(world);
        bool behind = screen.z < 0f;
        if (behind)
            screen = new Vector3(Screen.width - screen.x, Screen.height - screen.y, 0f);

        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
        Vector2 half = canvasRect.rect.size * 0.5f - new Vector2(60f, 70f);
        bool off = behind || Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y;
        if (off)
        {
            // Pinned to the screen edge, in the right direction
            if (behind && Mathf.Abs(local.y) < half.y) local.y = -half.y;
            float k = Mathf.Min(half.x / Mathf.Max(0.001f, Mathf.Abs(local.x)), half.y / Mathf.Max(0.001f, Mathf.Abs(local.y)));
            if (k < 1f) local *= k;
            local.x = Mathf.Clamp(local.x, -half.x, half.x);
            local.y = Mathf.Clamp(local.y, -half.y, half.y);
        }
        p.ui.anchoredPosition = local;

        // Pops in, fades out at the end
        float pop = p.age < 0.15f ? Mathf.Lerp(1.6f, 1f, p.age / 0.15f) : 1f;
        float fade = p.kind == Kind.Downed ? 1f : Mathf.Clamp01((p.life - p.age) / 0.6f);
        float pulse = p.kind == Kind.Downed ? 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 8f) : 1f;
        p.ui.localScale = Vector3.one * pop * pulse * (off ? 0.8f : 1f);

        Color c = p.color;
        p.icon.color = new Color(c.r, c.g, c.b, fade);
        p.glyph.alpha = fade;
        float metres = LocalPlayer.Transform != null ? Vector3.Distance(LocalPlayer.Transform.position, p.position) : 0f;
        string hex = ColorUtility.ToHtmlStringRGB(c);
        string who = string.IsNullOrEmpty(p.who) ? "" : "<size=75%><color=#FFFFFFAA>" + p.who + "</color></size>  ";
        p.text.richText = true;
        p.text.text = who + "<color=#" + hex + "><b>" + p.label + "</b></color>\n<size=80%>" + Mathf.RoundToInt(metres) + " m</size>";
        p.text.alpha = fade;
    }

    // ---------------------------------------------------------------- On the map

    private static Sprite diamond;

    // A diamond with a dark rim, tinted to the pinger's colour
    private static Sprite Diamond()
    {
        if (diamond != null)
            return diamond;
        const int S = 64;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = Mathf.Abs(x - S * 0.5f + 0.5f) + Mathf.Abs(y - S * 0.5f + 0.5f);
                float r = S * 0.5f - 1f;
                byte a = (byte)(Mathf.Clamp01(r - d) * 255f);
                byte v = d > r - 7f ? (byte)20 : (byte)255; // rim
                px[y * S + x] = new Color32(v, v, v, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        diamond = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
        return diamond;
    }

    private static void DrawOnMap(Ping p, PlayerMap map)
    {
        SpriteRenderer you = map != null && map.playerMapMarker != null ? map.playerMapMarker.GetComponent<SpriteRenderer>() : null;
        if (you == null)
        {
            if (p.mapIcon != null) p.mapIcon.enabled = false;
            return;
        }
        if (p.mapIcon == null)
        {
            var go = new GameObject("PingMapIcon");
            go.layer = you.gameObject.layer; // only the map cameras see it
            p.mapIcon = go.AddComponent<SpriteRenderer>();
            p.mapIcon.sprite = Diamond();
            p.mapIcon.sortingOrder = you.sortingOrder - 1; // under your own arrow
            p.mapIcon.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.mapIcon.receiveShadows = false;
        }
        p.mapIcon.enabled = true;
        Transform t = p.mapIcon.transform;
        t.SetPositionAndRotation(new Vector3(p.position.x, you.transform.position.y - 0.5f, p.position.z), Quaternion.Euler(90f, 0f, 0f));
        // Half the size of your own arrow (which grows when the big map opens), a little bigger as it pops in
        float size = Mathf.Max(you.bounds.size.x, you.bounds.size.z) * 0.5f;
        float pop = p.age < 0.25f ? Mathf.Lerp(1.8f, 1f, p.age / 0.25f) : 1f;
        float pulse = 1f + 0.1f * Mathf.Sin(Time.unscaledTime * 6f);
        t.localScale = Vector3.one * size * pop * pulse;
        float fade = p.kind == Kind.Downed ? 1f : Mathf.Clamp01((p.life - p.age) / 0.6f);
        p.mapIcon.color = new Color(p.color.r, p.color.g, p.color.b, fade);
    }
}
