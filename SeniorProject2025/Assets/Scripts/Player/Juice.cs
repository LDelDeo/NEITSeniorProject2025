using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Game feel, all in one place, all local to this player (nothing here is sent online):
///   - Hit markers: a small X at the crosshair (white body shot, yellow headshot, big red kill) and a
///     short ARREST / DOWN killTag under it
///   - Damage direction: a red arc at the edge of the screen pointing at whoever hit you
///   - Hit-stop: a few frames' freeze on baton hits and headshots (single player only, so time
///     never runs differently for teammates)
///   - Reward orbs: coins and XP fly from the suspect to the PROFILE card
///   - Sounds made in code: a deep tail under each gunshot, a cuff click, and a chime whose pitch
///     rises with each arrest in a row
///   - When the player was last in a fight
/// The car's own juice (speed lines, FOV, sparks, siren glow) is <see cref="CarJuice"/>.
/// </summary>
public class Juice : MonoBehaviour
{
    private static Juice instance;

    /// <summary>Unscaled time of the last shot, hit, or damage taken.</summary>
    public static float LastCombatTime { get; private set; } = -99f;
    /// <summary>Unscaled time of the last arrest (handcuffs or a baton takedown).</summary>
    public static float LastArrestTime { get; private set; } = -99f;

    private static Vector3? pendingSource;
    private static int pendingFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init() => Ensure();

    private static Juice Ensure()
    {
        if (instance == null)
        {
            var go = new GameObject("Juice");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Juice>();
        }
        return instance;
    }

    // ---------------------------------------------------------------- Calls from the game

    public static void Combat() => LastCombatTime = Time.unscaledTime;

    /// <summary>A hit landed. kill: it went down; killTag: ARREST, DOWN, or null.</summary>
    public static void Hit(bool headshot, bool kill, string killTag)
    {
        Combat();
        // White body shot, yellow headshot, red kill (a headshot kill is red too)
        Ensure().ShowX(kill ? Red : headshot ? HeadshotYellow : Color.white, kill ? 1.35f : headshot ? 1.15f : 1f);
        if (!string.IsNullOrEmpty(killTag))
            instance.ShowTag(killTag, killTag == "ARREST" ? ArrestBlue : Red);
    }

    public static void Tag(string killTag) => Ensure().ShowTag(killTag, killTag == "ARREST" ? ArrestBlue : Red);

    /// <summary>Freeze for a couple of frames. Single player only.</summary>
    public static void HitStop(float seconds = 0.045f)
    {
        if (MultiplayerSession.IsOnline || PauseMenu.IsPausedNow || Time.timeScale != 1f)
            return;
        Ensure().StartCoroutine(instance.Stop(seconds));
    }

    /// <summary>Where the next damage this frame comes from (enemies call this before hurting you).</summary>
    public static void DamageFrom(Vector3 source)
    {
        pendingSource = source;
        pendingFrame = Time.frameCount;
    }

    /// <summary>The local player just lost health.</summary>
    public static void Damaged()
    {
        Combat();
        if (pendingSource.HasValue && pendingFrame == Time.frameCount)
            Ensure().ShowArc(pendingSource.Value);
        pendingSource = null;
    }

    /// <summary>An arrest: cuff click (handcuffs) and a chime that climbs with each arrest in a row.</summary>
    public static void Arrest(bool cuffs)
    {
        Juice j = Ensure();
        float now = Time.unscaledTime;
        j.chain = now - LastArrestTime < ChainSeconds ? j.chain + 1 : 0;
        LastArrestTime = now;
        Combat();
        if (cuffs)
            j.Play(j.cuffClip, 0.9f, 1f);
        j.Play(j.chimeClip, 0.45f, Mathf.Min(1f + 0.12f * j.chain, 1.7f));
    }

