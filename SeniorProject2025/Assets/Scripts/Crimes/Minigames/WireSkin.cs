using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The bomb's wire cutting, built in code in the HUD style: a DEFUSE card with a blinking ARMED
/// light, the wire to cut in its own colour, and the bomb's box with three wires (in a new order
/// every time). Hover a wire and it lights up; click to cut it and it snaps in two. The card goes
/// green (DEFUSED) or flashes red (WRONG WIRE).
///
/// WireCut still decides everything: clicking a wire here presses the prefab's own wire button,
/// and the prefab's panel stays switched on while open, just invisible.
/// </summary>
public class WireSkin : MonoBehaviour
{
    private static readonly Color Red = new Color(0.95f, 0.25f, 0.22f);
    private static readonly Color Blue = new Color(0.25f, 0.55f, 1f);
    private static readonly Color Yellow = new Color(1f, 0.85f, 0.2f);
    private static readonly Color Good = new Color(0.35f, 0.90f, 0.45f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.5f);

    private const float WireLength = 560f;

    private static WireSkin instance;

    private class Wire
    {
        public string name;
        public Color color;
        public Button source;
        public RectTransform row, left, right;
        public Image leftImg, rightImg, glow;
        public bool hot, cut;
        public float cutAge;
    }

    private WireCut game;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform card;
    private Image stripe, led, flash;
    private TextMeshProUGUI title, order, status;
    private readonly List<Wire> wires = new List<Wire>();
    private bool open, resolved;
    private float openFor, closeFor = -1f, flashAge = 99f;

    public static void Ensure(WireCut game)
    {
        if (game == null)
            return;
        if (instance != null && instance.game == game)
            return;
        if (instance != null)
            Destroy(instance.gameObject);
        instance = new GameObject("WireSkin").AddComponent<WireSkin>();
        instance.game = game;
        instance.Build();
    }

    private void Build()
    {
        CanvasGroup old = game.wireMinigameUI.GetComponent<CanvasGroup>();
        if (old == null) old = game.wireMinigameUI.AddComponent<CanvasGroup>();
        old.alpha = 0f;
        old.blocksRaycasts = false;
        old.interactable = false;

        RuntimeUI.EnsureEventSystem();
        canvas = RuntimeUI.CreateOverlayCanvas("WireCanvas", 700);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();

        Image dim = RuntimeUI.Panel("Dim", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.6f));
        RuntimeUI.Stretch(dim.rectTransform);

