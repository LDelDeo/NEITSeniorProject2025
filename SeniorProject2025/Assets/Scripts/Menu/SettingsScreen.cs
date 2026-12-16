using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The full settings screen (Display / Graphics / Audio / Controls / Gameplay tabs), opened from
/// the "MORE SETTINGS" button on the Options panel, in the main menu and in the pause menu.
/// Built from code like the multiplayer menu. Every change saves and applies straight away
/// (<see cref="GameSettings"/>). Escape or Back returns to the Options panel.
///
/// The volume and sensitivity rows drive the Options panel's own sliders, so the two stay in step
/// and the music player follows the same way it always has.
/// </summary>
public class SettingsScreen : MonoBehaviour
{
    private static SettingsScreen instance;

    /// <summary>Open right now (the pause menu leaves Escape to it).</summary>
    public static bool IsOpen => instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf;

    private static int closedFrame = -1;

    /// <summary>Escape belongs to this screen this frame (open, or just closed by that same press).</summary>
    public static bool BlocksEscape => IsOpen || Time.frameCount == closedFrame;

    private static readonly string[] TabNames = { "DISPLAY", "GRAPHICS", "AUDIO", "CONTROLS", "GAMEPLAY" };

    private const float RowHeight = 76f;
    private const float ContentWidth = 1340f;

    private OptionsMenuManager options;
    private Canvas canvas;
    private RectTransform content;
    private ScrollRect scroll;
    private readonly List<Button> tabButtons = new List<Button>();
    private RectTransform tabMarker;
    private int tab;
    private int openedFrame;
    private int rowCount;

    // Rows on the current tab, refreshed when a preset or reset changes several at once
    private readonly List<System.Action> refreshers = new List<System.Action>();
    private readonly List<string> tabKeys = new List<string>();

    public static void Open(OptionsMenuManager owner)
    {
        if (instance == null)
        {
            var go = new GameObject("SettingsScreen");
            instance = go.AddComponent<SettingsScreen>();
            instance.Build();
        }
        instance.options = owner;
        instance.openedFrame = Time.frameCount;
        instance.canvas.gameObject.SetActive(true);
        instance.ShowTab(instance.tab);
    }

    public static void Close()
    {
        if (instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf)
        {
            // Leaving with Back (or by loading a scene) means the picture is fine: keep it
            if (GameSettings.TrialPending)
                instance.EndTrial(true);
            instance.canvas.gameObject.SetActive(false);
            closedFrame = Time.frameCount;
        }
    }

    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Close();