    /// <summary>The deep tail under a gunshot, through the gun's own mixer channel.</summary>
    public static void GunTail(AudioSource gun)
    {
        Juice j = Ensure();
        if (gun != null)
            j.source.outputAudioMixerGroup = gun.outputAudioMixerGroup;
        j.Play(j.tailClip, 0.55f, Random.Range(0.92f, 1.06f));
        Combat();
    }

    /// <summary>Coins and XP fly from a point in the world (or the middle of the screen) to the PROFILE card.</summary>
    public static void Reward(Vector3? from, int credits, int xp)
    {
        if (credits <= 0 && xp <= 0)
            return;
        Ensure().StartCoroutine(instance.Orbs(from, credits, xp));
    }

    /// <summary>A short low thud (car crashes).</summary>
    public static void Thud(float volume) => Ensure().Play(instance.thudClip, Mathf.Clamp01(volume), Random.Range(0.85f, 1.05f));

    /// <summary>A car crash: the crunch of metal over the low thud, louder for harder hits.</summary>
    public static void Crash(float strength)
    {
        Juice j = Ensure();
        strength = Mathf.Clamp01(strength);
        j.Play(j.thudClip, Mathf.Lerp(0.5f, 1f, strength), Random.Range(0.85f, 1.05f));
        j.Play(j.crashClip, Mathf.Lerp(0.35f, 1f, strength), Random.Range(0.9f, 1.1f));
    }

    /// <summary>A new briefing step: a soft two-note radio chime.</summary>
    public static void Objective()
    {
        Juice j = Ensure();
        j.Play(j.chimeClip, 0.4f, 0.75f);
    }

    /// <summary>A crime is over: a bright "case closed" sting, or a flat two-note drop if it went wrong.</summary>
    public static void CrimeCleared(bool incorrect)
    {
        Juice j = Ensure();
        j.Play(incorrect ? j.botchedClip : j.clearedClip, incorrect ? 0.7f : 0.8f, 1f);
    }

    /// <summary>The baton connects: a meaty smack (Resources/SFX/BatonHit, BatonHit2, BatonHit3 if
    /// they exist, otherwise one made in code), heavier on a takedown.</summary>
    public static void BatonHit(bool takedown)
    {
        Juice j = Ensure();
        if (j.batonClips == null)
        {
            var own = new List<AudioClip>();
            foreach (string n in new[] { "BatonHit", "BatonHit2", "BatonHit3" })
            {
                AudioClip c = Sfx(n);
                if (c != null) own.Add(c);
            }
            j.batonClips = own.Count > 0 ? own.ToArray() : new[] { j.smackClip };
        }
        AudioClip clip = j.batonClips[Random.Range(0, j.batonClips.Length)];
        j.Play(clip, takedown ? 1f : 0.85f, Random.Range(0.9f, 1.08f) * (takedown ? 0.9f : 1f));
        if (takedown)
            j.Play(j.thudClip, 0.6f, 0.8f);
    }

    /// <summary>A sound file you added: Resources/SFX/New SFX/name, or Resources/SFX/name (null if neither).</summary>
    public static AudioClip Sfx(string name)
    {
        AudioClip c = Resources.Load<AudioClip>("SFX/New SFX/" + name);
        if (c == null) c = Resources.Load<AudioClip>("SFX/" + name);
        if (c != null && c.loadState != AudioDataLoadState.Loaded) c.LoadAudioData(); // ready before its first play
        return c;
    }

    /// <summary>A baton swing that hits nothing: a whoosh (BatonMissWhoosh, if it exists).</summary>
    public static void BatonMiss()
    {
        Juice j = Ensure();
        if (!j.missLoaded) { j.missClip = Sfx("BatonMissWhoosh"); j.missLoaded = true; }
        if (j.missClip != null)
            j.Play(j.missClip, 0.6f, Random.Range(0.92f, 1.08f));
    }

    /// <summary>LEVEL UP: the level-up sting (once, even if the results card and the HUD both call it).</summary>
    public static void LevelUp()
    {
        Juice j = Ensure();
        if (Time.unscaledTime - j.lastLevelUp < 8f)
            return;
        j.lastLevelUp = Time.unscaledTime;
        j.Play(MultiplayerUIStyle.Current.resultsLevelUp, 0.9f, 1f);
    }

