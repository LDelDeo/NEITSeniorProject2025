using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dying and the hospital bill, in the HUD style.
///
/// While the screen fades to black: OFFICER DOWN in red, "Taking you to the hospital", and a thin
/// bar that fills with the fade. Back on your feet, the HOSPITAL BILL card: the charges line by
/// line (ambulance, patching you up, the Sergeant discount if you have it), the total, what you'll
/// have left, and one PAY button. PlayerHealth and MedicalBill still do the work; the prefab's bill
/// is kept but invisible, and PAY calls its PayFee.
/// </summary>
public class DeathSkin : MonoBehaviour
{
    private static readonly Color Red = new Color(0.95f, 0.28f, 0.25f);
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Dim = new Color(1f, 1f, 1f, 0.5f);
    private static readonly Color RowColor = new Color(0.05f, 0.07f, 0.12f, 0.88f);

    private static DeathSkin instance;

    private PlayerHealth health;
    private MedicalBill bill;

    private Canvas canvas;
    private CanvasGroup downGroup, billGroup;
    private RectTransform downBlock, billCard;
    private Image downBar;
    private TextMeshProUGUI ambulance, treatment, discount, total, after, payText;
    private Button pay;

    private bool dying;
    private bool billOpen;
    private float billFor;
    private float peakFade;

    public static void Ensure(PlayerHealth health)
    {
        if (health == null || (instance != null && instance.health == health))
            return;
        if (instance != null)
            Destroy(instance.gameObject);
        instance = new GameObject("DeathSkin").AddComponent<DeathSkin>();
        instance.health = health;
        instance.Build();
    }

    private void Build()
    {
        if (health.medicalBill != null)
        {
            bill = health.medicalBill.GetComponentInChildren<MedicalBill>(true);
            if (bill == null) bill = health.medicalBill.GetComponentInParent<MedicalBill>(true);
            CanvasGroup old = health.medicalBill.GetComponent<CanvasGroup>();
            if (old == null) old = health.medicalBill.AddComponent<CanvasGroup>();
            old.alpha = 0f;
            old.blocksRaycasts = false;
            old.interactable = false;
        }
        if (bill == null)
            bill = FindFirstObjectByType<MedicalBill>(FindObjectsInactive.Include);

        RuntimeUI.EnsureEventSystem();
        // Over the HUD's own black fade
        canvas = RuntimeUI.CreateOverlayCanvas("DeathCanvas", 650);
        canvas.transform.SetParent(transform, false);

        BuildDown();
        BuildBill();
    }

    private void BuildDown()
    {
        RectTransform layer = RuntimeUI.Rect("Down", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(layer);
        downGroup = layer.gameObject.AddComponent<CanvasGroup>();
        downGroup.blocksRaycasts = false;
        downGroup.alpha = 0f;

        downBlock = RuntimeUI.Rect("Block", layer, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(900f, 220f));
        RuntimeUI.Panel("Stripe", downBlock, new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(120f, 6f), Red).raycastTarget = false;
        TextMeshProUGUI title = RuntimeUI.Text("Title", downBlock, "OFFICER DOWN", 96, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(900f, 120f));
        title.fontStyle = FontStyles.Bold;
        title.color = Red;
        title.characterSpacing = 8f;
        TextMeshProUGUI sub = RuntimeUI.Text("Sub", downBlock, "Taking you to the hospital. Open crimes are cleared.", 26, new Vector2(0.5f, 0.5f), new Vector2(0f, -54f), new Vector2(900f, 36f));
        sub.color = Dim;

        Image back = RuntimeUI.Panel("BarBack", downBlock, new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(420f, 6f), new Color(1f, 1f, 1f, 0.12f));
        back.raycastTarget = false;
        downBar = RuntimeUI.Panel("Bar", back.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 6f), Red);
        downBar.rectTransform.pivot = new Vector2(0f, 0.5f);
        downBar.raycastTarget = false;
    }