    void Update()
    {
        if (trialBar != null && trialBar.activeSelf)
            TickTrial();
        if (!IsOpen || Time.frameCount == openedFrame)
            return;
        if (listening >= 0)
        {
            ListenForKey();
            return;
        }
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            // Escape during a trial undoes the change (works blind, if the screen went black)
            if (GameSettings.TrialPending)
                EndTrial(false);
            else
                Close();
        }
    }

    // ---------------------------------------------------------------- Keep or revert

    // After a change that can black out or freeze the screen on some PCs (window, resolution,
    // quality preset, render resolution, upscaler...), a bar asks to keep it, and puts the old
    // settings back by itself after a few seconds. If the game freezes or is closed before that,
    // the next launch reverts it (GameSettings.TrialPending).
    private const float TrialSeconds = 12f;
    private GameObject trialBar;
    private TextMeshProUGUI trialText;
    private float trialLeft;

    private void StartTrial()
    {
        GameSettings.BeginTrial(); // keeps the backup from before the first change
        trialLeft = TrialSeconds;
        if (trialBar != null)
            trialBar.SetActive(true);
        TickTrial();
    }

    private void TickTrial()
    {
        if (!GameSettings.TrialPending)
        {
            trialBar.SetActive(false);
            return;
        }
        trialLeft -= Time.unscaledDeltaTime;
        if (trialLeft <= 0f)
        {
            EndTrial(false);
            return;
        }
        trialText.text = "Keep these settings? Reverting in " + Mathf.CeilToInt(trialLeft) + "s";
    }

    private void EndTrial(bool keep)
    {
        if (keep)
            GameSettings.ConfirmTrial();
        else
            GameSettings.RevertTrial();
        if (trialBar != null)
            trialBar.SetActive(false);
        if (!keep && options != null && options.fullscreenToggle != null)
            options.fullscreenToggle.SetIsOnWithoutNotify(GameSettings.IsFullscreen);
        RefreshRows();
    }

    // ---------------------------------------------------------------- Key bindings

    private int listening = -1;
    private int listenFrame;
    private TextMeshProUGUI listeningLabel;
    private static KeyCode[] allKeys;

    private void StartListening(GameAction action, TextMeshProUGUI label)
    {
        if (listening >= 0 && listeningLabel != null)
            listeningLabel.text = GameInput.KeyLabel(GameInput.Key((GameAction)listening));
        listening = (int)action;
        listenFrame = Time.frameCount;
        listeningLabel = label;
        label.text = "PRESS A KEY...";
    }

    private void ListenForKey()
    {
        if (Time.frameCount == listenFrame)
            return; // the click that started it
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            StopListening();
            return;
        }
        if (!Input.anyKeyDown)
            return;
        if (allKeys == null)
            allKeys = (KeyCode[])System.Enum.GetValues(typeof(KeyCode));
        foreach (KeyCode k in allKeys)
        {
            if (k == KeyCode.None || k == KeyCode.Escape || k >= KeyCode.JoystickButton0 || !Input.GetKeyDown(k))
                continue;
            GameAction action = (GameAction)listening;
            // Already used by something else: swap them, so nothing is left doubled up
            KeyCode old = GameInput.Key(action);
            for (int i = 0; i < GameInput.Count; i++)
            {
                GameAction other = (GameAction)i;
                if (other != action && GameInput.Key(other) == k && !SharedOnPurpose(action, other))
                    GameInput.Rebind(other, old);
            }
            GameInput.Rebind(action, k);
            StopListening();
            RefreshRows();
            return;
        }
    }

    // Jump and Handbrake are the same key by default (one on foot, one in the car)
    private static bool SharedOnPurpose(GameAction a, GameAction b) =>
        (a == GameAction.Jump && b == GameAction.Brake) || (a == GameAction.Brake && b == GameAction.Jump);

    private void StopListening()
    {
        if (listeningLabel != null && listening >= 0)
            listeningLabel.text = GameInput.KeyLabel(GameInput.Key((GameAction)listening));
        listening = -1;
        listeningLabel = null;
        listenFrame = Time.frameCount; // this Escape doesn't also close the screen
    }

    private void BindRow(GameAction action)
    {
        RectTransform row = Row(GameInput.Names[(int)action]);
        TextMeshProUGUI label = null;
        Button b = RuntimeUI.Button("Bind", row, "", ControlAnchor, new Vector2(ControlCentre, 0f), new Vector2(380f, 56f), () => StartListening(action, label));
        label = b.GetComponentInChildren<TextMeshProUGUI>();
        label.fontSize = 30;
        System.Action refresh = () => { if (listening != (int)action) label.text = GameInput.KeyLabel(GameInput.Key(action)); };
        refreshers.Add(refresh);
        refresh();
    }

    // ---------------------------------------------------------------- Building

    private void Build()
    {
        RuntimeUI.EnsureEventSystem();
        canvas = RuntimeUI.CreateOverlayCanvas("SettingsCanvas", 960);
        canvas.transform.SetParent(transform, false);
        Vector2 mid = new Vector2(0.5f, 0.5f);

        // Dim everything behind (and catch clicks so they don't reach the menu underneath)
        Image dim = RuntimeUI.Panel("Dim", canvas.transform, mid, Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.65f));
        RuntimeUI.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        Color panelColor = RuntimeUI.PanelColor;
        panelColor.a = Mathf.Max(panelColor.a, 0.95f);
        Image panel = RuntimeUI.Panel("Panel", canvas.transform, mid, Vector2.zero, new Vector2(1480f, 920f), panelColor);
        Transform p = panel.transform;

        RuntimeUI.Text("Title", p, "SETTINGS", 56, mid, new Vector2(0f, 405f), new Vector2(800f, 80f));

        // Tabs
        for (int i = 0; i < TabNames.Length; i++)
        {
            int index = i;
            Button b = RuntimeUI.Button("Tab" + TabNames[i], p, TabNames[i], mid,
                new Vector2(-560f + i * 280f, 320f), new Vector2(260f, 64f), () => ShowTab(index));
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 30;
            tabButtons.Add(b);
        }
        tabMarker = RuntimeUI.Panel("TabMarker", p, mid, new Vector2(-560f, 282f), new Vector2(220f, 6f), Color.white).rectTransform;

        // Scrolling list of rows
        Image viewportImage = RuntimeUI.Panel("Viewport", p, mid, new Vector2(0f, -15f), new Vector2(ContentWidth + 40f, 590f), new Color(0f, 0f, 0f, 0.25f));
        RectTransform viewport = viewportImage.rectTransform;
        viewport.gameObject.AddComponent<RectMask2D>();

        content = RuntimeUI.Rect("Content", viewport, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(ContentWidth, 0f));
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = new Vector2(20f, content.offsetMin.y);
        content.offsetMax = new Vector2(-20f, content.offsetMax.y);

        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        RuntimeUI.AddScrollbar(scroll, 14f);

        // Bottom buttons
        RuntimeUI.Button("ResetTab", p, "RESET TAB", mid, new Vector2(-230f, -385f), new Vector2(360f, 70f), ResetTab);
        RuntimeUI.Button("Back", p, "BACK", mid, new Vector2(230f, -385f), new Vector2(360f, 70f), Close);
        TextMeshProUGUI hint = RuntimeUI.Text("Hint", p, "Changes save automatically", 22, mid, new Vector2(0f, -440f), new Vector2(800f, 30f));
        hint.color = new Color(1f, 1f, 1f, 0.5f);

        // Keep-or-revert bar, above the panel
        Color barColor = RuntimeUI.PanelColor;
        barColor.a = 1f;
        Image bar = RuntimeUI.Panel("TrialBar", canvas.transform, mid, new Vector2(0f, 500f), new Vector2(1480f, 72f), barColor);
        bar.raycastTarget = true;
        trialBar = bar.gameObject;
        trialText = RuntimeUI.Text("TrialText", bar.transform, "", 28, mid, new Vector2(-250f, 0f), new Vector2(900f, 60f));
        RuntimeUI.Button("Keep", bar.transform, "KEEP", mid, new Vector2(380f, 0f), new Vector2(200f, 56f), () => EndTrial(true));
        RuntimeUI.Button("Revert", bar.transform, "REVERT", mid, new Vector2(600f, 0f), new Vector2(200f, 56f), () => EndTrial(false));
        trialBar.SetActive(GameSettings.TrialPending);
        trialLeft = TrialSeconds;

        canvas.gameObject.SetActive(false);
    }

    private void ShowTab(int index)
    {
        listening = -1;
        listeningLabel = null;
        tab = index;
        tabMarker.anchoredPosition = new Vector2(-560f + index * 280f, 282f);
        for (int i = 0; i < tabButtons.Count; i++)
            tabButtons[i].GetComponentInChildren<TextMeshProUGUI>().alpha = i == index ? 1f : 0.55f;

        for (int i = content.childCount - 1; i >= 0; i--)
            Destroy(content.GetChild(i).gameObject);
        refreshers.Clear();
        tabKeys.Clear();
        rowCount = 0;

        switch (index)
        {
            case 0: BuildDisplay(); break;
            case 1: BuildGraphics(); break;
            case 2: BuildAudio(); break;
            case 3: BuildControls(); break;
            default: BuildGameplay(); break;
        }

        content.sizeDelta = new Vector2(content.sizeDelta.x, rowCount * RowHeight + 10f);
        scroll.verticalNormalizedPosition = 1f;
    }

    private void RefreshRows()
    {
        foreach (System.Action refresh in refreshers)
            refresh();
    }

    private void ResetTab()
    {
        GameSettings.ResetToDefaults(tabKeys);
        // The original sliders' rows on this tab
        if (tab == 2 && options != null)
        {
            options.audioSlider.value = 1f;
            options.musicSlider.value = 1f;
        }
        if (tab == 3 && options != null)
            options.sensitivitySlider.value = 1f;
        if (tab == 3)
            GameInput.ResetAll();
        if (tab == 0 && options != null && options.fullscreenToggle != null)
            options.fullscreenToggle.SetIsOnWithoutNotify(GameSettings.IsFullscreen);
        RefreshRows();
    }

    // ---------------------------------------------------------------- Tabs

    private void BuildDisplay()
    {
        Header("WINDOW");
        Choice("Window Mode", GameSettings.WindowMode, GameSettings.WindowModeNames, v =>
        {
            if (options != null && options.fullscreenToggle != null)
                options.fullscreenToggle.SetIsOnWithoutNotify(v != 2);
        });

        // Resolution: the monitor's sizes, plus "Native" (the desktop size)
        List<Vector2Int> sizes = GameSettings.Resolutions();
        var names = new List<string> { "Native" };
        foreach (Vector2Int s in sizes)
            names.Add(s.x + " x " + s.y);
        tabKeys.Add(GameSettings.ResWidth);
        tabKeys.Add(GameSettings.ResHeight);
        ChoiceRow("Resolution", names.ToArray(),
            () =>
            {
                var current = new Vector2Int(GameSettings.GetInt(GameSettings.ResWidth), GameSettings.GetInt(GameSettings.ResHeight));
                return sizes.IndexOf(current) + 1; // not found (or native) = 0
            },
            i =>
            {
                Vector2Int s = i == 0 ? Vector2Int.zero : sizes[i - 1];
                StartTrial();
                PlayerPrefs.SetFloat(GameSettings.ResHeight, s.y);
                GameSettings.Set(GameSettings.ResWidth, s.x);
            });

        Header("PERFORMANCE");
        ToggleRow("V-Sync", GameSettings.VSync);
        Choice("Max Frame Rate", GameSettings.FrameCap, GameSettings.FrameCapNames);
        ToggleRow("Show FPS Counter", GameSettings.ShowFps);

        Header("VIEW");
        SliderRow("Field of View", GameSettings.FieldOfView, 60f, 100f, true, v => Mathf.RoundToInt(v).ToString());
        SliderRow("Brightness", GameSettings.Brightness, -1f, 1f, false, v => (v >= 0 ? "+" : "") + Mathf.RoundToInt(v * 100f) + "%");
    }

    private void BuildGraphics()
    {
        Header("QUALITY");
        Choice("Quality Preset", GameSettings.Preset, GameSettings.PresetNames, _ => RefreshRows());
        SliderRow("Render Resolution", GameSettings.RenderScale, 0.5f, 1f, false, v => Mathf.RoundToInt(v * 100f) + (v < 0.99f ? "% (upscaled)" : "%"), AfterGraphicsChange);
        Choice("Upscaler", GameSettings.Upscaler, GameSettings.UpscalerNames, AfterGraphicsChange);
        Choice("Anti-Aliasing", GameSettings.AntiAliasing, GameSettings.AntiAliasingNames, AfterGraphicsChange);

        Header("DETAIL");
        Choice("Shadow Quality", GameSettings.Shadows, GameSettings.ShadowNames, AfterGraphicsChange);
        SliderRow("Shadow Distance", GameSettings.ShadowDistance, 10f, 150f, true, v => Mathf.RoundToInt(v) + " m", AfterGraphicsChange);
        SliderRow("Draw Distance", GameSettings.DrawDistance, 250f, 1000f, true, v => Mathf.RoundToInt(v) + " m", AfterGraphicsChange);
        Choice("Texture Quality", GameSettings.Textures, GameSettings.TextureNames, AfterGraphicsChange);
        Choice("Anisotropic Filtering", GameSettings.Anisotropic, GameSettings.AnisotropicNames, AfterGraphicsChange);

        Header("EFFECTS");
        ToggleRow("Post-Processing", GameSettings.PostProcessing);
        ToggleRow("Motion Blur", GameSettings.MotionBlur);
        ToggleRow("Ambient Occlusion", GameSettings.AmbientOcclusion);
        ToggleRow("Bloom", GameSettings.Bloom);
    }

    // After a graphics row changes by hand, the preset row reads "Custom"
    private void AfterGraphicsChange(int _) => RefreshRows();
    private void AfterGraphicsChange(float _) => RefreshRows();

    private void BuildAudio()
    {
        Header("VOLUME");
        if (options != null)
        {
            OriginalSlider("Master Volume", options.audioSlider);
            OriginalSlider("Music Volume", options.musicSlider);
        }
        ToggleRow("Mute When In Background", GameSettings.MuteInBackground);
    }

    private void BuildControls()
    {
        Header("MOUSE");
        if (options != null)
            OriginalSlider("Mouse Sensitivity", options.sensitivitySlider);
        ToggleRow("Invert Mouse Y", GameSettings.InvertY);

        Header("CAMERA");
        ToggleRow("Camera Shake", GameSettings.CameraShake);
        ToggleRow("Head Bob", GameSettings.HeadBob);

        Header("KEY BINDINGS  (click one, then press the new key)");
        for (int i = 0; i < GameInput.Count; i++)
            BindRow((GameAction)i);

        Header("CONTROLLER  (Xbox / PlayStation, plug in and play)");
        InfoRow("Left stick move, right stick look, RT shoot / gas, LT aim / brake");
        InfoRow("A jump / handbrake, X interact, Y stim / siren, B reload");
        InfoRow("L3 sprint, R3 ping, LB / RB switch weapon, View map, Menu pause");
        InfoRow("D-pad up career, D-pad down squad. Menus use the mouse.");
    }

    private void InfoRow(string text)
    {
        RectTransform row = Row("");
        TextMeshProUGUI t = RuntimeUI.Text("Info", row, text, 26, new Vector2(0f, 0.5f), new Vector2(660f, 0f), new Vector2(1260f, RowHeight), TextAlignmentOptions.Left);
        t.color = new Color(1f, 1f, 1f, 0.7f);
    }

    private void BuildGameplay()
    {
        Header("HUD");
        ToggleRow("Crosshair", GameSettings.Crosshair);
        SliderRow("Crosshair Size", GameSettings.CrosshairSize, 0.5f, 2f, false, v => Mathf.RoundToInt(v * 100f) + "%");

        Header("CO-OP");
        ToggleRow("Teammate Name Tags", GameSettings.Nameplates);
        ToggleRow("Text Chat", GameSettings.Chat);
    }

    // ---------------------------------------------------------------- Rows

    private RectTransform Row(string label)
    {
        RectTransform row = RuntimeUI.Rect("Row " + label, content, new Vector2(0.5f, 1f),
            new Vector2(0f, -rowCount * RowHeight - RowHeight * 0.5f), new Vector2(ContentWidth - 40f, RowHeight - 6f));
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.sizeDelta = new Vector2(0f, RowHeight - 6f);
        Image bg = row.gameObject.AddComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, rowCount % 2 == 0 ? 0.05f : 0.02f);
        rowCount++;

        RuntimeUI.Text("Label", row, label, 32, new Vector2(0f, 0.5f), new Vector2(330f, 0f), new Vector2(600f, RowHeight), TextAlignmentOptions.Left);
        return row;
    }

    private void Header(string title)
    {
        RectTransform row = RuntimeUI.Rect("Header " + title, content, new Vector2(0.5f, 1f),
            new Vector2(0f, -rowCount * RowHeight - RowHeight * 0.5f), new Vector2(0f, RowHeight));
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.sizeDelta = new Vector2(0f, RowHeight);
        rowCount++;
        TextMeshProUGUI t = RuntimeUI.Text("Title", row, title, 26, new Vector2(0f, 0f), new Vector2(330f, 20f), new Vector2(600f, 40f), TextAlignmentOptions.Left);
        t.color = new Color(1f, 1f, 1f, 0.55f);
    }

    private static readonly Vector2 ControlAnchor = new Vector2(1f, 0.5f);
    private const float ControlCentre = -330f; // from the row's right edge

    private void ToggleRow(string label, string key) =>
        Choice(label, key, new[] { "Off", "On" });

    private void Choice(string label, string key, string[] names, System.Action<int> after = null)
    {
        tabKeys.Add(key);
        ChoiceRow(label, names, () => GameSettings.GetInt(key), i =>
        {
            if (GameSettings.IsRisky(key))
                StartTrial();
            GameSettings.Set(key, i);
            after?.Invoke(i);
        });
    }

    // A "<  value  >" picker
    private void ChoiceRow(string label, string[] names, System.Func<int> read, System.Action<int> write)
    {
        RectTransform row = Row(label);
        TextMeshProUGUI value = RuntimeUI.Text("Value", row, "", 32, ControlAnchor, new Vector2(ControlCentre, 0f), new Vector2(380f, RowHeight));

        System.Action refresh = () => value.text = names[Mathf.Clamp(read(), 0, names.Length - 1)];
        refreshers.Add(refresh);
        refresh();

        System.Action<int> step = dir =>
        {
            int next = (Mathf.Clamp(read(), 0, names.Length - 1) + dir + names.Length) % names.Length;
            write(next);
            refresh();
        };
        Arrow(row, "<", ControlCentre - 240f, () => step(-1));
        Arrow(row, ">", ControlCentre + 240f, () => step(1));
    }

    private static void Arrow(RectTransform row, string label, float x, UnityEngine.Events.UnityAction onClick)
    {
        Button b = RuntimeUI.Button("Arrow" + label, row, label, ControlAnchor, new Vector2(x, 0f), new Vector2(70f, 56f), onClick);
        b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 34;
    }

    private void SliderRow(string label, string key, float min, float max, bool whole, System.Func<float, string> format,
        System.Action<float> after = null)
    {
        tabKeys.Add(key);
        RectTransform row = Row(label);
        TextMeshProUGUI value = RuntimeUI.Text("Value", row, "", 30, ControlAnchor, new Vector2(-70f, 0f), new Vector2(130f, RowHeight));
        Slider slider = MakeSlider(row, min, max, whole);

        System.Action refresh = () =>
        {
            float v = GameSettings.Get(key);
            slider.SetValueWithoutNotify(v);
            value.text = format(v);
        };
        refreshers.Add(refresh);
        refresh();

        slider.onValueChanged.AddListener(v =>
        {
            if (GameSettings.IsRisky(key))
                StartTrial();
            GameSettings.Set(key, v);
            value.text = format(v);
            after?.Invoke(v);
        });
    }

    // A row that drives one of the Options panel's own sliders (volume, sensitivity)
    private void OriginalSlider(string label, Slider original)
    {
        if (original == null)
            return;
        RectTransform row = Row(label);
        TextMeshProUGUI value = RuntimeUI.Text("Value", row, "", 30, ControlAnchor, new Vector2(-70f, 0f), new Vector2(130f, RowHeight));
        Slider slider = MakeSlider(row, original.minValue, original.maxValue, original.wholeNumbers);
        bool isPercent = original.maxValue <= 1.001f;
        System.Func<float, string> format = v => isPercent ? Mathf.RoundToInt(v * 100f) + "%" : v.ToString("0.0");

        System.Action refresh = () =>
        {
            slider.SetValueWithoutNotify(original.value);
            value.text = format(original.value);
        };
        refreshers.Add(refresh);
        refresh();

        slider.onValueChanged.AddListener(v =>
        {
            original.value = v; // runs the Options panel's own listener (saves and applies)
            value.text = format(v);
        });
    }

    private static Slider MakeSlider(RectTransform row, float min, float max, bool whole)
    {
        Vector2 mid = new Vector2(0.5f, 0.5f);
        RectTransform holder = RuntimeUI.Rect("Slider", row, ControlAnchor, new Vector2(ControlCentre - 30f, 0f), new Vector2(420f, 26f));

        Image background = RuntimeUI.Panel("Background", holder, mid, Vector2.zero, Vector2.zero, RuntimeUI.FieldColor);
        RuntimeUI.Stretch(background.rectTransform);
        background.raycastTarget = true;

        RectTransform fillArea = RuntimeUI.Rect("Fill Area", holder, mid, Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(fillArea);
        Image fill = RuntimeUI.Panel("Fill", fillArea, mid, Vector2.zero, Vector2.zero, MultiplayerUIStyle.Current.buttonColor);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.sizeDelta = Vector2.zero;

        RectTransform handleArea = RuntimeUI.Rect("Handle Slide Area", holder, mid, Vector2.zero, Vector2.zero);
        RuntimeUI.Stretch(handleArea);
        handleArea.offsetMin = new Vector2(12f, 0f);
        handleArea.offsetMax = new Vector2(-12f, 0f);
        Image handle = RuntimeUI.Panel("Handle", handleArea, mid, Vector2.zero, new Vector2(24f, 44f), Color.white);
        handle.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        handle.rectTransform.anchorMax = new Vector2(0f, 0.5f);

        Slider slider = holder.gameObject.AddComponent<Slider>();
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = whole;
        return slider;
    }
}
