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

        // Fullscreen toggle setup (the window itself is set up by GameSettings when the game starts)
        if (fullscreenToggle != null)
        {
            fullscreenToggle.SetIsOnWithoutNotify(GameSettings.IsFullscreen);
            fullscreenToggle.onValueChanged.AddListener(OnFullscreenToggled);
        }

        AddMoreSettingsButton();
    }

    void OnEnable()
    {
        // The settings screen may have changed these while this panel was hidden
        if (fullscreenToggle != null)
            fullscreenToggle.SetIsOnWithoutNotify(GameSettings.IsFullscreen);
    }

    private const float MoreSettingsFontSize = 18f; // the MORE SETTINGS button's text size

    // "MORE SETTINGS" opens the full settings screen. It's a copy of this panel's Back button,
    // mirrored to the other side, so it looks like the rest of the panel.
    private void AddMoreSettingsButton()
    {
        Button back = null;
        foreach (Button b in GetComponentsInChildren<Button>(true))
            if (b.name.ToLowerInvariant().Contains("back")) { back = b; break; }

        Button more;
        if (back != null)
        {
            more = Instantiate(back, back.transform.parent);
            more.name = "MoreSettingsBTN";
            more.onClick = new Button.ButtonClickedEvent(); // drop the copied Back action
            RectTransform rt = (RectTransform)more.transform;
            Vector2 pos = ((RectTransform)back.transform).anchoredPosition;
            rt.anchoredPosition = Mathf.Abs(pos.x) > 50f ? new Vector2(-pos.x, pos.y) : new Vector2(pos.x + rt.sizeDelta.x + 20f, pos.y);
            // Much smaller than Back's label: it's a longer word in a wide font
            foreach (TMPro.TMP_Text t in more.GetComponentsInChildren<TMPro.TMP_Text>(true))
            {
                t.text = "MORE SETTINGS";
                t.enableAutoSizing = false;
                t.fontSize = MoreSettingsFontSize;
            }
            foreach (Text t in more.GetComponentsInChildren<Text>(true))
            {
                t.text = "MORE SETTINGS";
                t.resizeTextForBestFit = false;
                t.fontSize = Mathf.RoundToInt(MoreSettingsFontSize);
            }
        }
        else
        {
            more = RuntimeUI.Button("MoreSettingsBTN", transform, "MORE SETTINGS", new Vector2(0.5f, 0.5f),
                new Vector2(289f, -192f), new Vector2(260f, 50f), null);
            more.GetComponentInChildren<TMPro.TMP_Text>().fontSize = MoreSettingsFontSize;
        }
        more.onClick.AddListener(() => SettingsScreen.Open(this));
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
        // Borderless or windowed, same as before; the Settings screen also offers exclusive fullscreen
        GameSettings.Set(GameSettings.WindowMode, isFullscreen ? 1 : 2);
    }

}
