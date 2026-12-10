using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class Menu : MonoBehaviour
{
    [Header("Grabs")]
    public PlayerData playerData;
    public GameObject playScreen;
    public GameObject mainMenu;
    public GameObject options;
    public GameObject credits;
    public Toggle playTutorial;
    public GameObject newGameButton;
    public GameObject continueButton;

    private void Start()
    {
        playScreen.SetActive(false);
        options.SetActive(false);
        credits.SetActive(false);

        bool hasPlayedBefore = GameSave.HasKey("XP") && GameSave.GetInt("XP") > 0;

        if (hasPlayedBefore)
        {
            continueButton.SetActive(true);
            newGameButton.SetActive(true); 
        }
        else
        {
            continueButton.SetActive(false);
            newGameButton.SetActive(true);
        }
        HideTutorialToggle();
        this.GetComponent<AudioSource>().volume = GameAudio.Music;
    }


    // The "play tutorial" toggle and its label on the play screen are no longer used
    private void HideTutorialToggle()
    {
        if (playTutorial != null)
            playTutorial.gameObject.SetActive(false);
        if (playScreen != null)
            foreach (Transform t in playScreen.GetComponentsInChildren<Transform>(true))
                if (t.name == "TutorialTXT")
                    t.gameObject.SetActive(false);
    }

    public void PlayGame()
    {
        playScreen.SetActive(true);
        mainMenu.SetActive(false);
    }

    public void Back()
    {
        mainMenu.SetActive(true);
        playScreen.SetActive(false);
        options.SetActive(false);
        credits.SetActive(false);
    }

    public void NewGame()
    {
        // The old video tutorial is gone: the first-shift briefing in the city teaches the basics
        GameSave.DeleteAll();
        LoadingScreenManager.Load("MainScene");
    }

    public void ContinueGame()
    {
        //SceneManager.LoadScene("MainScene");
        LoadingScreenManager.Load("MainScene");
    }

    // Straight to the full settings screen (the same one the pause menu opens). The old Options
    // panel is switched on but invisible underneath, so its sliders stay hooked up.
    public void Options()
    {
        OptionsMenuManager manager = options.GetComponentInChildren<OptionsMenuManager>(true);
        if (manager == null)
        {
            options.SetActive(true);
            mainMenu.SetActive(false);
            return;
        }
        CanvasGroup g = options.GetComponent<CanvasGroup>();
        if (g == null) g = options.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        g.blocksRaycasts = false;
        g.interactable = false;
        options.SetActive(true);
        manager.Init();
        SettingsScreen.Open(manager);
    }

    public void Credits()
    {
        credits.SetActive(true);
        mainMenu.SetActive(false);
    }
    public void QuitGame()
    {
        Application.Quit();
    }
}
