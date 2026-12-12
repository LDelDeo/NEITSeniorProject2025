using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The crosshair, drawn in place of the old single dot (FPShooting's reticle image, which now only
/// marks where it sits). It changes with the weapon:
///   Pistol: a dot and four ticks. The ticks kick out on each shot and settle back, spread wide and
///           dim while sprinting (you can't shoot), and turn into a spinning ring while reloading.
///           The dot turns amber on low ammo.
///   Baton:  a dot inside a thin ring. The ring tightens when something you can hit is in reach,
///           and pulses on each swing.
/// Both turn red on a target, fade while the shield is up, and follow Settings > Crosshair / Size.
/// </summary>
public class Crosshair : MonoBehaviour
{
    private static readonly Color Normal = Color.white;
    private static readonly Color OnTarget = new Color(1f, 0.25f, 0.22f);
    private static readonly Color LowAmmo = new Color(1f, 0.76f, 0.3f);
    private static readonly Color Shadow = new Color(0f, 0f, 0f, 0.55f);

    private const float TickLength = 9f, TickWidth = 2f, BaseGap = 7f;
    private const float RingSize = 26f, RingTight = 19f;

    private RectTransform root;
    private CanvasGroup group;
    private Image dot;
    private readonly RectTransform[] ticks = new RectTransform[4];
    private readonly Image[] tickImages = new Image[4];
    private RectTransform ring, ringShadow, spinner;
    private Image ringImage, spinnerImage;
    private Image track; // faint full ring under the reload spinner

    private float kick;        // extra tick gap from shooting
    private float swingPulse;  // baton ring pulse
    private float gap = BaseGap;
    private float ringSize = RingSize;
    private Color color = Normal;
    private float ticksAlpha = 1f, ringAlpha, spinnerAlpha;

    private static Sprite ringSprite, arcSprite;

    /// <summary>Builds the crosshair next to the old reticle image (same canvas, so it hides with the HUD).</summary>
    public static Crosshair Create(Image oldReticle)
    {
        RectTransform at = oldReticle.rectTransform;
        var go = new GameObject("Crosshair", typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)go.transform;
        rt.SetParent(at.parent, false);
        rt.anchorMin = at.anchorMin;
        rt.anchorMax = at.anchorMax;
        rt.anchoredPosition = at.anchoredPosition;
        rt.sizeDelta = new Vector2(80f, 80f);
        rt.SetSiblingIndex(at.GetSiblingIndex() + 1);
        oldReticle.enabled = false;
        var c = go.AddComponent<Crosshair>();
        c.Build(rt);
        return c;
    }

    private void Build(RectTransform rt)
    {
        root = rt;
        group = rt.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // Baton ring (with a dark ring behind it so it reads on bright skies)
        ringShadow = MakeImage("RingShadow", RingSprite, Shadow, RingSize + 2f).rectTransform;
        ringImage = MakeImage("Ring", RingSprite, Normal, RingSize);
        ring = ringImage.rectTransform;

        // Reload spinner
        track = MakeImage("ReloadTrack", RingSprite, Normal, 24f);
        spinnerImage = MakeImage("Reload", ArcSprite, Normal, 24f);
        spinner = spinnerImage.rectTransform;

        // Pistol ticks
        for (int i = 0; i < 4; i++)
        {
            Image t = MakeImage("Tick", null, Normal, 0f);
            bool vertical = i % 2 == 0;
            t.rectTransform.sizeDelta = vertical ? new Vector2(TickWidth, TickLength) : new Vector2(TickLength, TickWidth);
            Outline o = t.gameObject.AddComponent<Outline>();
            o.effectColor = Shadow;
            o.effectDistance = new Vector2(1f, -1f);
            ticks[i] = t.rectTransform;
            tickImages[i] = t;
        }

        dot = MakeImage("Dot", null, Normal, 0f);
        dot.rectTransform.sizeDelta = new Vector2(4f, 4f);
        Outline d = dot.gameObject.AddComponent<Outline>();
        d.effectColor = Shadow;
        d.effectDistance = new Vector2(1f, -1f);
    }

    private Image MakeImage(string name, Sprite sprite, Color c, float size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(root, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>A shot was fired: kick the ticks out.</summary>
    public void Kick()
    {
        kick = Mathf.Min(kick + 8f, 16f);
        gap = BaseGap + kick; // snaps out, then settles back
    }

    /// <summary>A baton swing: pulse the ring.</summary>
    public void Swing() => swingPulse = 1f;

    /// <summary>Called every frame by FPShooting.</summary>
    public void Tick(FPShooting.WeaponType weapon, bool onTarget, bool reloading, bool sprinting, bool blocking, bool lowAmmo, bool safeZone = false)
    {
        float dt = Time.unscaledDeltaTime;
        bool gun = weapon == FPShooting.WeaponType.Gun;
        bool baton = weapon == FPShooting.WeaponType.Melee;

        // Settings > Gameplay
        // In a safe zone (no weapon out) just the dot shows, to aim at people and counters
        bool show = GameSettings.On(GameSettings.Crosshair) && (weapon != FPShooting.WeaponType.None || safeZone);
        float size = GameSettings.Get(GameSettings.CrosshairSize);
        root.localScale = new Vector3(size, size, 1f);
        float targetAlpha = !show ? 0f : blocking ? 0.3f : 1f;
        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, dt * 8f);

        // Colour: red on a target, amber dot when the magazine is nearly empty
        Color want = onTarget ? OnTarget : Normal;
        color = Color.Lerp(color, want, 1f - Mathf.Exp(-20f * dt));

        // Pistol ticks
        kick = Mathf.MoveTowards(kick, 0f, dt * (24f + kick * 4f));
        float wantGap = BaseGap + kick + (sprinting ? 7f : 0f) - (onTarget ? 1.5f : 0f);
        gap = Mathf.Lerp(gap, wantGap, 1f - Mathf.Exp(-25f * dt));
        float wantTicks = gun && !reloading ? (sprinting ? 0.35f : 1f) : 0f;
        ticksAlpha = Mathf.MoveTowards(ticksAlpha, wantTicks, dt * 10f);
        float reach = gap + TickLength / 2f;
        ticks[0].anchoredPosition = new Vector2(0f, reach);
        ticks[1].anchoredPosition = new Vector2(reach, 0f);
        ticks[2].anchoredPosition = new Vector2(0f, -reach);
        ticks[3].anchoredPosition = new Vector2(-reach, 0f);
        for (int i = 0; i < 4; i++)
            tickImages[i].color = WithAlpha(color, ticksAlpha);

        // Reload spinner
        spinnerAlpha = Mathf.MoveTowards(spinnerAlpha, gun && reloading ? 1f : 0f, dt * 10f);
        spinnerImage.color = WithAlpha(Normal, spinnerAlpha * 0.9f);
        track.color = WithAlpha(Normal, spinnerAlpha * 0.25f);
        spinner.localRotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * 420f);

        // Baton ring
        swingPulse = Mathf.MoveTowards(swingPulse, 0f, dt * 5f);
        float wantRing = (onTarget ? RingTight : RingSize) + swingPulse * 10f;
        ringSize = Mathf.Lerp(ringSize, wantRing, 1f - Mathf.Exp(-22f * dt));
        ringAlpha = Mathf.MoveTowards(ringAlpha, baton ? 1f : 0f, dt * 10f);
        ring.sizeDelta = new Vector2(ringSize, ringSize);
        ringShadow.sizeDelta = new Vector2(ringSize + 2f, ringSize + 2f);
        ringImage.color = WithAlpha(color, ringAlpha * (onTarget ? 1f : 0.75f));
        ringShadow.GetComponent<Image>().color = WithAlpha(Shadow, ringAlpha * Shadow.a);

        // Centre dot (hidden while the reload spinner runs)
        Color dotColor = gun && lowAmmo && !onTarget ? LowAmmo : color;
        dot.color = WithAlpha(dotColor, 1f - spinnerAlpha);
    }

    private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

    // ---------------------------------------------------------------- Sprites

    // A thin, anti-aliased ring
    private static Sprite RingSprite
    {
        get
        {
            if (ringSprite == null)
                ringSprite = MakeRing(0.86f, 0.1f, 360f);
            return ringSprite;
        }
    }

    // A third of a ring with a fading tail (the reload spinner)
    private static Sprite ArcSprite
    {
        get
        {
            if (arcSprite == null)
                arcSprite = MakeRing(0.86f, 0.12f, 130f);
            return arcSprite;
        }
    }

    private static Sprite MakeRing(float radius, float halfWidth, float span)
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float px = 1f / (n / 2f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Vector2 v = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f) / (n / 2f);
                float r = v.magnitude;
                float a = Mathf.Clamp01((halfWidth - Mathf.Abs(r - radius)) / px);
                if (span < 360f)
                {
                    float ang = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg; // 0 at the top, clockwise
                    if (ang < 0f) ang += 360f;
                    a *= ang <= span ? Mathf.Pow(1f - ang / span, 0.6f) : 0f;
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
    }
}
