using UnityEngine;

public class NPCVoiceLines : MonoBehaviour
{
    [Header("Audio")]
    public AudioSource voiceSource;
    public AudioClip[] voiceClips;

    //Random Intervals
    private float playVoice = 6.5f; //Every 6.5 Seconds Switches and Plays a New Voice
    private float timer = 0.0f;

    // Heard from further away and at full volume (they were only audible right next to you)
    private void Awake()
    {
        if (voiceSource == null)
            return;
        voiceSource.volume = 1f;
        voiceSource.spatialBlend = 1f;
        voiceSource.rolloffMode = AudioRolloffMode.Linear;
        voiceSource.minDistance = 5f;
        voiceSource.maxDistance = 32f;
        // Chatter: below the gameplay sounds (top priority) so it never cuts them, but nearby voices
        // still come before most city sounds (priority 128)
        foreach (AudioSource a in GetComponentsInChildren<AudioSource>(true))
            a.priority = Mathf.Max(a.priority, 100);
        voiceSource.priority = Mathf.Max(voiceSource.priority, 100);
    }

    private void Update()
    {
        timer += Time.deltaTime;

        if (timer >= playVoice)
        {
            PlayVoice();
            timer = 0f;
        }
    }

    private void PlayVoice()
    {
        if (voiceClips == null || voiceClips.Length == 0)
            return;

        int randomNumber = Random.Range(0, voiceClips.Length);
        voiceSource.clip = voiceClips[randomNumber];
        voiceSource.Play();
    }
}