    /// <summary>Something bought or upgraded: the register sound.</summary>
    public static void Purchase()
    {
        Juice j = Ensure();
        MultiplayerUIStyle st = MultiplayerUIStyle.Current;
        j.Play(st.resultsCash != null ? st.resultsCash : st.cashPickupSound, 0.9f, 1f);
    }

    /// <summary>A briefing prompt pops up (Resources/SFX/TutorialPop if it exists).</summary>
    public static void TutorialPop()
    {
        Juice j = Ensure();
        AudioClip own = Sfx("TutorialPop");
        j.Play(own != null ? own : j.popClip, 0.6f, 1f);
    }

    /// <summary>A briefing step is done (Resources/SFX/TutorialDone if it exists).</summary>
    public static void TutorialDone()
    {
        Juice j = Ensure();
        AudioClip own = Sfx("TutorialDone");
        j.Play(own != null ? own : j.doneClip, 0.7f, 1f);
    }

    // ---------------------------------------------------------------- Setup

    private AudioClip[] batonClips;
    private AudioClip missClip;
    private AudioClip alertClip;
    private bool alertLoaded;
    private bool missLoaded;
    private AudioClip smackClip, popClip, doneClip;
    private float lastLevelUp = -99f;

    private const float ChainSeconds = 8f;
    private static readonly Color Red = new Color(1f, 0.2f, 0.15f);
    private static readonly Color HeadshotYellow = new Color(1f, 0.85f, 0.1f);
    private static readonly Color ArrestBlue = new Color(0.35f, 0.65f, 1f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color XpBlue = new Color(0.4f, 0.75f, 1f);

    private Canvas canvas;
    private RectTransform xRoot;
    private Image[] xBars = new Image[4];
    private float xAge = 99f, xScale = 1f;
    private TextMeshProUGUI killTag;
    private float tagAge = 99f;
    private readonly List<(Image img, float age, float angle)> arcs = new List<(Image, float, float)>();
    private AudioSource source;
    private AudioClip tailClip, cuffClip, chimeClip, thudClip, crashClip, clearedClip, botchedClip;
    private int chain;

    private static Sprite circle, arc;

    private void Awake()
    {
        canvas = RuntimeUI.CreateOverlayCanvas("JuiceCanvas", 870);
        canvas.transform.SetParent(transform, false);
        Destroy(canvas.GetComponent<GraphicRaycaster>());

        // The X: four short bars around the crosshair
        xRoot = RuntimeUI.Rect("HitX", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60f, 60f));
        for (int i = 0; i < 4; i++)
        {
            float a = 45f + 90f * i;
            Vector2 dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
            Image bar = RuntimeUI.Panel("Bar", xRoot, new Vector2(0.5f, 0.5f), dir * 15f, new Vector2(14f, 3.5f), Color.white);
            bar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, a);
            bar.raycastTarget = false;
            xBars[i] = bar;
        }
        xRoot.gameObject.SetActive(false);

