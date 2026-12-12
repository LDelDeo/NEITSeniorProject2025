using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A copy of a clip without the quiet bit at its start (mp3s carry padding, and some sounds were
/// exported with a pause before the hit), so a sound that has to land on the moment does.
/// </summary>
public static class AudioTrim
{
    private static readonly Dictionary<AudioClip, AudioClip> trimmed = new Dictionary<AudioClip, AudioClip>();

    public static AudioClip Trim(AudioClip clip, float threshold = 0.02f)
    {
        if (clip == null)
            return null;
        if (trimmed.TryGetValue(clip, out AudioClip done) && done != null)
            return done;
        AudioClip result = clip;
        try
        {
            if (clip.loadState != AudioDataLoadState.Loaded)
                clip.LoadAudioData();
            int ch = clip.channels;
            var data = new float[clip.samples * ch];
            if (clip.loadState == AudioDataLoadState.Loaded && clip.GetData(data, 0))
            {
                int first = 0;
                while (first < data.Length && Mathf.Abs(data[first]) < threshold) first++;
                int startFrame = Mathf.Max(0, first / ch - clip.frequency / 200); // keep 5 ms before the hit
                if (startFrame > clip.frequency / 100 && startFrame < clip.samples - 1) // only if there's 10 ms or more to cut
                {
                    int frames = clip.samples - startFrame;
                    var cut = new float[frames * ch];
                    System.Array.Copy(data, startFrame * ch, cut, 0, cut.Length);
                    result = AudioClip.Create(clip.name + " (trimmed)", frames, ch, clip.frequency, false);
                    result.SetData(cut, 0);
                }
            }
        }
        catch (System.Exception)
        {
            result = clip;
        }
        trimmed[clip] = result;
        return result;
    }
}
