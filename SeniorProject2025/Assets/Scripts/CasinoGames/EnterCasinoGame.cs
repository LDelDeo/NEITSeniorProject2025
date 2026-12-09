using UnityEngine;
using TMPro;

public class EnterCasinoGame : MonoBehaviour
{
    [Header("Text")]
    public TMP_Text gameName;
    public GameObject pressEToPlay;

    [Header("Values")]
    public string nameOfGame;
    public string gameScene;

    [Header("Booleans")]
    public bool isInGameTrigger = false;
    private bool isLoading = false;

    void Start()
    {
        gameName.text = nameOfGame;
        pressEToPlay.SetActive(false);
    }

    void Update()
    {
        // isLoading stops a second E press from starting the scene load twice
        if (isInGameTrigger && !isLoading && (GameInput.Down(GameAction.Interact) && !ChatBox.BlocksKeys))
        {
            // Stays false if the load was blocked (online co-op), so E works again later
            isLoading = SceneHelper.SaveAndLoadScene(gameScene);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            pressEToPlay.SetActive(true);
            isInGameTrigger = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            pressEToPlay.SetActive(false);
            isInGameTrigger = false;
        }
    }
}

