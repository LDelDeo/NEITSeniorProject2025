using TMPro;
using UnityEngine;

public class ObjectivesList : MonoBehaviour
{
    // Tier 1
    public GameObject objectiveIP;
    public GameObject objectiveG;

    // Tier 2
    public GameObject objectiveA;
    public GameObject objectiveDD;
    public GameObject objectiveV;

    // Tier 3
    public GameObject objectiveAR;
    public GameObject objectiveBP;

    // Crimes don't spawn often, so a few checks per second is plenty
    private const float RefreshInterval = 0.25f;
    private float refreshTimer;

    // The old text list is replaced by the ACTIVE CRIMES card (CrimesHud)
    void Start()
    {
        CrimesHud.Ensure(gameObject);
        CompassHud.Ensure(gameObject);
        foreach (GameObject entry in new[] { objectiveIP, objectiveG, objectiveA, objectiveDD, objectiveV, objectiveAR, objectiveBP })
        {
            // Hide only the old list's container: the crime complete screen is also put on this
            // canvas, so switching the whole canvas off hid that too
            Transform list = entry != null ? entry.transform.parent : null;
            if (list != null && list.GetComponent<Canvas>() == null)
            {
                CanvasGroup g = list.GetComponent<CanvasGroup>();
                if (g == null)
                    g = list.gameObject.AddComponent<CanvasGroup>();
                g.alpha = 0f;
                g.blocksRaycasts = false;
                g.interactable = false;
                break;
            }
        }
    }

    void Update()
    {
        refreshTimer -= Time.deltaTime;
        if (refreshTimer > 0f)
            return;
        refreshTimer = RefreshInterval;

        AttachObjective(objectiveIP, "crimeOne");
        AttachObjective(objectiveG, "crimeTwo");
        AttachObjective(objectiveA, "crimeThree");
        AttachObjective(objectiveDD, "crimeFour");
        AttachObjective(objectiveV, "crimeSeven");
        AttachObjective(objectiveAR, "crimeFive");
        AttachObjective(objectiveBP, "crimeSix");
        ShowExtra(ref objectivePursuit, objectiveV, "Reckless Driving", PursuitCrime.AnyActive);
        ShowExtra(ref objectiveHeist, objectiveAR, CasinoHeist.Current != null ? CasinoHeist.Current.Title : "Casino Heist", CasinoHeist.AnyActive, "Tier IV");
        Layout();
    }

    // ---------------------------------------------------------------- Layout
    // Every entry sits at the same spot in the scene, so two crimes at once overlapped. Stack the
    // active ones instead, one "Tier" heading per tier, a bit smaller, without the "*" bullets.

    private const float EntryScale = 0.75f;
    private const float LineHeight = 20f;   // between the Tier and Crime lines in an entry
    private const float GroupGap = 8f;
    private static readonly string[] TierNames = { "Tier I", "Tier II", "Tier III", "Tier IV" };

    private bool cleaned;

    private void Layout()
    {
        GameObject[] order = { objectiveIP, objectiveG, objectiveA, objectiveDD, objectiveV, objectivePursuit, objectiveAR, objectiveBP, objectiveHeist };
        int[] tiers = { 0, 0, 1, 1, 1, 1, 2, 2, 3 };

        if (!cleaned)
        {
            cleaned = true;
            for (int i = 0; i < order.Length; i++)
                Clean(order[i], tiers[i]);
        }

        float y = 0f;
        int lastTier = -1;
        for (int i = 0; i < order.Length; i++)
        {
            GameObject entry = order[i];
            if (entry == null || !entry.activeSelf)
                continue;
            bool header = tiers[i] != lastTier;
            lastTier = tiers[i];

            Transform tierLine = entry.transform.Find("Tier");
            if (tierLine != null && tierLine.gameObject.activeSelf != header)
                tierLine.gameObject.SetActive(header);

            var rect = (RectTransform)entry.transform;
            rect.localScale = new Vector3(EntryScale, EntryScale, 1f);
            if (header)
            {
                if (y < 0f) y -= GroupGap * EntryScale;
                rect.anchoredPosition = new Vector2(0f, y);
                y -= LineHeight * 2f * EntryScale;
            }
            else
            {
                // No heading: move up a line so the crime sits right under the one before
                rect.anchoredPosition = new Vector2(0f, y + LineHeight * EntryScale);
                y -= LineHeight * EntryScale;
            }
        }
    }

    // Same heading style for every tier ("Tier 1" / "Tier II" were mixed) and no "*" bullet
    private static void Clean(GameObject entry, int tier)
    {
        if (entry == null)
            return;
        Transform tierLine = entry.transform.Find("Tier");
        TMP_Text tierText = tierLine != null ? tierLine.GetComponent<TMP_Text>() : null;
        if (tierText != null)
            tierText.text = TierNames[tier];
        Transform crimeLine = entry.transform.Find("Crime");
        TMP_Text crimeText = crimeLine != null ? crimeLine.GetComponent<TMP_Text>() : null;
        if (crimeText != null)
            crimeText.text = crimeText.text.TrimStart('*', '-', ' ');
    }

    // Crimes added later without a scene entry (or a tag): a copy of another entry, renamed
    private GameObject objectivePursuit, objectiveHeist;

    private void ShowExtra(ref GameObject entry, GameObject template, string name, bool active, string tierName = null)
    {
        if (entry == null)
        {
            if (!active || template == null)
                return;
            entry = Instantiate(template, template.transform.parent);
            entry.name = "Objective" + name;
            Transform crimeLine = entry.transform.Find("Crime");
            TMP_Text crimeText = crimeLine != null ? crimeLine.GetComponent<TMP_Text>() : null;
            if (crimeText != null)
                crimeText.text = name;
            Transform tierLine = entry.transform.Find("Tier");
            TMP_Text tierText = tierLine != null ? tierLine.GetComponent<TMP_Text>() : null;
            if (tierText != null && tierName != null)
                tierText.text = tierName;
        }
        else if (active)
        {
            // The same entry serves both tier 4s (casino heist, bank robbery): keep its name current
            Transform crimeLine = entry.transform.Find("Crime");
            TMP_Text crimeText = crimeLine != null ? crimeLine.GetComponent<TMP_Text>() : null;
            if (crimeText != null && crimeText.text != name)
                crimeText.text = name;
        }
        if (entry.activeSelf != active)
            entry.SetActive(active);
    }

    // Shows the objective text while a crime with this tag exists
    public void AttachObjective(GameObject objectiveText, string crimeTag)
    {
        bool active = GameObject.FindWithTag(crimeTag) != null;
        if (objectiveText.activeSelf != active)
            objectiveText.SetActive(active);
    }
}
