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
    private float targetVolume;

    public void PlayMusic(AudioClip clip, string cityName)
    {
        if (audioSource.clip != clip)
        {
            // Remember the real volume only when no fade is running. If a fade is interrupted
            // halfway (crossing districts quickly), the current volume is a half-faded value
            // and the music used to get quieter every time.
            if (fadeCoroutine != null)
                StopCoroutine(fadeCoroutine);
            else
                targetVolume = audioSource.volume;

            fadeCoroutine = StartCoroutine(FadeMusic(clip));
        }

        cityNameText.text = cityName;
        anim.SetTrigger("enteringCity");
    }

    public void PlayAmbiance(AudioClip clip)
    {
        ambianceSource.clip = clip;
        ambianceSource.Play();
    }

    private IEnumerator FadeMusic(AudioClip newClip)
    {
        float startVolume = targetVolume;
        float fadeFrom = audioSource.volume;
        for (float t = 0; t < fadeDuration; t += Time.deltaTime)
        {
            audioSource.volume = Mathf.Lerp(fadeFrom, 0, t / fadeDuration);
            yield return null;
        }

        audioSource.Stop();
        audioSource.clip = newClip;
        audioSource.Play();

        // Fade in new music
        for (float t = 0; t < fadeDuration; t += Time.deltaTime)
        {
            audioSource.volume = Mathf.Lerp(0, startVolume, t / fadeDuration);
            yield return null;
        }

        audioSource.volume = startVolume;
        fadeCoroutine = null;
    }
}
