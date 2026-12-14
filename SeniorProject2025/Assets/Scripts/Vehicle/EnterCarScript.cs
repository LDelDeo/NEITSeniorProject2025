using UnityEngine;
using TMPro;

public class EnterCarScript : MonoBehaviour
{
    public GameObject enterText;
    public GameObject player;
    public GameObject car;  // Reference to the car in the scene
    public Camera carCamera;
    public Camera playerCamera;
    public Canvas carCanvas;
    public Canvas playerCanvas;
    public CarController carControllerScript;  // Reference to the car controller script
    private bool playerInTriggerZone = false;
    public bool isInCar = false;
    public GameObject carLights;
    public bool areLightsOn;
    public Transform playerInCarTransform;
    public Transform exitCarTransform;
    public Transform exitCarTransformRight;
    public Transform exitCarTransformBack;
    public Transform exitCarTransformFront;
    public Transform finalExit;
    public bool isBlocked;
    public Vector3 boxSize = new Vector3(2, 1, 2); 
    public LayerMask obstructionMask;
    public Transform lookForwardTransform;
    public FPController playerMovement;
    public FPShooting fpShooting;
    public DebugConsole debugConsole;
    public AudioSource sirenAudioSource;
    public AudioClip siren;
    /// <summary>How loud the siren plays (your car; the hired officers' cars use it too). It was ten times
    /// louder on the officers' cars and drowned everything out.</summary>
    public const float SirenVolume = 0.045f;
    public Animator gunAnim;
    public Animator exitCarText;
    private float carYaw;
    private Rigidbody playerRigidbody;

    void Awake()
    {
        LocalPlayer.Register(this);
    }

    void Start()
    {
        playerRigidbody = player.GetComponent<Rigidbody>();
        isInCar = GameSave.GetInt("IsInCar", 0) == 1;

        if (isInCar)
        {
            EnterCar();
            PlaySiren();

            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }
        else
        {
            carCamera.gameObject.SetActive(false);
            carCanvas.gameObject.SetActive(false);
            if (carControllerScript != null)
            {
                carControllerScript.enabled = false;
            }
        }
    }

    void Update()
    {

        if (!isInCar)
        {
            carControllerScript.rb.linearVelocity = new Vector3(0, 0, 0);
        }
        else
        {
            player.transform.position = playerInCarTransform.position;
            player.transform.rotation = car.transform.rotation * Quaternion.Euler(0, 180, 0);

            carYaw = car.transform.eulerAngles.y;
            // (Escape pauses in the car now, so no more "get out to pause" flash)
        }

        // If the player is in the trigger zone and presses the 'E' key. Not while paused or while a
        // crime results card is up: getting in under the card left you stuck in the car.
        // Getting out never needs the trigger: the car moves in physics steps and you're put back in your
        // seat each frame, so at speed you could drop out of its trigger for good and be stuck inside
        if ((playerInTriggerZone || isInCar) && (GameInput.Down(GameAction.Interact) && !ChatBox.BlocksKeys) && !debugConsole.consoleOpen && (isInCar || !fpShooting.isInNoWeaponZone) // driving into a safe zone used to lock you in
            && !PauseMenu.IsPausedNow && !CrimeStoppedCard.AnyOpen && (isInCar || playerMovement.enabled))
        {
            if (!isInCar)
            {
                EnterCar(); // Enter the car
            }
            else
            {
                ExitCar(); // Exit the car
            }
        }

        areLightsOn = carLights.activeSelf;

        CarLights();
    }

    private void CarLights()
    {
        if (!isInCar || !GameInput.Down(GameAction.Use) || ChatBox.BlocksKeys)
            return;

        carLights.SetActive(!carLights.activeSelf);
        areLightsOn = carLights.activeSelf;
        UpdateSiren();
    }

