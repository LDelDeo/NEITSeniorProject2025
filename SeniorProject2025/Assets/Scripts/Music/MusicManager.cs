using UnityEngine;
using TMPro;
using System.Collections;

public class MusicManager : MonoBehaviour
{
    [Header("Audio Source")]
    public AudioSource audioSource;
    public AudioSource ambianceSource;

    [Header("Music Tracks")]
    public AudioClip suburbs;
    public AudioClip rich;
    public AudioClip hood;
    public AudioClip industrial;

    [Header("Ambiance Tracks")]
    public AudioClip suburbsSFX;
    public AudioClip richSFX;
    public AudioClip hoodSFX;
    public AudioClip industrialSFX;

    [Header("City Enter Animation")]
    public Animator anim;
    public TMP_Text cityNameText;

    [Header("Fade Settings")]
    public float fadeDuration = 1.5f;

    private Coroutine fadeCoroutine;

    // The music follows the Music slider (read live, so moving it in the pause menu works, also
    // mid-fade). The options menu used to force the volume every frame, which cut the fades off.
    void Update()
    {
        if (fadeCoroutine == null && audioSource != null)
            audioSource.volume = GameAudio.Music;
    }

    public void PlayMusic(AudioClip clip, string cityName)
    {
        if (audioSource.clip != clip)
        {
            if (fadeCoroutine != null)
                StopCoroutine(fadeCoroutine);

            fadeCoroutine = StartCoroutine(FadeMusic(clip));
        }

        // The "entering city" banner shows at most once every 30 s for the same city, so standing
        // on a border doesn't replay it over and over (another city still shows straight away)
        if (lastBanner.TryGetValue(cityName, out float shownAt) && Time.time - shownAt < BannerCooldown)
            return;
        lastBanner[cityName] = Time.time;
        cityNameText.text = cityName + DistrictLine(cityName);
        anim.SetTrigger("enteringCity");
    }

    // Under the name: the district's Heat, or that it isn't on your beat yet
    private static string DistrictLine(string cityName)
    {
        int d = System.Array.IndexOf(Districts.Names, cityName);
        if (d < 0)
            return "";
        if (!Districts.IsUnlocked(d))
            return "\n<size=40%><color=#bbb>Not on your beat yet</color></size>";
        if (Districts.IsCleanedUp(d))
            return "\n<size=40%><color=#7f7>Cleaned up</color></size>";
        float heat = Districts.Heat(d);
        string hex = ColorUtility.ToHtmlStringRGB(StationScreen.HeatColor(heat));
        return "\n<size=40%><color=#" + hex + ">Heat " + heat.ToString("0") + "</color></size>";
    }

    private const float BannerCooldown = 30f;
    private readonly System.Collections.Generic.Dictionary<string, float> lastBanner =
        new System.Collections.Generic.Dictionary<string, float>();

    public void PlayAmbiance(AudioClip clip)
    {
        if (ambianceSource.clip == clip && ambianceSource.isPlaying)
            return; // same district again (back and forth over a border): don't restart it
        ambianceSource.clip = clip;
        ambianceSource.Play();
    }

    private IEnumerator FadeMusic(AudioClip newClip)
    {
        // Fade as a share of the Music setting, from wherever an interrupted fade left off
        float music = Mathf.Max(0.0001f, GameAudio.Music);
        float fadeFrom = Mathf.Clamp01(audioSource.volume / music);
        for (float t = 0; t < fadeDuration; t += Time.deltaTime)
        {
            audioSource.volume = Mathf.Lerp(fadeFrom, 0, t / fadeDuration) * GameAudio.Music;
            yield return null;
        }

        audioSource.Stop();
        audioSource.clip = newClip;
        audioSource.Play();

        // Fade in new music
        for (float t = 0; t < fadeDuration; t += Time.deltaTime)
        {
            audioSource.volume = Mathf.Lerp(0, 1f, t / fadeDuration) * GameAudio.Music;
            yield return null;
        }

        audioSource.volume = GameAudio.Music;
        fadeCoroutine = null;
    }
}
