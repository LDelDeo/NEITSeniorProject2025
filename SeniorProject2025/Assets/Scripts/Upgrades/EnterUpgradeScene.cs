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
        if (isInTrigger && !isLoading && (GameInput.Down(GameAction.Interact) && !ChatBox.BlocksKeys))
        {
            // The player upgrades NPC asks first: skill tree (this scene) or police officers
            if (gameScene != null && gameScene.Contains("Upgrade"))
            {
                if (!(OfficersScreen.IsOpen || StationScreen.IsOpen) && !PauseMenu.IsPausedNow)
                    OfficersScreen.OpenChoice(() => isLoading = SceneHelper.SaveAndLoadScene(gameScene));
                return;
            }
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
