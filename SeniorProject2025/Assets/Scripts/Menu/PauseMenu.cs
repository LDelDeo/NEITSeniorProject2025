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
    private InputSystemUIInputModule inputModule;

    // What was going on before pausing, so resuming puts it back exactly
    // (e.g. don't re-enable the player while a crime screen or minigame is open)
    private bool shootingWasEnabled;
    private bool movementWasEnabled;
    private CursorLockMode previousLockMode;
    private bool previousCursorVisible;

    void Start()
    {
        pauseMenu.SetActive(false);

        resumeButton.onClick.AddListener(Resume);
        optionsButton.onClick.AddListener(Options);
        backButton.onClick.AddListener(BackToPauseMenu);
        quitButton.onClick.AddListener(Quit);

        inputModule = FindFirstObjectByType<InputSystemUIInputModule>();

        bool isFullscreen = PlayerPrefs.GetInt("Fullscreen", 1) == 1;
        Screen.fullScreen = isFullscreen;

        if (fullscreenToggle != null)
        {
            fullscreenToggle.SetIsOnWithoutNotify(isFullscreen);
            fullscreenToggle.onValueChanged.AddListener(OnFullscreenToggled);
        }
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (isPaused) Resume();
            else Pause();
        }

        if (isPaused && inputModule != null)
        {
            inputModule.Process();
        }
    }

    public void Resume()
    {
        if (!isPaused)
            return;

        pauseMenu.SetActive(false);
        Time.timeScale = 1f;
        isPaused = false;
        Cursor.visible = previousCursorVisible;
        Cursor.lockState = previousLockMode;

        fPShooting.enabled = shootingWasEnabled;
        fPMovement.enabled = movementWasEnabled;
        FPController.InputBlocked = false;
    }

    void Pause()
    {
        shootingWasEnabled = fPShooting.enabled;
        movementWasEnabled = fPMovement.enabled;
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
        LoadingScreenManager.Instance.LoadSceneWithLoadingScreen("MainMenu");
    }

    public void OnFullscreenToggled(bool isFullscreen)
    {
        if (isFullscreen)
        {
            Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
            Screen.fullScreen = true;
        }
        else
        {
            Screen.fullScreenMode = FullScreenMode.Windowed;
            Screen.SetResolution(1280, 720, false); 
        }

        PlayerPrefs.SetInt("Fullscreen", isFullscreen ? 1 : 0);
        PlayerPrefs.Save();
    }

}
