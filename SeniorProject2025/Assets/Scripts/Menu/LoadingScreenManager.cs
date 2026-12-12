using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;

/// <summary>
/// The one loading screen for every scene change: menus, the city, shops, casino games, and the host
/// taking everyone into the city online.
///
/// Built so it can't get stuck:
///  - Always available: if the scene you started in has no LoadingScreenManager, one is made.
///  - Never left half way: a watchdog finishes the load (or hides the screen) if anything goes wrong,
///    and a request for a scene that isn't in the build is refused instead of hanging on black.
///  - Real progress bar: the scene loads in the background, then switches in once it's ready.
///  - Waits for the new scene to settle (two frames) before fading out, so you don't see it pop in.
///  - Unpauses time and audio, so leaving a paused game can't freeze the next scene.
/// </summary>
public class LoadingScreenManager : MonoBehaviour
{
    public static LoadingScreenManager Instance;

    [Header("Loading Screen Setup")]
    public GameObject loadingScreenPrefab;

    [Header("Random Image")]
    public Image splashImage; // Found in the prefab by name
    public List<Sprite> loadingImages; // Assign in Inspector

    public float fadeDuration = 0.35f;

    /// <summary>True while a loading screen is showing.</summary>
    public static bool IsLoading => Instance != null && Instance.isLoading;

    private const int SortingOrder = 32000;
    private const float BarWidth = 820f;
    private const float Timeout = 60f;     // give up waiting on a load after this long
    private const float StallFrames = 30f; // the load routine stopped updating (it hit an error)

    private static readonly string[] Tips =
    {
        "Headshots do double damage. A red marker means the kill.",
        "Hire officers at the station to handle crimes for you.",
        "Higher tier crimes pay more, but they bite back.",
        "Ranks unlock perks: cheaper medical bills, faster reloads, better casino luck.",
        "Watch the banner: city events double your XP or your pay for a while.",
        "Ram a reckless driver to fill the BUSTED meter faster.",
        "Upgrades at the station make every shift easier.",
        "Online, crimes you help clear pay you too.",
    };

    private GameObject prefabInstance;
    private CanvasGroup prefabGroup;
    private Canvas overlay;
    private CanvasGroup overlayGroup;
    private Image barFill;
    private TextMeshProUGUI percentText, tipText;
    private TextMeshProUGUI loadingText;
    private RawImage shot;
    private AspectRatioFitter shotFit;
    private static Texture2D[] screenshots; // Resources/LoadingScreens

    private bool isLoading;
    private string target;
    private float startedAt;
    private int beatFrame;
    private float beatTime;
    private float shownProgress;

    private NetworkSceneManager hookedNetScenes;

    /// <summary>Loads a scene behind the loading screen. Safe to call from anywhere.</summary>
    public static void Load(string sceneName)
    {
        Ensure().LoadSceneWithLoadingScreen(sceneName);
    }

    public static LoadingScreenManager Ensure()
    {
        if (Instance == null)
        {
            var go = new GameObject("LoadingScreenManager");
            go.AddComponent<LoadingScreenManager>(); // Awake sets Instance
        }
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        // The old prefab (spinning badge and art) is no longer used: the overlay shows city screenshots
        Instance = this;
        DontDestroyOnLoad(gameObject);
        BuildOverlay();
        SetVisible(false, 0f);
    }

    private void BuildOverlay()
    {
        overlay = RuntimeUI.CreateOverlayCanvas("LoadingScreenOverlay", SortingOrder + 1);
        DontDestroyOnLoad(overlay.gameObject);
        overlayGroup = overlay.gameObject.AddComponent<CanvasGroup>();
        overlayGroup.blocksRaycasts = true; // nothing behind it can be clicked during a load

        // A dark base, then a random shot of the city filling the screen (cropped, never stretched)
        Image bg = RuntimeUI.Panel("Background", overlay.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.04f, 0.05f, 0.08f, 1f));
        RuntimeUI.Stretch(bg.rectTransform);
        var shotGo = new GameObject("Screenshot", typeof(RectTransform));
        shotGo.transform.SetParent(overlay.transform, false);
        shot = shotGo.AddComponent<RawImage>();
        shot.raycastTarget = false;
        shotFit = shotGo.AddComponent<AspectRatioFitter>();
        shotFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        shotFit.aspectRatio = 16f / 9f;
        shot.enabled = false;

