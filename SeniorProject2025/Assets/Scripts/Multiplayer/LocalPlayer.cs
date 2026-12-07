using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One place to get "the player" on this machine.
///
/// The first-person rig in MainScene (camera, arms, HUD, car controls) stays a normal, local-only object.
/// In online co-op every machine has its own copy of that rig, and other players are shown as
/// <see cref="NetworkPlayer"/> avatars. Avatars are never tagged "Player" and carry none of the rig's
/// components, so everything here always means "me", never a teammate.
///
/// The rig's scripts register themselves in Awake, so these lookups are free. If something asks
/// before that (or the object was inactive), it falls back to one scene search and caches the result.
/// Unity's fake-null makes the cache refresh itself after a scene reload. While there is no rig
/// (main menu) the fallback search runs at most twice a second instead of every call.
/// </summary>
public static class LocalPlayer
{
    private static GameObject taggedObject;
    private static FPController controller;
    private static FPShooting shooting;
    private static PlayerHealth health;
    private static PlayerStats stats;
    private static PlayerData data;
    private static EnterCarScript car;
    private static PlayerMap map;

    private const float SearchInterval = 0.5f;
    private static float nextTagSearch, nextControllerSearch, nextShootingSearch, nextHealthSearch,
        nextStatsSearch, nextDataSearch, nextCarSearch, nextMapSearch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        taggedObject = null; controller = null; shooting = null; health = null;
        stats = null; data = null; car = null; map = null;
        ResetSearchTimers();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // A new scene may have a rig: allow an immediate search
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ResetSearchTimers();

    private static void ResetSearchTimers()
    {
        nextTagSearch = nextControllerSearch = nextShootingSearch = nextHealthSearch =
            nextStatsSearch = nextDataSearch = nextCarSearch = nextMapSearch = 0f;
    }

    /// <summary>The object tagged "Player" (what enemies and triggers look for).</summary>
    public static GameObject GameObject
    {
        get
        {
            if (taggedObject == null && Time.unscaledTime >= nextTagSearch)
            {
                taggedObject = UnityEngine.GameObject.FindWithTag("Player");
                if (taggedObject == null)
                    nextTagSearch = Time.unscaledTime + SearchInterval;
            }
            return taggedObject;
        }
    }

    public static FPController Controller => Get(ref controller, ref nextControllerSearch);
    public static FPShooting Shooting => Get(ref shooting, ref nextShootingSearch);
    public static PlayerHealth Health => Get(ref health, ref nextHealthSearch);
    public static PlayerStats Stats => Get(ref stats, ref nextStatsSearch);
    public static PlayerData Data => Get(ref data, ref nextDataSearch);
    public static EnterCarScript Car => Get(ref car, ref nextCarSearch);
    public static PlayerMap Map => Get(ref map, ref nextMapSearch);

    /// <summary>The rig's root transform (the object with the CharacterController), or null outside the game scene.</summary>
    public static Transform Transform => Controller != null ? Controller.transform : null;

    /// <summary>True while this machine's player is sitting in their cop car.</summary>
    public static bool IsInCar => Car != null && Car.isInCar;

    public static void Register(FPController c) => controller = c;
    public static void Register(FPShooting s) => shooting = s;
    public static void Register(PlayerHealth h) => health = h;
    public static void Register(PlayerStats s) => stats = s;
    public static void Register(PlayerData d) => data = d;
    public static void Register(EnterCarScript c) => car = c;
    public static void Register(PlayerMap m) => map = m;

    private static T Get<T>(ref T cached, ref float nextSearch) where T : Object
    {
        if (cached == null && Time.unscaledTime >= nextSearch)
        {
            cached = Object.FindFirstObjectByType<T>();
            if (cached == null)
                nextSearch = Time.unscaledTime + SearchInterval;
        }
        return cached;
    }
}