    private void PlaySiren()
    {
        if (sirenAudioSource != null && siren != null)
        {
            sirenAudioSource.clip = siren;
            sirenAudioSource.loop = true;
            sirenAudioSource.volume = SirenVolume;
            sirenAudioSource.Play();
        }
    }

    private void StopSiren()
    {
        if (sirenAudioSource != null && sirenAudioSource.isPlaying)
            sirenAudioSource.Stop();
    }

    // Siren follows the light bar
    private void UpdateSiren()
    {
        if (areLightsOn)
            PlaySiren();
        else
            StopSiren();
    }


    private void EnterCar()
    {
        playerMovement.enabled = false;
        player.transform.position = playerInCarTransform.position;
        playerRigidbody.useGravity = false;

        playerCamera.gameObject.SetActive(false);
        playerCanvas.gameObject.SetActive(false);
        fpShooting.enabled = false;

        carCamera.gameObject.SetActive(true);
        carCanvas.gameObject.SetActive(true);

        if (carControllerScript != null)
        {
            carControllerScript.enabled = true;
        }

        isInCar = true;
        enterText.SetActive(false);
        GameSave.SetInt("IsInCar", 1);

        UpdateSiren();
    }

    public void ExitCar()
    {
        StopSiren();

        exitCarText.GetComponent<TMP_Text>().color = new Color32(230,0,0,0);

        carControllerScript.OnExitCar();

        playerCamera.gameObject.SetActive(true);

        // Enable Player HUD
        playerCanvas.gameObject.SetActive(true);
        
        // Enable Player Shoot Script
        fpShooting.enabled = true;
        // Keep the car's heading but level it out
        car.transform.rotation = Quaternion.Euler(0, carYaw, 0);
        player.transform.rotation = Quaternion.identity;


        // Disable the car's camera and canvas
        carCamera.gameObject.SetActive(false); // Disable the car's camera
        carCanvas.gameObject.SetActive(false); // Disable the car's UI canvas

        playerRigidbody.useGravity = true;

        // Disable the car's controller script when the player is out of the car
        if (carControllerScript != null)
        {
            carControllerScript.enabled = false;
        }

        isInCar = false; // Player is now out of the car
        enterText.SetActive(true); // Show the 'Enter' text again

        // Pick the first exit spot that isn't blocked (priority order)
        Transform[] exits =
        {
            exitCarTransform,
            exitCarTransformRight,
            exitCarTransformBack,
            exitCarTransformFront
        };

        Transform chosenExit = null;
        foreach (Transform t in exits)
        {
            if (t != null && !CheckIfTransformIsBlocked(t.position, t.rotation))
            {
                chosenExit = t;
                break;
            }
        }

        // Fallback if somehow all are blocked
        if (chosenExit == null)
            chosenExit = exitCarTransformBack != null ? exitCarTransformBack : exitCarTransform;

        player.transform.position = chosenExit.position;
        if (playerRigidbody != null && !playerRigidbody.isKinematic) { playerRigidbody.linearVelocity = Vector3.zero; playerRigidbody.angularVelocity = Vector3.zero; }


        // Make Player look Forward
        player.transform.LookAt(lookForwardTransform.position);
        // Enable Player Movement Script and Character Controller
        playerMovement.enabled = true;
        GameSave.SetInt("IsInCar", isInCar ? 1 : 0);
    }

    public bool CheckIfTransformIsBlocked(Vector3 checkCenter, Quaternion checkRotation)
    {
        return Physics.CheckBox(checkCenter, boxSize * 0.5f, checkRotation, obstructionMask);
    }


    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("Player") && !fpShooting.isInNoWeaponZone)
        {
            enterText.SetActive(true); // Show the 'Enter' text when player enters the trigger
            playerInTriggerZone = true; // Set flag to true when player is in the trigger zone
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject.CompareTag("Player"))
        {
            enterText.SetActive(false); // Hide the 'Enter' text when player exits the trigger
            playerInTriggerZone = false; // Set flag to false when player exits the trigger zone
        }
    }

}
