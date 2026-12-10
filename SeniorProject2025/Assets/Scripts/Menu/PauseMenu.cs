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
        if (screen != null)
            Destroy(screen.gameObject);
    }

    // What you see when paused (built in code); the prefab's own menu stays switched on underneath
    // while paused, but invisible, so anything that relies on it still works
    private PauseScreen screen;

    private static void Hide(GameObject go)
    {
        if (go == null)
            return;
        CanvasGroup g = go.GetComponent<CanvasGroup>();
        if (g == null) g = go.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        g.blocksRaycasts = false;
        g.interactable = false;
    }

    /// <summary>The options panel's manager, switched on (hidden) so its sliders are set up, for the settings screen.</summary>
    public OptionsMenuManager PrepareOptions()
    {
        OptionsMenuManager options = null;
        if (optionSliders != null)
        {
            if (pauseButtonsGroup != null) pauseButtonsGroup.SetActive(false);
            optionSliders.SetActive(true);
            options = optionSliders.GetComponentInChildren<OptionsMenuManager>(true);
        }
        if (options == null)
            options = FindFirstObjectByType<OptionsMenuManager>(FindObjectsInactive.Include);
        if (options != null)
            options.Init();
        return options;
    }

    void Start() => SetUp();

    private void SetUp()
    {
        if (setUp)
            return;
        setUp = true;
        pauseMenu.SetActive(false);
        Hide(pauseMenu);
        Hide(optionSliders);
        screen = PauseScreen.Create(this);

        if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
        if (optionsButton != null) optionsButton.onClick.AddListener(Options);
        if (backButton != null) backButton.onClick.AddListener(BackToPauseMenu);
        if (quitButton != null) quitButton.onClick.AddListener(Quit);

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
        if (((Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) || GameInput.PausePressed) && !ChatBox.BlocksKeys
            && !SettingsScreen.BlocksEscape && !ProgressScreen.BlocksEscape && !OfficersScreen.BlocksEscape && !StationScreen.BlocksEscape)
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
        BackToPauseMenu();
        SettingsScreen.Close();
        if (screen != null) screen.Hide();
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
        if (screen != null) screen.Show();
        // Online, the world keeps running for everyone else, so pausing only opens the menu
        if (!MultiplayerSession.IsOnline)
            Time.timeScale = 0f;
        isPaused = true;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        fPShooting.enabled = false;
        // Paused at the wheel: online the car keeps going, so it lets go of the pedals and rolls to a
        // stop by itself (CarController.HoldCars)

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
        SettingsScreen.Open(PrepareOptions());
    }

    public void BackToPauseMenu()
    {
        if (optionSliders != null) optionSliders.SetActive(false);
        if (pauseButtonsGroup != null) pauseButtonsGroup.SetActive(true);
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