        // The Clocked In logo, top left
        Texture2D logo = Resources.Load<Texture2D>("LoadingLogo");
        if (logo != null)
        {
            var logoGo = new GameObject("Logo", typeof(RectTransform));
            logoGo.transform.SetParent(overlay.transform, false);
            RawImage li = logoGo.AddComponent<RawImage>();
            li.texture = logo;
            li.raycastTarget = false;
            RectTransform lr = li.rectTransform;
            lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0f, 1f);
            float h = 190f;
            lr.sizeDelta = new Vector2(h * logo.width / logo.height, h);
            lr.anchoredPosition = new Vector2(40f, -30f);
        }
        else
            RuntimeUI.Text("Title", overlay.transform, "CLOCKED IN", 72f, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1200f, 100f));

        // Bottom strip: tip, progress bar, percent, and LOADING on the right
        Image strip = RuntimeUI.Panel("Strip", overlay.transform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1920f, 140f), new Color(0f, 0f, 0f, 0.55f));
        strip.raycastTarget = false;
        TextMeshProUGUI loading = RuntimeUI.Text("Loading", overlay.transform, "LOADING", 34f, new Vector2(1f, 0f), new Vector2(-60f, 70f), new Vector2(400f, 50f), TextAlignmentOptions.Right);
        loading.rectTransform.pivot = new Vector2(1f, 0.5f);
        loadingText = loading;

        tipText = RuntimeUI.Text("Tip", overlay.transform, "", 24f, new Vector2(0f, 0f), new Vector2(60f, 98f), new Vector2(BarWidth + 80f, 40f), TextAlignmentOptions.Left);
        tipText.rectTransform.pivot = new Vector2(0f, 0.5f);
        tipText.color = new Color(1f, 1f, 1f, 0.85f);

        Image barBack = RuntimeUI.Panel("BarBack", overlay.transform, new Vector2(0f, 0f), new Vector2(60f, 54f), new Vector2(BarWidth, 10f), new Color(1f, 1f, 1f, 0.15f));
        barBack.rectTransform.pivot = new Vector2(0f, 0.5f);
        barBack.raycastTarget = false;
        barFill = RuntimeUI.Panel("BarFill", barBack.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 10f), new Color(0.25f, 0.6f, 1f, 1f));
        barFill.rectTransform.pivot = new Vector2(0f, 0.5f);
        barFill.raycastTarget = false;

        percentText = RuntimeUI.Text("Percent", overlay.transform, "0%", 22f, new Vector2(0f, 0f), new Vector2(60f + BarWidth + 16f, 54f), new Vector2(100f, 30f), TextAlignmentOptions.Left);
        percentText.rectTransform.pivot = new Vector2(0f, 0.5f);
        percentText.color = new Color(1f, 1f, 1f, 0.7f);

        overlay.gameObject.SetActive(false);
    }

    public void LoadSceneWithLoadingScreen(string sceneName)
    {
        // A shop open on top of the city (online, or single player): "back to the city" just closes it
        if (sceneName == MultiplayerSession.GameScene && OnlineOverlay.IsOpen && OnlineOverlay.TryClose())
            return;

        // A second request while already loading would load the scene twice
        if (isLoading)
            return;

        if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"LoadingScreen: scene '{sceneName}' isn't in the build settings, so it can't be loaded.");
            return;
        }

        StartCoroutine(LoadRoutine(sceneName));
    }

    /// <summary>
    /// Shows the loading screen while someone else loads the scene (the host taking everyone into the
    /// city online), and hides it once that scene is in.
    /// </summary>
    public static void ShowUntilLoaded(string sceneName)
    {
        LoadingScreenManager m = Ensure();
        if (m.isLoading)
            return;
        m.StartCoroutine(m.WaitRoutine(sceneName));
    }

    private void Begin(string sceneName)
    {
        isLoading = true;
        target = sceneName;
        startedAt = Time.realtimeSinceStartup;
        shownProgress = 0f;
        Beat();

        PickScreenshot();
        tipText.text = "TIP: " + Tips[Random.Range(0, Tips.Length)];
        SetProgress(0f);
    }

    private int lastShot = -1;

    // A different shot of the city each time
    private void PickScreenshot()
    {
        if (screenshots == null)
            screenshots = Resources.LoadAll<Texture2D>("LoadingScreens");
        if (shot == null || screenshots.Length == 0)
            return;
        int i = Random.Range(0, screenshots.Length);
        if (screenshots.Length > 1 && i == lastShot)
            i = (i + 1) % screenshots.Length;
        lastShot = i;
        Texture2D t = screenshots[i];
        shot.texture = t;
        shotFit.aspectRatio = (float)t.width / t.height;
        shot.enabled = true;
    }

    private IEnumerator LoadRoutine(string sceneName)
    {
        Begin(sceneName);
        yield return Fade(0f, 1f);

        // Leaving a paused game: a stopped clock or muted audio would carry into the next scene
        Time.timeScale = 1f;
        AudioListener.pause = false;

        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        if (op == null)
        {
            Debug.LogError($"LoadingScreen: couldn't start loading '{sceneName}'.");
            yield return Finish();
            yield break;
        }

        // Load in the background, then switch in when it's ready
        op.allowSceneActivation = false;
        while (op.progress < 0.9f)
        {
            Beat();
            SetProgress(Mathf.MoveTowards(shownProgress, op.progress / 0.9f * 0.9f, Time.unscaledDeltaTime * 1.5f));
            yield return null;
        }
        while (shownProgress < 0.999f)
        {
            Beat();
            SetProgress(Mathf.MoveTowards(shownProgress, 1f, Time.unscaledDeltaTime * 3f));
            yield return null;
        }

        op.allowSceneActivation = true;
        while (!op.isDone)
        {
            Beat();
            yield return null;
        }

        yield return Finish();
    }

    private IEnumerator WaitRoutine(string sceneName)
    {
        Begin(sceneName);
        yield return Fade(0f, 1f);
        while (SceneManager.GetActiveScene().name != sceneName)
        {
            Beat();
            SetProgress(Mathf.MoveTowards(shownProgress, 0.9f, Time.unscaledDeltaTime * 0.4f));
            yield return null;
        }
        SetProgress(1f);
        yield return Finish();
    }

    private IEnumerator Finish()
    {
        // Let the new scene run its first frames (spawns, UI setup) behind the screen
        for (int i = 0; i < 2; i++)
        {
            Beat();
            yield return null;
        }
        float wait = Time.realtimeSinceStartup + 0.15f;
        while (Time.realtimeSinceStartup < wait)
        {
            Beat();
            yield return null;
        }

        yield return Fade(1f, 0f);
        Hide();
    }

    private void Hide()
    {
        SetVisible(false, 0f);
        isLoading = false;
        target = null;
    }

    private IEnumerator Fade(float from, float to)
    {
        SetVisible(true, from);
        float t = 0f;
        float duration = Mathf.Max(0.01f, fadeDuration);
        while (t < duration)
        {
            Beat();
            SetVisible(true, Mathf.Lerp(from, to, t / duration));
            t += Mathf.Min(Time.unscaledDeltaTime, 0.05f); // a long hitch doesn't skip the fade
            yield return null;
        }
        SetVisible(true, to);
    }

    private void SetVisible(bool visible, float alpha)
    {
        if (prefabInstance != null)
        {
            prefabInstance.SetActive(visible);
            prefabGroup.alpha = alpha;
            prefabGroup.blocksRaycasts = visible;
        }
        if (overlay != null)
        {
            overlay.gameObject.SetActive(visible);
            overlayGroup.alpha = alpha;
        }
    }

    private void SetProgress(float p)
    {
        shownProgress = Mathf.Clamp01(p);
        if (barFill != null)
            barFill.rectTransform.sizeDelta = new Vector2(BarWidth * shownProgress, 10f);
        if (percentText != null)
            percentText.text = Mathf.RoundToInt(shownProgress * 100f) + "%";
    }

    private void Beat()
    {
        beatFrame = Time.frameCount;
        beatTime = Time.realtimeSinceStartup;
    }

    void Update()
    {
        HookNetworkScenes();

        if (!isLoading)
            return;

        if (loadingText != null)
            loadingText.text = "LOADING" + new string('.', (int)(Time.unscaledTime * 2.5f) % 4);

        // Watchdog. The load routine stopped (an error in a scene's startup code can kill it), or the
        // load is taking far too long: finish the job directly instead of leaving the screen up.
        bool stalled = Time.frameCount - beatFrame > StallFrames && Time.realtimeSinceStartup - beatTime > 3f;
        bool tooLong = Time.realtimeSinceStartup - startedAt > Timeout;
        if (!stalled && !tooLong)
            return;

        Debug.LogWarning($"LoadingScreen: recovering a stuck load of '{target}' ({(stalled ? "stalled" : "timed out")}).");
        string scene = target;
        StopAllCoroutines();
        Time.timeScale = 1f;
        AudioListener.pause = false;
        if (!string.IsNullOrEmpty(scene) && SceneManager.GetActiveScene().name != scene && !MultiplayerSession.IsOnline
            && Application.CanStreamedLevelBeLoaded(scene))
        {
            SceneManager.LoadScene(scene);
        }
        Hide();
    }

    // Online, the host's "start game" loads the city for everyone: show the screen for that too
    private void HookNetworkScenes()
    {
        NetworkManager nm = NetworkManager.Singleton;
        NetworkSceneManager scenes = nm != null ? nm.SceneManager : null;
        if (scenes == hookedNetScenes)
            return;
        if (hookedNetScenes != null)
            hookedNetScenes.OnSceneEvent -= OnNetworkSceneEvent;
        hookedNetScenes = scenes;
        if (scenes != null)
            scenes.OnSceneEvent += OnNetworkSceneEvent;
    }

    private void OnNetworkSceneEvent(SceneEvent e)
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || e.ClientId != nm.LocalClientId)
            return;
        if (e.SceneEventType == SceneEventType.Load && e.LoadSceneMode == LoadSceneMode.Single)
            ShowUntilLoaded(e.SceneName);
    }

    void OnDestroy()
    {
        if (hookedNetScenes != null)
            hookedNetScenes.OnSceneEvent -= OnNetworkSceneEvent;
        if (Instance == this)
            Instance = null;
    }
}