    private void BuildBill()
    {
        RectTransform layer = RuntimeUI.Rect("Bill", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(layer);
        billGroup = layer.gameObject.AddComponent<CanvasGroup>();
        Image dim = RuntimeUI.Panel("Dim", layer, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.5f));
        RuntimeUI.Stretch(dim.rectTransform);

        Image panel = RuntimeUI.Panel("Card", layer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 560f), RuntimeUI.PanelColor);
        billCard = panel.rectTransform;
        RuntimeUI.Panel("Stripe", billCard, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 560f), Red).raycastTarget = false;

        // A little red cross
        RuntimeUI.Panel("CrossH", billCard, new Vector2(1f, 1f), new Vector2(-70f, -60f), new Vector2(40f, 12f), Red).raycastTarget = false;
        RuntimeUI.Panel("CrossV", billCard, new Vector2(1f, 1f), new Vector2(-70f, -60f), new Vector2(12f, 40f), Red).raycastTarget = false;

        TextMeshProUGUI head = RuntimeUI.Text("Head", billCard, "HOSPITAL BILL", 46, new Vector2(0f, 1f), new Vector2(320f, -56f), new Vector2(560f, 56f), TextAlignmentOptions.Left);
        head.fontStyle = FontStyles.Bold;
        TextMeshProUGUI sub = RuntimeUI.Text("Sub", billCard, "CITY GENERAL  /  EMERGENCY", 20, new Vector2(0f, 1f), new Vector2(320f, -96f), new Vector2(560f, 28f), TextAlignmentOptions.Left);
        sub.color = Dim;

        ambulance = Line("Ambulance ride", -160f, out _);
        treatment = Line("Patching you up", -220f, out _);
        discount = Line("Sergeant discount", -280f, out _);
        discount.color = new Color(0.35f, 0.9f, 0.45f);

        RuntimeUI.Panel("Rule", billCard, new Vector2(0.5f, 1f), new Vector2(0f, -324f), new Vector2(560f, 2f), new Color(1f, 1f, 1f, 0.15f)).raycastTarget = false;
        TextMeshProUGUI totalLabel = RuntimeUI.Text("TotalLabel", billCard, "TOTAL", 26, new Vector2(0f, 1f), new Vector2(200f, -366f), new Vector2(320f, 40f), TextAlignmentOptions.Left);
        totalLabel.fontStyle = FontStyles.Bold;
        total = RuntimeUI.Text("Total", billCard, "", 40, new Vector2(1f, 1f), new Vector2(-200f, -366f), new Vector2(320f, 50f), TextAlignmentOptions.Right);
        total.color = Gold;
        total.fontStyle = FontStyles.Bold;
        after = RuntimeUI.Text("After", billCard, "", 20, new Vector2(0.5f, 1f), new Vector2(0f, -412f), new Vector2(560f, 28f), TextAlignmentOptions.Right);
        after.color = Dim;

        Image payBg = RuntimeUI.Panel("Pay", billCard, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(560f, 72f), Gold);
        pay = payBg.gameObject.AddComponent<Button>();
        pay.targetGraphic = payBg;
        ColorBlock c = pay.colors;
        c.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
        c.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        pay.colors = c;
        pay.onClick.AddListener(Pay);
        ButtonJuice.Add(pay);
        payText = RuntimeUI.Text("Label", payBg.transform, "", 32, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 72f));
        payText.fontStyle = FontStyles.Bold;
        payText.color = new Color(0.05f, 0.06f, 0.1f);

        layer.gameObject.SetActive(false);
    }

    private TextMeshProUGUI Line(string label, float y, out TextMeshProUGUI labelText)
    {
        Image row = RuntimeUI.Panel("Line " + label, billCard, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(560f, 50f), RowColor);
        row.raycastTarget = false;
        labelText = RuntimeUI.Text("Label", row.transform, label, 24, new Vector2(0f, 0.5f), new Vector2(170f, 0f), new Vector2(300f, 36f), TextAlignmentOptions.Left);
        TextMeshProUGUI value = RuntimeUI.Text("Value", row.transform, "", 26, new Vector2(1f, 0.5f), new Vector2(-110f, 0f), new Vector2(180f, 36f), TextAlignmentOptions.Right);
        value.fontStyle = FontStyles.Bold;
        return value;
    }

    private bool paid;

    private void Pay()
    {
        if (paid)
            return;
        paid = true;
        if (bill != null)
            bill.PayFee();
        else if (health.medicalBill != null)
            health.medicalBill.SetActive(false);
        Play(MultiplayerUIStyle.Current.resultsCash);
    }

    private void Play(AudioClip clip)
    {
        if (clip == null)
            return;
        AudioSource src = GetComponent<AudioSource>();
        if (src == null)
        {
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
        }
        src.PlayOneShot(clip, 0.8f);
    }

    private void FillBill()
    {
        int fee = MedicalBill.Fee;
        int full = MedicalBill.BaseFee;
        int ride = Mathf.RoundToInt(full * 0.4f);
        ambulance.text = "$" + ride.ToString("N0");
        treatment.text = "$" + (full - ride).ToString("N0");
        bool off = fee < full;
        discount.transform.parent.gameObject.SetActive(off);
        discount.text = "-$" + (full - fee).ToString("N0");
        total.text = "$" + fee.ToString("N0");
        payText.text = "PAY  $" + fee.ToString("N0");

        PlayerData data = LocalPlayer.Data;
        if (data != null)
            after.text = "You'll have  $" + Mathf.Max(0, data.credits - fee).ToString("N0") + "  left";
        else
            after.text = "";
    }

    private void Update()
    {
        if (health == null)
        {
            Destroy(gameObject);
            return;
        }
        float dt = Time.unscaledDeltaTime;

        // OFFICER DOWN follows the HUD's own fade to black, and only for a death
        float fade = health.fadeImage != null ? health.fadeImage.color.a : 0f;
        bool respawning = health.playerStats != null && health.playerStats.isRespawning;
        if (respawning && !dying)
        {
            dying = true;
            peakFade = 0f;
        }
        if (dying)
        {
            peakFade = Mathf.Max(peakFade, fade);
            downGroup.alpha = fade;
            float fill = respawning ? fade * 0.5f : 0.5f + 0.5f * (1f - fade);
            downBar.rectTransform.sizeDelta = new Vector2(420f * Mathf.Clamp01(fill), 6f);
            downBlock.localScale = Vector3.one * (1f + 0.04f * (1f - fade));
            if (!respawning && fade <= 0.01f && peakFade > 0.5f)
            {
                dying = false;
                downGroup.alpha = 0f;
            }
        }
        else
        {
            downGroup.alpha = 0f;
        }

        // The bill
        bool billShown = health.medicalBill != null && health.medicalBill.activeInHierarchy;
        if (billShown != billOpen)
        {
            billOpen = billShown;
            billGroup.gameObject.SetActive(billOpen);
            billFor = 0f;
            if (billOpen)
            {
                paid = false;
                FillBill();
                Play(MultiplayerUIStyle.Current.resultsTick);
            }
        }
        if (billOpen)
        {
            billFor += dt;
            float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(billFor / 0.3f), 3f);
            billGroup.alpha = e;
            billCard.anchoredPosition = new Vector2(0f, -50f * (1f - e));
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || GameInput.ConfirmPressed)
                Pay();
        }
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
