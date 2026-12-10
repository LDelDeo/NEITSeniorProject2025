using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The parking ticket, built in code in the HUD style: a PARKING CITATION card with the plate,
/// where it happened, the violation and the fine, then a paper signature box. Sign with the left
/// mouse button, CLEAR wipes it, SUBMIT TICKET (lit once there's a signature) hands it in.
///
/// WriteTicket still does the drawing and the crime; it just draws on this card's box instead of
/// the prefab's (which stays switched on while the ticket is open, but invisible).
/// </summary>
public class TicketSkin : MonoBehaviour
{
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.5f);
    private static readonly Color Paper = new Color(0.95f, 0.94f, 0.90f);
    private static readonly Color Ink = new Color(0.08f, 0.12f, 0.32f);
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.88f);

    private static TicketSkin instance;

    private WriteTicket ticket;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform card;
    private TextMeshProUGUI number, plate, place, time, fine, signHint;
    private Image submitBg;
    private Button submit;
    private TextMeshProUGUI submitText;
    private bool open;
    private float openFor;

    public static void Ensure(WriteTicket ticket)
    {
        if (ticket == null)
            return;
        if (instance != null && instance.ticket == ticket)
            return;
        if (instance != null)
            Destroy(instance.gameObject);
        instance = new GameObject("TicketSkin").AddComponent<TicketSkin>();
        instance.ticket = ticket;
        instance.Build();
    }

    private void Build()
    {
        // The prefab's ticket: still there (WriteTicket lives on it) but not drawn
        CanvasGroup old = ticket.ticketPanel.GetComponent<CanvasGroup>();
        if (old == null) old = ticket.ticketPanel.AddComponent<CanvasGroup>();
        old.alpha = 0f;
        old.blocksRaycasts = false;
        old.interactable = false;

        RuntimeUI.EnsureEventSystem();
        canvas = RuntimeUI.CreateOverlayCanvas("TicketCanvas", 700);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();

        Image dim = RuntimeUI.Panel("Dim", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.55f));
        RuntimeUI.Stretch(dim.rectTransform);

        Image panel = RuntimeUI.Panel("Ticket", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 860f), RuntimeUI.PanelColor);
        card = panel.rectTransform;
        RuntimeUI.Panel("Stripe", card, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 860f), Gold).raycastTarget = false;

        TextMeshProUGUI head = RuntimeUI.Text("Head", card, "PARKING CITATION", 44, new Vector2(0f, 1f), new Vector2(380f, -56f), new Vector2(680f, 56f), TextAlignmentOptions.Left);
        head.fontStyle = FontStyles.Bold;
        number = RuntimeUI.Text("Number", card, "", 22, new Vector2(1f, 1f), new Vector2(-150f, -56f), new Vector2(240f, 30f), TextAlignmentOptions.Right);
        number.color = Gold;
        TextMeshProUGUI sub = RuntimeUI.Text("Sub", card, "CITY POLICE  /  TRAFFIC DIVISION", 20, new Vector2(0f, 1f), new Vector2(380f, -96f), new Vector2(680f, 28f), TextAlignmentOptions.Left);
        sub.color = Dim;

        plate = Field("PLATE", 0);
        place = Field("LOCATION", 1);
        Field("VIOLATION", 2).text = "Parked in a no-parking zone";
        time = Field("TIME", 3);
        fine = Field("FINE", 4);
        fine.color = Gold;

        // Signature: a paper box WriteTicket draws on
        TextMeshProUGUI sigHead = RuntimeUI.Text("SigHead", card, "DRIVER NOT PRESENT.  OFFICER'S SIGNATURE", 18, new Vector2(0f, 1f), new Vector2(380f, -520f), new Vector2(680f, 26f), TextAlignmentOptions.Left);
        sigHead.color = Dim;
        RawImage pad = new GameObject("SignaturePad", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        RectTransform padRect = pad.rectTransform;
        padRect.SetParent(card, false);
        padRect.anchorMin = padRect.anchorMax = new Vector2(0.5f, 1f);
        padRect.pivot = new Vector2(0.5f, 0.5f);
        padRect.anchoredPosition = new Vector2(0f, -640f);
        padRect.sizeDelta = new Vector2(680f, 200f);
        pad.color = Paper; // tints the white page; the ink stays dark
        RuntimeUI.Panel("Line", padRect, new Vector2(0.5f, 0f), new Vector2(0f, 46f), new Vector2(600f, 2f), new Color(0f, 0f, 0f, 0.35f)).raycastTarget = false;
        TextMeshProUGUI x = RuntimeUI.Text("X", padRect, "X", 30, new Vector2(0f, 0f), new Vector2(60f, 66f), new Vector2(40f, 40f));
        x.color = new Color(0f, 0f, 0f, 0.4f);
        signHint = RuntimeUI.Text("Hint", padRect, "SIGN HERE  (hold the left mouse button)", 20, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(600f, 30f));
        signHint.color = new Color(0f, 0f, 0f, 0.3f);

        ticket.brushColor = Ink;
        ticket.brushSize = 4;
        ticket.UseDrawArea(pad);

        Button clear = FlatButton("Clear", "CLEAR", new Vector2(-230f, 54f), new Vector2(220f, 64f), RowColor, Color.white);
        clear.onClick.AddListener(() => ticket.ClearCanvas());

        submit = FlatButton("Submit", "SUBMIT TICKET", new Vector2(110f, 54f), new Vector2(420f, 64f), Gold, new Color(0.05f, 0.06f, 0.1f));
        submitBg = (Image)submit.targetGraphic;
        submitText = submit.GetComponentInChildren<TextMeshProUGUI>();
        submit.onClick.AddListener(() =>
        {
            if (ticket.HasInk)
                ticket.TicketWrote();
        });

        canvas.gameObject.SetActive(false);
    }


    private TextMeshProUGUI Field(string label, int index)
    {
        float y = -160f - index * 62f;
        Image row = RuntimeUI.Panel("Field " + label, card, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(680f, 52f), RowColor);
        row.raycastTarget = false;
        TextMeshProUGUI l = RuntimeUI.Text("Label", row.transform, label, 18, new Vector2(0f, 0.5f), new Vector2(100f, 0f), new Vector2(170f, 30f), TextAlignmentOptions.Left);
        l.color = Dim;
        TextMeshProUGUI v = RuntimeUI.Text("Value", row.transform, "", 26, new Vector2(0f, 0.5f), new Vector2(430f, 0f), new Vector2(480f, 40f), TextAlignmentOptions.Left);
        v.fontStyle = FontStyles.Bold;
        return v;
    }

    private Button FlatButton(string name, string label, Vector2 pos, Vector2 size, Color color, Color textColor)
    {
        Image bg = RuntimeUI.Panel(name, card, new Vector2(0.5f, 0f), pos, size, color);
        Button b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        ColorBlock c = b.colors;
        c.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
        c.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        c.disabledColor = Color.white;
        b.colors = c;
        TextMeshProUGUI t = RuntimeUI.Text("Label", bg.transform, label, 26, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        t.fontStyle = FontStyles.Bold;
        t.color = textColor;
        ButtonJuice.Add(b);
        return b;
    }

    private void OnOpened()
    {
        number.text = "NO. " + Random.Range(100000, 999999);
        const string letters = "ABCDEFGHJKLMNPRSTUVWXYZ";
        string p = "";
        for (int i = 0; i < 3; i++) p += letters[Random.Range(0, letters.Length)];
        plate.text = p + " " + Random.Range(1000, 9999);
        place.text = LocalPlayer.Transform != null ? Districts.Names[Districts.Of(LocalPlayer.Transform.position)] : "City streets";
        time.text = System.DateTime.Now.ToString("ddd  HH:mm").ToUpperInvariant();
        int[] fines = { 75, 120, 150, 250 };
        fine.text = "$" + fines[Random.Range(0, fines.Length)];
        openFor = 0f;
    }

    private void Update()
    {
        if (ticket == null)
        {
            Destroy(gameObject);
            return;
        }

        bool shouldOpen = ticket.ticketPanel != null && ticket.ticketPanel.activeInHierarchy;
        if (shouldOpen != open)
        {
            open = shouldOpen;
            canvas.gameObject.SetActive(open);
            if (open) OnOpened();
        }
        if (!open)
            return;

        openFor += Time.unscaledDeltaTime;
        float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(openFor / 0.25f), 3f);
        group.alpha = e;
        card.anchoredPosition = new Vector2(0f, -40f * (1f - e));

        bool signed = ticket.HasInk;
        signHint.gameObject.SetActive(!signed);
        submit.interactable = signed;
        submitBg.color = signed ? Gold : new Color(0.22f, 0.24f, 0.29f, 1f);
        submitText.color = signed ? new Color(0.05f, 0.06f, 0.1f) : new Color(1f, 1f, 1f, 0.5f);
        submitText.text = signed ? "SUBMIT TICKET" : "SIGN TO SUBMIT";
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
