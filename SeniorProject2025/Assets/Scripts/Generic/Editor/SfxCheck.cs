using UnityEditor;
using UnityEngine;

/// <summary>Checks every sound in Resources/SFX/New SFX decodes to real audio: Logs/SfxCheck.txt</summary>
public static class SfxCheck
{
    public static void Batch()
    {
        var sb = new System.Text.StringBuilder();
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/SFX" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            clip.LoadAudioData();
            float peak = 0f, sum = 0f;
            int n = clip.samples * clip.channels;
            var data = new float[n];
            bool ok = n > 0 && clip.GetData(data, 0);
            if (ok) foreach (float v in data) { peak = Mathf.Max(peak, Mathf.Abs(v)); sum += v * v; }
            sb.AppendLine($"{path}: len {clip.length:0.00}s ch {clip.channels} hz {clip.frequency} load {clip.loadType} state {clip.loadState} 3D {(imp != null ? imp.threeD.ToString() : "-")} preload {(imp != null ? imp.defaultSampleSettings.preloadAudioData.ToString() : "-")} peak {peak:0.000} rms {(n > 0 ? Mathf.Sqrt(sum / n) : 0f):0.0000} getdata {ok}");
        }
        System.IO.File.WriteAllText("Logs/SfxCheck.txt", sb.ToString());
    }
}
