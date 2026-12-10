using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The game's save, used everywhere instead of PlayerPrefs.
///
/// Single player saves to PlayerPrefs exactly as before. Online co-op has its own separate save
/// (money, XP, level, upgrades, cars, camos, stats...) in a file, coop_save.json, so co-op progress
/// carries over from one co-op game to the next and never touches the single-player save (and a
/// single-player New Game doesn't wipe it). Settings (volume, sensitivity, fullscreen, your online
/// name) are shared by both.
///
/// Co-op is on while you're in a room, and stays on until the menu loads, so anything saved while
/// leaving a room (or after a dropped connection) still goes to the co-op save.
/// </summary>
public static class GameSave
{
    // Shared by single player and co-op
    private static readonly HashSet<string> SharedKeys = new HashSet<string>
    {
        "SFXVolume", "MusicVolume", "Sensitivity", "Fullscreen", "OnlinePlayerName",
        "LookSkin", "LookShirt", "LookPants", "LookRace", // co-op officer look and race
    };

    private const string FileName = "coop_save.json";

    [Serializable] private class IntEntry { public string k; public int v; }
    [Serializable] private class FloatEntry { public string k; public float v; }
    [Serializable] private class StringEntry { public string k; public string v; }
    [Serializable] private class FileData
    {
        public List<IntEntry> ints = new List<IntEntry>();
        public List<FloatEntry> floats = new List<FloatEntry>();
        public List<StringEntry> strings = new List<StringEntry>();
    }

    private static readonly Dictionary<string, int> ints = new Dictionary<string, int>();
    private static readonly Dictionary<string, float> floats = new Dictionary<string, float>();
    private static readonly Dictionary<string, string> strings = new Dictionary<string, string>();
    private static bool loaded;
    private static bool dirty;

    private static bool stayInCoop;

