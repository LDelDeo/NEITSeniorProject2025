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
        "Ranks unlock perks: faster reloads, cheaper medical bills, better casino luck.",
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
            // The menu's own copy carries the artwork: hand it over if the running one has none
            if ((Instance.loadingImages == null || Instance.loadingImages.Count == 0) && loadingImages != null)
                Instance.loadingImages = loadingImages;
            if (Instance.prefabInstance == null && loadingScreenPrefab != null)
                Instance.UsePrefab(loadingScreenPrefab);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        if (loadingScreenPrefab != null)
            UsePrefab(loadingScreenPrefab);
        BuildOverlay();
        SetVisible(false, 0f);
    }

    private void UsePrefab(GameObject prefab)
    {
        loadingScreenPrefab = prefab;
        prefabInstance = Instantiate(prefab);
        prefabInstance.name = "LoadingScreenCanvas";
        DontDestroyOnLoad(prefabInstance);

        Canvas c = prefabInstance.GetComponent<Canvas>();
        if (c != null)
            c.sortingOrder = SortingOrder; // above every HUD, menu and toast

        prefabGroup = prefabInstance.GetComponent<CanvasGroup>();
        if (prefabGroup == null)
            prefabGroup = prefabInstance.AddComponent<CanvasGroup>();

        Transform img = prefabInstance.transform.Find("RandomSplashImage");
        if (img != null)
            splashImage = img.GetComponent<Image>();

        prefabGroup.alpha = 0f;
        prefabInstance.SetActive(false);
    }

    private void BuildOverlay()
    {
        overlay = RuntimeUI.CreateOverlayCanvas("LoadingScreenOverlay", SortingOrder + 1);
        DontDestroyOnLoad(overlay.gameObject);
        overlayGroup = overlay.gameObject.AddComponent<CanvasGroup>();
        overlayGroup.blocksRaycasts = true; // nothing behind it can be clicked during a load

        // Without the menu's artwork (you started in another scene), a plain dark screen
        if (prefabInstance == null)
        {
            Image bg = RuntimeUI.Panel("Background", overlay.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.04f, 0.05f, 0.08f, 1f));
            RuntimeUI.Stretch(bg.rectTransform);
            RuntimeUI.Text("Title", overlay.transform, "CLOCKED IN", 72f, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1200f, 100f));
        }

        // Bottom strip: tip, progress bar, percent. Kept to the left half, so the artwork's own
        // "Loading..." text and animation (bottom right) stay clear.
        Image strip = RuntimeUI.Panel("Strip", overlay.transform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1920f, 140f), new Color(0f, 0f, 0f, 0.55f));
        strip.raycastTarget = false;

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

        if (splashImage != null && loadingImages != null && loadingImages.Count > 0)
            splashImage.sprite = loadingImages[Random.Range(0, loadingImages.Count)];
        tipText.text = "TIP: " + Tips[Random.Range(0, Tips.Length)];
        SetProgress(0f);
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
