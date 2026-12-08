using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class OptionsMenuManager : MonoBehaviour
{
    public FPController fpController;
    public FPShooting fpsShooting;

    public AudioSource musicSource;
    public List<AudioSource> sfxAudioSources = new List<AudioSource>();

    public Slider musicSlider;
    public Slider audioSlider;
    public Slider sensitivitySlider;
    public Toggle fullscreenToggle;

    private GameObject[] npcCar;

    private float fpControllerSearchTimer;

    void Start()
    {
        float sensitivity = GameSave.GetFloat("Sensitivity", 1f);
        float musicVolume = GameSave.GetFloat("MusicVolume", 1f);
        float sfxVolume = GameSave.GetFloat("SFXVolume", 1f);

        sensitivitySlider.SetValueWithoutNotify(sensitivity);
        musicSlider.SetValueWithoutNotify(musicVolume);
        audioSlider.SetValueWithoutNotify(sfxVolume);

        sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
        musicSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
        audioSlider.onValueChanged.AddListener(OnSFXVolumeChanged);

        OnSensitivityChanged(sensitivity);
        OnMusicVolumeChanged(musicVolume);
        OnSFXVolumeChanged(sfxVolume);

        // Fullscreen toggle setup
        bool isFullscreen = GameSave.GetInt("Fullscreen", 1) == 1;
        Screen.fullScreen = isFullscreen;
        fullscreenToggle.SetIsOnWithoutNotify(isFullscreen);
        fullscreenToggle.onValueChanged.AddListener(OnFullscreenToggled);
    }

    void Update()
    {
        if (fpController == null)
        {
            fpControllerSearchTimer -= Time.unscaledDeltaTime;
            if (fpControllerSearchTimer <= 0f)
            {
                fpControllerSearchTimer = 1f;
                fpController = LocalPlayer.Controller;
            }
        }

        if (npcCar == null)
        {
            npcCar = GameObject.FindGameObjectsWithTag("NPCCar");

            foreach (GameObject car in npcCar)
            {
                AudioSource[] sources = car.GetComponents<AudioSource>();
                foreach (AudioSource src in sources)
                {
                    sfxAudioSources.Add(src);
                    src.volume = 1f; // full; the Audio slider scales everything through the listener
                }
            }
        }
    }

    public void OnMusicVolumeChanged(float value)
    {
        GameSave.SetFloat(GameAudio.MusicKey, value);

        // (In the city the MusicManager also follows this, and fades between districts at this level)
        if (musicSource != null)
            musicSource.volume = GameAudio.Music;
    }

    public void OnSFXVolumeChanged(float value)
    {
        GameSave.SetFloat(GameAudio.MasterKey, value);

        // The master volume: every sound in the game (music too) goes through the listener
        GameAudio.ApplyMaster();

        // These used to carry the volume themselves; now they play at full and the listener scales them
        if (fpsShooting == null)
            fpsShooting = LocalPlayer.Shooting;
        if (fpsShooting != null)
            fpsShooting.UpdateSFXVolumeFromPrefs();
        foreach (AudioSource source in sfxAudioSources)
        {
            if (source != null)
                source.volume = 1f;
        }
    }

    public void OnSensitivityChanged(float value)
    {
        GameSave.SetFloat("Sensitivity", value);

        if (fpController != null)
        {
            fpController.UpdateSensitivityFromPrefs();
        }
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
            Screen.SetResolution(1280, 720, false); // Width, Height, fullscreen false
        }

        GameSave.SetInt("Fullscreen", isFullscreen ? 1 : 0);
        GameSave.Save();
    }

}