    /// <summary>True while playing online co-op (its own save).</summary>
    public static bool CoopMode => stayInCoop || MultiplayerSession.IsOnline;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        stayInCoop = false;
        loaded = false;
        dirty = false;
        ints.Clear(); floats.Clear(); strings.Clear();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.quitting -= Save;
        Application.quitting += Save;
    }

    // ---------------------------------------------------------------- Save reset for 2.0
    // Raise this to start every player over: the first launch of a build with a higher number wipes
    // the single-player save and the co-op save (settings stay). 2 = the 2.0 "Precinct Update".
    private const int SaveEpoch = 2;
    private const string EpochKey = "SaveEpoch";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void WipeOldSaves()
    {
        if (PlayerPrefs.GetInt(EpochKey, 0) >= SaveEpoch)
            return;
        DeleteAllPrefsButSettings();
        try
        {
            string path = Path.Combine(Application.persistentDataPath, FileName);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Couldn't clear the old co-op save: " + e.Message);
        }
        ints.Clear(); floats.Clear(); strings.Clear();
        loaded = false;
        PlayerPrefs.SetInt(EpochKey, SaveEpoch);
        PlayerPrefs.Save();
        Debug.Log("[GameSave] new save epoch " + SaveEpoch + ": old progress cleared");
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive)
            return; // a shop or casino game on top of the city: same save as the city
        Save(); // finish writing whatever the last scene saved
        stayInCoop = MultiplayerSession.IsOnline && scene.name != MultiplayerSession.MenuScene;
    }

    private static bool UseFile(string key) => CoopMode && !SharedKeys.Contains(key);

    // ---------------------------------------------------------------- PlayerPrefs-style API

    public static int GetInt(string key, int fallback = 0)
    {
        if (!UseFile(key)) return PlayerPrefs.GetInt(key, fallback);
        Load();
        return ints.TryGetValue(key, out int v) ? v : fallback;
    }

    public static void SetInt(string key, int value)
    {
        if (!UseFile(key)) { PlayerPrefs.SetInt(key, value); return; }
        Load();
        ints[key] = value;
        dirty = true;
    }

    public static float GetFloat(string key, float fallback = 0f)
    {
        if (!UseFile(key)) return PlayerPrefs.GetFloat(key, fallback);
        Load();
        return floats.TryGetValue(key, out float v) ? v : fallback;
    }

    public static void SetFloat(string key, float value)
    {
        if (!UseFile(key)) { PlayerPrefs.SetFloat(key, value); return; }
        Load();
        floats[key] = value;
        dirty = true;
    }

    public static string GetString(string key, string fallback = "")
    {
        if (!UseFile(key)) return PlayerPrefs.GetString(key, fallback);
        Load();
        return strings.TryGetValue(key, out string v) ? v : fallback;
    }

    public static void SetString(string key, string value)
    {
        if (!UseFile(key)) { PlayerPrefs.SetString(key, value); return; }
        Load();
        strings[key] = value;
        dirty = true;
    }

    public static bool HasKey(string key)
    {
        if (!UseFile(key)) return PlayerPrefs.HasKey(key);
        Load();
        return ints.ContainsKey(key) || floats.ContainsKey(key) || strings.ContainsKey(key);
    }

    public static void DeleteKey(string key)
    {
        if (!UseFile(key)) { PlayerPrefs.DeleteKey(key); return; }
        Load();
        dirty |= ints.Remove(key) | floats.Remove(key) | strings.Remove(key);
    }

    /// <summary>
    /// Single player's New Game wipes PlayerPrefs, which used to take the settings with it (volume,
    /// sensitivity, fullscreen...), so they reset every new game. Keep those.
    /// </summary>
    private static void DeleteAllPrefsButSettings()
    {
        var keepFloats = new Dictionary<string, float>();
        var keepInts = new Dictionary<string, int>();
        var keepStrings = new Dictionary<string, string>();
        var keep = new List<string>(SharedKeys);
        keep.AddRange(GameSettings.AllKeys); // the Settings screen's options
        keep.Add(EpochKey); // or the next launch would wipe the new game too
        foreach (string key in keep)
        {
            if (!PlayerPrefs.HasKey(key))
                continue;
            // PlayerPrefs doesn't say a key's type: asking for the wrong type returns the fallback
            float f = PlayerPrefs.GetFloat(key, float.NaN);
            if (!float.IsNaN(f)) { keepFloats[key] = f; continue; }
            int i = PlayerPrefs.GetInt(key, int.MinValue);
            if (i != int.MinValue) { keepInts[key] = i; continue; }
            keepStrings[key] = PlayerPrefs.GetString(key, "");
        }

        PlayerPrefs.DeleteAll();

        foreach (var kv in keepFloats) PlayerPrefs.SetFloat(kv.Key, kv.Value);
        foreach (var kv in keepInts) PlayerPrefs.SetInt(kv.Key, kv.Value);
        foreach (var kv in keepStrings) PlayerPrefs.SetString(kv.Key, kv.Value);
        PlayerPrefs.Save();
    }

    /// <summary>Wipes the current mode's save (single player: everything in PlayerPrefs, as before).</summary>
    public static void DeleteAll()
    {
        if (!CoopMode) { DeleteAllPrefsButSettings(); return; }
        Load();
        ints.Clear(); floats.Clear(); strings.Clear();
        dirty = true;
    }

    public static void Save()
    {
        PlayerPrefs.Save();
        if (!dirty)
            return;
        dirty = false;
        var data = new FileData();
        foreach (var p in ints) data.ints.Add(new IntEntry { k = p.Key, v = p.Value });
        foreach (var p in floats) data.floats.Add(new FloatEntry { k = p.Key, v = p.Value });
        foreach (var p in strings) data.strings.Add(new StringEntry { k = p.Key, v = p.Value });
        try
        {
            string path = Path.Combine(Application.persistentDataPath, FileName);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(data));
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temp, path);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Couldn't write the co-op save: " + e.Message);
            dirty = true;
        }
    }

    private static void Load()
    {
        if (loaded)
            return;
        loaded = true;
        try
        {
            string path = Path.Combine(Application.persistentDataPath, FileName);
            if (!File.Exists(path))
                return;
            FileData data = JsonUtility.FromJson<FileData>(File.ReadAllText(path));
            if (data == null)
                return;
            foreach (var e in data.ints) ints[e.k] = e.v;
            foreach (var e in data.floats) floats[e.k] = e.v;
            foreach (var e in data.strings) strings[e.k] = e.v;
        }
        catch (Exception e)
        {
            Debug.LogWarning("Couldn't read the co-op save: " + e.Message);
        }
    }
}
