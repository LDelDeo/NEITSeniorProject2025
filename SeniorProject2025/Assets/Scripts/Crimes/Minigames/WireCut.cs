using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class WireCut : MonoBehaviour
{
    public GameObject wireMinigameUI;
    public Button redWireButton;
    public Button blueWireButton;
    public Button yellowWireButton;
    public TMP_Text feedbackText;

    private PlayerStats playerStats;
    private PlayerHealth playerHealth;

    public FPController fPController;
    public FPShooting fPShooting;

    public bool doneCorrectly;

    /// <summary>When any wire game was last won (Time.time), so the bomb sees the win whichever
    /// copy of this script the player used.</summary>
    public static float LastDefusedAt = -100f;

    private string correctWire;
    private bool wireChosen;
    public AudioSource explosion;

    private static readonly string[] Wires = { "Red", "Blue", "Yellow" };

    /// <summary>For the code-built bomb (<see cref="WireSkin"/>).</summary>
    public string CorrectWire => correctWire;
    public bool WireChosen => wireChosen;
    public bool IsOpen => wireMinigameUI != null && wireMinigameUI.activeInHierarchy;

    void Start()
    {
        if (playerHealth == null)
            playerHealth = LocalPlayer.Health;

        if (playerStats == null)
            playerStats = LocalPlayer.Stats;
    }

    private void Update()
    {
        if (playerStats.isRespawning && wireMinigameUI.activeSelf)
            CloseMinigame();
    }

    public void StartMinigame()
    {
        doneCorrectly = false;
        wireChosen = false;

        wireMinigameUI.SetActive(true);
        correctWire = Wires[Random.Range(0, Wires.Length)];

        feedbackText.text = $"Cut the <b><color={correctWire.ToLower()}>{correctWire}</color></b> wire!";

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        fPController.enabled = false;
        fPShooting.enabled = false;

        // Clear first so walking into the bomb twice doesn't stack duplicate listeners
        RemoveWireListeners();
        redWireButton.onClick.AddListener(() => CutWire("Red"));
        blueWireButton.onClick.AddListener(() => CutWire("Blue"));
        yellowWireButton.onClick.AddListener(() => CutWire("Yellow"));
    }

    private void CutWire(string chosenWire)
    {
        // Ignore extra clicks during the half second before the UI closes
        if (wireChosen)
            return;
        wireChosen = true;

        if (chosenWire == correctWire)
        {
            feedbackText.text = "Success! You cut the right wire!";
            doneCorrectly = true;
            LastDefusedAt = Time.time;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            SteamAchievementsManager.Unlock("tierThreeCrime");
        }
        else
        {
            feedbackText.text = "Wrong Wire";
            doneCorrectly = false;

            // Player Death/Explosion
            playerHealth.playerDied();
            explosion.Play();
        }

        Invoke(nameof(CloseMinigame), 0.5f);
        if (doneCorrectly)
            Invoke(nameof(ReleaseIfUnclaimed), 2f);
    }

    // The bomb crime picks up doneCorrectly and shows the win screen (which hands the controls
    // back). If no bomb claimed it, don't leave the player frozen with the cursor out.
    private void ReleaseIfUnclaimed()
    {
        if (!doneCorrectly)
            return;
        doneCorrectly = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        fPController.enabled = true;
        fPShooting.enabled = true;
    }

    private void CloseMinigame()
    {
        wireMinigameUI.SetActive(false);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        fPController.enabled = false;
        fPShooting.enabled = false;

        RemoveWireListeners();
    }

    private void RemoveWireListeners()
    {
        redWireButton.onClick.RemoveAllListeners();
        blueWireButton.onClick.RemoveAllListeners();
        yellowWireButton.onClick.RemoveAllListeners();
    }
}