        Image panel = RuntimeUI.Panel("Bomb", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 640f), RuntimeUI.PanelColor);
        card = panel.rectTransform;
        stripe = RuntimeUI.Panel("Stripe", card, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 640f), Red);
        stripe.raycastTarget = false;

        title = RuntimeUI.Text("Title", card, "DEFUSE THE BOMB", 44, new Vector2(0f, 1f), new Vector2(380f, -56f), new Vector2(680f, 56f), TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        TextMeshProUGUI sub = RuntimeUI.Text("Sub", card, "One cut. Get it wrong and it goes off.", 22, new Vector2(0f, 1f), new Vector2(380f, -98f), new Vector2(680f, 30f), TextAlignmentOptions.Left);
        sub.color = Dim;

        led = RuntimeUI.Panel("Led", card, new Vector2(1f, 1f), new Vector2(-150f, -56f), new Vector2(18f, 18f), Red);
        led.raycastTarget = false;
        TextMeshProUGUI armed = RuntimeUI.Text("Armed", card, "ARMED", 22, new Vector2(1f, 1f), new Vector2(-80f, -56f), new Vector2(100f, 30f), TextAlignmentOptions.Left);
        armed.color = Red;
        armed.fontStyle = FontStyles.Bold;

        order = RuntimeUI.Text("Order", card, "", 36, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(740f, 50f));
        order.fontStyle = FontStyles.Bold;

        // The bomb's box
        Image box = RuntimeUI.Panel("Box", card, new Vector2(0.5f, 0f), new Vector2(0f, 210f), new Vector2(740f, 300f), new Color(0.03f, 0.04f, 0.07f, 1f));
        box.raycastTarget = false;
        Outline o = box.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(1f, 1f, 1f, 0.08f);
        o.effectDistance = new Vector2(2f, -2f);
        RuntimeUI.Panel("TermL", box.transform, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(36f, 260f), new Color(0.2f, 0.22f, 0.26f)).raycastTarget = false;
        RuntimeUI.Panel("TermR", box.transform, new Vector2(1f, 0.5f), new Vector2(-40f, 0f), new Vector2(36f, 260f), new Color(0.2f, 0.22f, 0.26f)).raycastTarget = false;

        AddWire(box.rectTransform, "Red", Red, game.redWireButton);
        AddWire(box.rectTransform, "Blue", Blue, game.blueWireButton);
        AddWire(box.rectTransform, "Yellow", Yellow, game.yellowWireButton);

        status = RuntimeUI.Text("Status", card, "", 26, new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(740f, 36f));

        flash = RuntimeUI.Panel("Flash", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(1f, 0.2f, 0.1f, 0f));
        RuntimeUI.Stretch(flash.rectTransform);
        flash.raycastTarget = false;

        canvas.gameObject.SetActive(false);
    }

    private void AddWire(RectTransform box, string name, Color color, Button source)
    {
        var w = new Wire { name = name, color = color, source = source };
        w.row = RuntimeUI.Rect("Wire " + name, box, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(WireLength + 40f, 70f));
        Image hit = w.row.gameObject.AddComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0f); // the click area

        w.glow = RuntimeUI.Panel("Glow", w.row, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(WireLength, 34f), new Color(color.r, color.g, color.b, 0f));
        w.glow.raycastTarget = false;
        w.leftImg = RuntimeUI.Panel("Left", w.row, new Vector2(0.5f, 0.5f), new Vector2(-WireLength * 0.25f, 0f), new Vector2(WireLength * 0.5f, 16f), color);
        w.rightImg = RuntimeUI.Panel("Right", w.row, new Vector2(0.5f, 0.5f), new Vector2(WireLength * 0.25f, 0f), new Vector2(WireLength * 0.5f, 16f), color);
        w.leftImg.raycastTarget = w.rightImg.raycastTarget = false;
        w.left = w.leftImg.rectTransform;
        w.right = w.rightImg.rectTransform;

        TechShopRow ev = w.row.gameObject.AddComponent<TechShopRow>();
        ev.enter = () => w.hot = true;
        ev.exit = () => w.hot = false;
        ev.click = () => Cut(w);
        wires.Add(w);
    }

    private void Cut(Wire w)
    {
        if (resolved || w.cut || game.WireChosen || w.source == null)
            return;
        bool right = w.name == game.CorrectWire;
        w.cut = true;
        w.cutAge = 0f;
        resolved = true;
        w.source.onClick.Invoke(); // WireCut takes it from here

        if (right)
        {
            title.text = "DEFUSED";
            title.color = Good;
            stripe.color = Good;
            led.color = Good;
            status.text = "Nice and steady. The bomb is safe.";
            status.color = Good;
        }
        else
        {
            title.text = "WRONG WIRE";
            title.color = Red;
            status.text = "";
            flashAge = 0f;
        }
    }

    private void OnOpened()
    {
        openFor = 0f;
        closeFor = -1f;
        resolved = false;
        flashAge = 99f;
        title.text = "DEFUSE THE BOMB";
        title.color = Color.white;
        stripe.color = Red;
        status.text = "";

        string correct = game.CorrectWire ?? "Red";
        Color c = correct == "Blue" ? Blue : correct == "Yellow" ? Yellow : Red;
        order.text = "CUT THE <color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + correct.ToUpperInvariant() + "</color> WIRE";

        // A new order every time
        for (int i = wires.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (wires[i], wires[j]) = (wires[j], wires[i]);
        }
        for (int i = 0; i < wires.Count; i++)
        {
            Wire w = wires[i];
            w.row.anchoredPosition = new Vector2(0f, 90f - 90f * i);
            w.cut = false;
            w.hot = false;
            w.left.anchoredPosition = new Vector2(-WireLength * 0.25f, 0f);
            w.right.anchoredPosition = new Vector2(WireLength * 0.25f, 0f);
            w.left.localRotation = w.right.localRotation = Quaternion.identity;
        }
    }

    private void Update()
    {
        if (game == null)
        {
            Destroy(gameObject);
            return;
        }
        float dt = Time.unscaledDeltaTime;

        bool sourceOpen = game.IsOpen;
        if (sourceOpen && !open)
        {
            open = true;
            canvas.gameObject.SetActive(true);
            OnOpened();
        }
        else if (!sourceOpen && open && closeFor < 0f)
        {
            closeFor = 0f; // fade out after the result has shown
        }

        if (!open)
            return;

        openFor += dt;
        float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(openFor / 0.25f), 3f);
        float a = e;
        if (closeFor >= 0f)
        {
            closeFor += dt;
            a *= 1f - Mathf.Clamp01((closeFor - 0.3f) / 0.3f);
            if (closeFor > 0.6f)
            {
                open = false;
                canvas.gameObject.SetActive(false);
                return;
            }
        }
        group.alpha = a;
        group.blocksRaycasts = closeFor < 0f;
        card.anchoredPosition = new Vector2(0f, -40f * (1f - e));

        // The ARMED light blinks, faster once it's cut wrong
        if (!resolved || title.text != "DEFUSED")
            led.color = new Color(Red.r, Red.g, Red.b, Mathf.PingPong(openFor * 2.5f, 1f) > 0.5f ? 1f : 0.25f);

        foreach (Wire w in wires)
        {
            float thick = w.hot && !resolved ? 22f : 16f;
            w.leftImg.rectTransform.sizeDelta = new Vector2(WireLength * 0.5f, Mathf.Lerp(w.left.sizeDelta.y, thick, 1f - Mathf.Exp(-18f * dt)));
            w.rightImg.rectTransform.sizeDelta = w.left.sizeDelta;
            Color g = w.glow.color;
            g.a = Mathf.Lerp(g.a, w.hot && !resolved ? 0.25f : 0f, 1f - Mathf.Exp(-14f * dt));
            w.glow.color = g;

            // Snapped: the two ends spring apart and droop
            if (w.cut)
            {
                w.cutAge += dt;
                float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(w.cutAge / 0.25f), 3f);
                w.left.anchoredPosition = new Vector2(-WireLength * 0.25f - 24f * t, -10f * t);
                w.right.anchoredPosition = new Vector2(WireLength * 0.25f + 24f * t, -10f * t);
                w.left.localRotation = Quaternion.Euler(0f, 0f, -6f * t);
                w.right.localRotation = Quaternion.Euler(0f, 0f, 6f * t);
            }
        }

        if (flashAge < 0.6f)
        {
            flashAge += dt;
            flash.color = new Color(1f, 0.2f, 0.1f, 0.5f * (1f - Mathf.Clamp01(flashAge / 0.6f)));
            card.anchoredPosition += new Vector2(Mathf.Sin(flashAge * 90f) * 10f * (1f - flashAge / 0.6f), 0f);
        }
        else
        {
            flash.color = new Color(1f, 0.2f, 0.1f, 0f);
        }
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
