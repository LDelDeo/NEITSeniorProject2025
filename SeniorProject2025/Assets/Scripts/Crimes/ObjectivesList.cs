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
    }

    // Shows the objective text while a crime with this tag exists
    public void AttachObjective(GameObject objectiveText, string crimeTag)
    {
        bool active = GameObject.FindWithTag(crimeTag) != null;
        if (objectiveText.activeSelf != active)
            objectiveText.SetActive(active);
    }
}
