using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem;

public class PauseMenu : MonoBehaviour
{
    [Header("UI")]
    public GameObject pauseMenu;
    public Button resumeButton;
    public Button optionsButton;
    public Button backButton;
    public Button quitButton;
    public GameObject optionSliders;
    public GameObject pauseButtonsGroup;
    public FPShooting fPShooting;
    public FPController fPMovement;
    public Toggle fullscreenToggle;

    private bool isPaused = false;
    public bool IsPaused => isPaused;

    private static PauseMenu current;
    /// <summary>Is the game paused right now (for things that don't hold a reference to the menu).</summary>
    public static PauseMenu Current => current;
    public static bool IsPausedNow => current != null && current.isPaused;

    void OnEnable() => current = this;
    private InputSystemUIInputModule inputModule;

    // What was going on before pausing, so resuming puts it back exactly
    // (e.g. don't re-enable the player while a crime screen or minigame is open)
    private bool shootingWasEnabled;
    private bool movementWasEnabled;
    private CursorLockMode previousLockMode;
    private bool previousCursorVisible;

    // The menu sits on the player's HUD, which is switched off while driving: a small helper
    // outside it listens for Escape, so you can pause in the car too
    private GameObject driver;
    private bool setUp;

    void Awake()
    {
        current = this;
        SetUp();
        driver = new GameObject("PauseMenuKeys");
        driver.AddComponent<PauseMenuKeys>().menu = this;
    }

    void OnDestroy()
    {
        if (driver != null)
            Destroy(driver);
    }

    void Start() => SetUp();

    private void SetUp()
    {
        if (setUp)
            return;
        setUp = true;
        pauseMenu.SetActive(false);

        resumeButton.onClick.AddListener(Resume);
        optionsButton.onClick.AddListener(Options);
        backButton.onClick.AddListener(BackToPauseMenu);
        quitButton.onClick.AddListener(Quit);

        inputModule = FindFirstObjectByType<InputSystemUIInputModule>();

        // (The window itself is set up by GameSettings when the game starts)
        if (fullscreenToggle != null)
        {
            fullscreenToggle.SetIsOnWithoutNotify(GameSettings.IsFullscreen);
            fullscreenToggle.onValueChanged.AddListener(OnFullscreenToggled);
        }
    }

    /// <summary>Called every frame by PauseMenuKeys, even while the HUD is off.</summary>
    public void Tick()
    {
        // (Escape while typing in the chat just closes the chat, and on the settings screen it
        // goes back to the options)
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !ChatBox.BlocksKeys
            && !SettingsScreen.BlocksEscape && !ProgressScreen.BlocksEscape && !OfficersScreen.BlocksEscape)
        {
            if (isPaused) Resume();
            else Pause();
        }

        if (isPaused && inputModule != null)
        {
            inputModule.Process();
        }

        // Online the game keeps running behind the menu, so a respawn can lock the cursor
        // while the menu is open. Keep it free so the menu stays clickable.
        if (isPaused && MultiplayerSession.IsOnline && Cursor.lockState != CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    public void Resume()
    {
        if (!isPaused)
            return;

        pauseMenu.SetActive(false);
        Time.timeScale = 1f;
        isPaused = false;
        FPController.InputBlocked = false;
        if (LocalPlayer.IsInCar && LocalPlayer.Car.carControllerScript != null && !CrimeStoppedCard.AnyOpen)
            LocalPlayer.Car.carControllerScript.enabled = true; // back to driving

        // Online the game keeps running while paused. If something else turned movement off in
        // the meantime (dying and getting the medical bill), that screen is in charge now:
        // leave the mouse free and the controls off instead of restoring the old state.
        if (MultiplayerSession.IsOnline && movementWasEnabled && !fPMovement.enabled)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            return;
        }

        Cursor.visible = previousCursorVisible;
        Cursor.lockState = previousLockMode;

        // Picked up by a teammate while the menu was open: on your feet again
        bool gotUp = wasDowned && !Revive.IsDowned && fPMovement.enabled;
        fPShooting.enabled = shootingWasEnabled || gotUp;
        fPMovement.enabled = movementWasEnabled || gotUp;
    }

    private bool wasDowned;

    void Pause()
    {
        shootingWasEnabled = fPShooting.enabled;
        movementWasEnabled = fPMovement.enabled;
        wasDowned = Revive.IsDowned;
        previousLockMode = Cursor.lockState;
        previousCursorVisible = Cursor.visible;

        pauseMenu.SetActive(true);
        // Online, the world keeps running for everyone else, so pausing only opens the menu
        if (!MultiplayerSession.IsOnline)
            Time.timeScale = 0f;
        isPaused = true;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        fPShooting.enabled = false;
        // Paused at the wheel: online the car keeps going, so let go of the pedals
        if (LocalPlayer.IsInCar && LocalPlayer.Car.carControllerScript != null)
            LocalPlayer.Car.carControllerScript.enabled = false;

        if (MultiplayerSession.IsOnline)
        {
            // Time keeps running online. Turning movement off would hand the player over to its
            // Rigidbody, which slides it along the ground, so just ignore input instead.
            FPController.InputBlocked = true;
        }
        else
        {
            fPMovement.enabled = false;
        }
    }

    void Options()
    {
        pauseButtonsGroup.SetActive(false);
        optionSliders.SetActive(true);
    }

    public void BackToPauseMenu()
    {
        optionSliders.SetActive(false);
        pauseButtonsGroup.SetActive(true);
    }

    public void Quit()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public void MainMenu()
    {
        Time.timeScale = 1f;
        if (MultiplayerSession.IsOnline)
        {
            // Leave the room first, otherwise the menu would load while still connected
            MultiplayerSession.Instance.LeaveToMenu();
            return;
        }
        LoadingScreenManager.Load("MainMenu");
    }

    public void OnFullscreenToggled(bool isFullscreen)
    {
        GameSettings.Set(GameSettings.WindowMode, isFullscreen ? 1 : 2);
    }

}

/// <summary>Runs the pause menu's keys from outside the player's HUD (which is off while driving).</summary>
public class PauseMenuKeys : MonoBehaviour
{
    public PauseMenu menu;

    private void Update()
    {
        if (menu == null)
            Destroy(gameObject);
        else
            menu.Tick();
    }
}