        killTag = RuntimeUI.Text("Tag", canvas.transform, "", 26, new Vector2(0.5f, 0.5f), new Vector2(0f, -56f), new Vector2(300f, 40f));
        killTag.fontStyle = FontStyles.Bold;
        killTag.characterSpacing = 8f;
        killTag.outlineWidth = 0.25f;
        killTag.outlineColor = new Color32(0, 0, 0, 200);
        killTag.gameObject.SetActive(false);

        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.ignoreListenerPause = false;
        source.priority = 0; // feedback sounds always win a voice over the city's background sounds
        MakeSounds();
    }

    private void Play(AudioClip clip, float volume, float pitch)
    {
        if (clip == null || volume <= 0f)
            return;
        // PlayOneShot can't change pitch per sound, so a short-lived source does it
        if (Mathf.Approximately(pitch, 1f))
        {
            source.PlayOneShot(clip, volume);
            return;
        }
        AudioSource s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        s.outputAudioMixerGroup = source.outputAudioMixerGroup;
        s.priority = source.priority;
        s.pitch = pitch;
        s.volume = volume;
        s.clip = clip;
        s.Play();
        Destroy(s, clip.length / Mathf.Max(0.1f, pitch) + 0.1f);
    }

    // ---------------------------------------------------------------- Markers

    private void ShowX(Color c, float scale)
    {
        foreach (Image b in xBars)
            b.color = c;
        xScale = scale;
        xAge = 0f;
        xRoot.gameObject.SetActive(true);
    }

    private void ShowTag(string text, Color c)
    {
        killTag.text = text;
        killTag.color = c;
        tagAge = 0f;
        killTag.gameObject.SetActive(true);
    }

    private void ShowArc(Vector3 from)
    {
        Image img = null;
        for (int i = 0; i < arcs.Count; i++)
            if (arcs[i].age >= ArcSeconds) { img = arcs[i].img; arcs.RemoveAt(i); break; }
        if (img == null && arcs.Count >= 4)
        {
            img = arcs[0].img;
            arcs.RemoveAt(0);
        }
        if (img == null)
        {
            img = RuntimeUI.Panel("DamageArc", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 760f), Red);
            img.sprite = ArcSprite;
            img.raycastTarget = false;
        }
        img.gameObject.SetActive(true);
        arcs.Add((img, 0f, AngleTo(from)));
    }

    private const float ArcSeconds = 1.2f;

    // Screen angle to a point in the world: 0 = straight ahead (top of the screen), clockwise
    private static float AngleTo(Vector3 from)
    {
        Camera cam = Camera.main;
        if (cam == null)
            return 0f;
        Vector3 to = from - cam.transform.position;
        Vector3 fwd = cam.transform.forward;
        to.y = 0f;
        fwd.y = 0f;
        if (to.sqrMagnitude < 0.01f || fwd.sqrMagnitude < 0.01f)
            return 0f;
        return Vector3.SignedAngle(fwd, to, Vector3.up);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        if (xRoot.gameObject.activeSelf)
        {
            xAge += dt;
            const float life = 0.22f;
            float k = xAge / life;
            xRoot.localScale = Vector3.one * xScale * Mathf.Lerp(1.5f, 1f, Mathf.Clamp01(k * 4f));
            float a = k < 0.55f ? 1f : 1f - (k - 0.55f) / 0.45f;
            foreach (Image b in xBars)
            {
                Color c = b.color;
                c.a = Mathf.Clamp01(a);
                b.color = c;
            }
            if (xAge >= life)
                xRoot.gameObject.SetActive(false);
        }

        if (killTag.gameObject.activeSelf)
        {
            tagAge += dt;
            const float life = 0.9f;
            float k = tagAge / life;
            killTag.rectTransform.localScale = Vector3.one * (tagAge < 0.1f ? Mathf.Lerp(1.4f, 1f, tagAge / 0.1f) : 1f);
            killTag.rectTransform.anchoredPosition = new Vector2(0f, -56f + 10f * k);
            killTag.alpha = k < 0.6f ? 1f : Mathf.Clamp01(1f - (k - 0.6f) / 0.4f);
            if (tagAge >= life)
                killTag.gameObject.SetActive(false);
        }

        for (int i = 0; i < arcs.Count; i++)
        {
            var a = arcs[i];
            a.age += dt;
            arcs[i] = a;
            if (a.age >= ArcSeconds)
            {
                a.img.gameObject.SetActive(false);
                continue;
            }
            // Pop in, hold, fade; it keeps pointing at the attacker's spot as you turn
            a.img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -a.angle);
            float alpha = a.age < 0.08f ? a.age / 0.08f : 1f - Mathf.Clamp01((a.age - 0.4f) / (ArcSeconds - 0.4f));
            a.img.color = new Color(Red.r, Red.g, Red.b, 0.85f * alpha);
            a.img.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.08f, 1f, Mathf.Clamp01(a.age / 0.15f));
        }

        // Nothing should be left over on a menu or loading screen
        bool hidden = PauseMenu.IsPausedNow || LocalPlayer.Transform == null;
        if (canvas.enabled == hidden)
            canvas.enabled = !hidden;
    }

    private IEnumerator Stop(float seconds)
    {
        Time.timeScale = 0.02f;
        yield return new WaitForSecondsRealtime(seconds);
        if (!PauseMenu.IsPausedNow && Mathf.Approximately(Time.timeScale, 0.02f))
            Time.timeScale = 1f;
    }

    // ---------------------------------------------------------------- Reward orbs

    private IEnumerator Orbs(Vector3? from, int credits, int xp)
    {
        yield return null; // after the HUD has come back
        Vector2 start = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Camera cam = Camera.main;
        if (from.HasValue && cam != null)
        {
            Vector3 sp = cam.WorldToScreenPoint(from.Value + Vector3.up);
            if (sp.z > 0f && sp.x > 0f && sp.x < Screen.width && sp.y > 0f && sp.y < Screen.height)
                start = sp;
        }
        Vector2 end = HudTheme.ProfileScreenPoint(out Vector2 p) ? p : new Vector2(Screen.width * 0.12f, Screen.height * 0.88f);

        int coins = credits > 0 ? Mathf.Clamp(3 + credits / 40, 3, 14) : 0;
        int orbs = xp > 0 ? Mathf.Clamp(3 + xp / 120, 3, 10) : 0;
        int total = coins + orbs;
        var list = new List<(RectTransform rt, Image img, Vector2 burst, float delay, bool coin)>();
        RectTransform root = (RectTransform)canvas.transform;
        for (int i = 0; i < total; i++)
        {
            bool coin = i < coins;
            Image img = RuntimeUI.Panel(coin ? "Coin" : "XP", canvas.transform, Vector2.zero, Vector2.zero, coin ? new Vector2(22f, 22f) : new Vector2(18f, 18f), coin ? Gold : XpBlue);
            img.sprite = CircleSprite;
            img.raycastTarget = false;
            Vector2 burst = Random.insideUnitCircle * Random.Range(60f, 160f);
            list.Add((img.rectTransform, img, burst, i * 0.035f, coin));
        }

        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        Vector2 s = start / scale, e = end / scale;
        const float flight = 0.75f;
        bool pulsed = false;
        for (float t = 0f; t < flight + total * 0.035f + 0.05f; t += Time.unscaledDeltaTime)
        {
            foreach (var o in list)
            {
                float k = Mathf.Clamp01((t - o.delay) / flight);
                // Burst out from the suspect, then curve in to the card
                Vector2 mid = s + o.burst;
                float ease = k * k * (3f - 2f * k);
                Vector2 a = Vector2.Lerp(s, mid, ease);
                Vector2 b = Vector2.Lerp(mid, e, ease);
                o.rt.anchoredPosition = Vector2.Lerp(a, b, ease);
                o.rt.localScale = Vector3.one * (k < 0.2f ? Mathf.Lerp(0.3f, 1.2f, k / 0.2f) : Mathf.Lerp(1.2f, 0.6f, (k - 0.2f) / 0.8f));
                o.img.enabled = k > 0f && k < 1f;
                if (k >= 1f && !pulsed)
                {
                    pulsed = true;
                    HudTheme.PulseProfile();
                }
            }
            yield return null;
        }
        foreach (var o in list)
            if (o.rt != null) Destroy(o.rt.gameObject);
    }

    // ---------------------------------------------------------------- Sprites

    private static Sprite CircleSprite
    {
        get
        {
            if (circle == null)
            {
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
                        float a = Mathf.Clamp01((1f - d) * 10f);
                        float shade = Mathf.Lerp(1f, 0.75f, d);
                        tex.SetPixel(x, y, new Color(shade, shade, shade, a));
                    }
                tex.Apply();
                circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            }
            return circle;
        }
    }

    // A soft arc at the top of a ring (rotated to point at the attacker)
    private static Sprite ArcSprite
    {
        get
        {
            if (arc == null)
            {
                const int n = 256;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        Vector2 v = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f) / (n / 2f);
                        float r = v.magnitude;
                        float ang = Mathf.Abs(Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg); // 0 at the top
                        float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.88f) / 0.08f);
                        float span = Mathf.Clamp01(1f - ang / 32f);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, ring * span * span));
                    }
                tex.Apply();
                arc = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            }
            return arc;
        }
    }

    // ---------------------------------------------------------------- Sounds (made in code)

    private void MakeSounds()
    {
        const int rate = 44100;
        var rng = new System.Random(7);
        float Noise() => (float)rng.NextDouble() * 2f - 1f;

        // Gunshot tail: a low boom that drops in pitch, with a rumble of filtered noise
        tailClip = Make("GunTail", 0.7f, rate, (t, i) =>
        {
            float env = Mathf.Exp(-t * 7f);
            float boom = Mathf.Sin(2f * Mathf.PI * (55f * t - 18f * t * t)) * env;
            return boom * 0.8f;
        }, lowNoise: 0.35f, noiseDecay: 5f, rng: rng);

        // Cuff click: two quick metal clicks
        cuffClip = Make("CuffClick", 0.18f, rate, (t, i) =>
        {
            float c1 = t < 0.012f ? Noise() * (1f - t / 0.012f) : 0f;
            float t2 = t - 0.075f;
            float c2 = t2 > 0f && t2 < 0.016f ? Noise() * (1f - t2 / 0.016f) : 0f;
            float ring = Mathf.Sin(2f * Mathf.PI * 3200f * t) * Mathf.Exp(-t * 40f) * 0.3f
                       + (t2 > 0f ? Mathf.Sin(2f * Mathf.PI * 2700f * t2) * Mathf.Exp(-t2 * 35f) * 0.3f : 0f);
            return (c1 + c2) * 0.7f + ring;
        });

        // Arrest chime: two bright notes (played higher for each arrest in a row)
        chimeClip = Make("ArrestChime", 0.45f, rate, (t, i) =>
        {
            float n1 = Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Exp(-t * 9f);
            float t2 = t - 0.08f;
            float n2 = t2 > 0f ? Mathf.Sin(2f * Mathf.PI * 1318.5f * t2) * Mathf.Exp(-t2 * 8f) : 0f;
            return (n1 + n2) * 0.45f;
        });

        // Crash thud: a short low knock
        thudClip = Make("Thud", 0.4f, rate, (t, i) =>
        {
            float env = Mathf.Exp(-t * 14f);
            return Mathf.Sin(2f * Mathf.PI * (70f * t - 40f * t * t)) * env;
        }, lowNoise: 0.5f, noiseDecay: 22f, rng: rng);

        // Crash crunch: the recorded car crash (Resources/SFX)
        crashClip = Resources.Load<AudioClip>("SFX/CarCrash");

        // Baton smack: a sharp slap of noise on top of a low body thump
        smackClip = Make("BatonSmack", 0.3f, rate, (t, i) =>
        {
            float slap = t < 0.03f ? Noise() * (1f - t / 0.03f) : 0f;
            float body = Mathf.Sin(2f * Mathf.PI * (110f * t - 90f * t * t)) * Mathf.Exp(-t * 18f);
            return slap * 0.8f + body * 0.9f;
        }, lowNoise: 0.6f, noiseDecay: 30f, rng: rng);

        // Briefing prompt: a soft rising two-note pop
        popClip = Make("TutorialPop", 0.25f, rate, (t, i) =>
        {
            float n1 = Mathf.Sin(2f * Mathf.PI * 660f * t) * Mathf.Exp(-t * 18f);
            float t2 = t - 0.06f;
            float n2 = t2 > 0f ? Mathf.Sin(2f * Mathf.PI * 990f * t2) * Mathf.Exp(-t2 * 16f) : 0f;
            return (n1 + n2) * 0.4f;
        });

        // Briefing step done: a bright major triad, quick up
        doneClip = Make("TutorialDone", 0.6f, rate, (t, i) =>
        {
            float v = 0f;
            float[] f = { 784f, 988f, 1175f };
            for (int k = 0; k < f.Length; k++)
            {
                float tk = t - k * 0.05f;
                if (tk > 0f) v += Mathf.Sin(2f * Mathf.PI * f[k] * tk) * Mathf.Exp(-tk * 6f);
            }
            return v * 0.3f;
        });

        // Crime cleared: a quick rising arpeggio that lands on a held chord, with a radio blip in front
        float[] notes = { 784f, 988f, 1175f, 1568f };    // G5 B5 D6 G6
        float[] starts = { 0.06f, 0.13f, 0.20f, 0.27f };
        clearedClip = Make("CrimeCleared", 1.1f, rate, (t, i) =>
        {
            float v = 0f;
            float blip = t < 0.05f ? Mathf.Sin(2f * Mathf.PI * 1900f * t) * (1f - t / 0.05f) * 0.25f : 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                float tn = t - starts[n];
                if (tn <= 0f) continue;
                float decay = n == notes.Length - 1 ? 3.5f : 7f;
                float tone = Mathf.Sin(2f * Mathf.PI * notes[n] * tn) + 0.3f * Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * tn);
                v += tone * Mathf.Exp(-tn * decay) * Mathf.Clamp01(tn / 0.004f);
            }
            return v * 0.28f + blip;
        });

        // Wrong force: two flat notes going down
        botchedClip = Make("CrimeBotched", 0.7f, rate, (t, i) =>
        {
            float n1 = Mathf.Sin(2f * Mathf.PI * 330f * t) * Mathf.Exp(-t * 5f) * Mathf.Clamp01((0.26f - t) / 0.06f);
            float t2 = t - 0.2f;
            float n2 = t2 > 0f ? Mathf.Sin(2f * Mathf.PI * 247f * t2) * Mathf.Exp(-t2 * 4f) : 0f;
            return (n1 + n2) * 0.45f;
        });

        // Real recordings (Resources/SFX/New SFX) replace the made-up ones where they exist
        cuffClip = Sfx("Handcuff Click") ?? cuffClip;
        thudClip = Sfx("Thud") ?? thudClip;
        clearedClip = Sfx("Crime Cleared") ?? clearedClip;
        botchedClip = Sfx("Crime Error") ?? botchedClip;
        chimeClip = Sfx("Arrest Chime") ?? Sfx("ArrestChime") ?? chimeClip;
        tailClip = Sfx("Gun Tail") ?? Sfx("GunTail") ?? tailClip;
    }

    /// <summary>A city event (2x XP, Crime Wave...) starts: an alert (Event Alert, if it exists).</summary>
    public static void EventAlert()
    {
        Juice j = Ensure();
        if (!j.alertLoaded) { j.alertClip = Sfx("Event Alert"); j.alertLoaded = true; }
        if (j.alertClip != null)
            j.Play(j.alertClip, 0.8f, 1f);
    }

    private static AudioClip Make(string name, float seconds, int rate, System.Func<float, int, float> f,
        float lowNoise = 0f, float noiseDecay = 1f, System.Random rng = null)
    {
        int count = Mathf.CeilToInt(seconds * rate);
        var data = new float[count];
        float lp = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate;
            float v = f(t, i);
            if (lowNoise > 0f && rng != null)
            {
                lp += ((float)rng.NextDouble() * 2f - 1f - lp) * 0.02f; // low-passed noise
                v += lp * 6f * lowNoise * Mathf.Exp(-t * noiseDecay);
            }
            // Soft start so there's no click
            v *= Mathf.Clamp01(i / 40f);
            data[i] = Mathf.Clamp(v, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create(name, count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
