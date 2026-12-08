using TMPro;
using UnityEngine;

public class EnterUpgradeScene : MonoBehaviour
{
    [Header("Text")]
    public TMP_Text upgradeName;
    public GameObject pressEToUpgrade;

    [Header("Values")]
    public string nameOfUpgrade;
    public string gameScene;

    [Header("Booleans")]
    public bool isInTrigger = false;
    private bool isLoading = false;

    void Start()
    {
        upgradeName.text = nameOfUpgrade;
        pressEToUpgrade.SetActive(false);
    }

    void Update()
    {
        // isLoading stops a second E press from starting the scene load twice
        if (isInTrigger && !isLoading && (Input.GetKeyDown(KeyCode.E) && !ChatBox.BlocksKeys))
        {
            // Stays false if the load was blocked (online co-op), so E works again later
            isLoading = SceneHelper.SaveAndLoadScene(gameScene);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            pressEToUpgrade.SetActive(true);
            isInTrigger = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            pressEToUpgrade.SetActive(false);
            isInTrigger = false;
        }
    }
}
