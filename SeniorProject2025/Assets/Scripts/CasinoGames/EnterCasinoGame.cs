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
        // The name read backwards from the front of some machines, and "Slots" lost its last letter
        // to wrapping: keep it on one line and turn it to whoever is looking
        gameName.textWrappingMode = TextWrappingModes.NoWrap;
        gameName.overflowMode = TextOverflowModes.Overflow;
        if (pressEToPlay != null)
            pressEToPlay.SetActive(false);
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null || gameName == null)
            return;
        Vector3 away = gameName.transform.position - cam.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude > 0.01f && away.sqrMagnitude < 2500f)
            gameName.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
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
            if (pressEToPlay != null) pressEToPlay.SetActive(true);
            isInGameTrigger = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            if (pressEToPlay != null) pressEToPlay.SetActive(false);
            isInGameTrigger = false;
        }
    }
}

