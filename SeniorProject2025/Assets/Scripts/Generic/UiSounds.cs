using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A soft hover sound on every usable button, toggle and slider in the game (player upgrades,
/// pause menu, station, shops...), including UI built at runtime: each frame it looks at what's
/// under the cursor and plays the hover sound when that changes to a new usable control. Buttons
/// that already have their own hover sound (UIButtonSound, the main menu) are left to it.
/// </summary>
public class UiSounds : MonoBehaviour
{
    private static UiSounds instance;
    private AudioSource source;
    private AudioClip hover;
    private AudioClip click;
    private Selectable last;
    private readonly List<RaycastResult> hits = new List<RaycastResult>();
    private PointerEventData pointer;
    private EventSystem pointerOwner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init() => Ensure();

    private static UiSounds Ensure()
    {
        if (instance == null)
        {
            var go = new GameObject("UiSounds");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<UiSounds>();
        }
        return instance;
    }

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.ignoreListenerPause = true; // works on the pause menu
        source.priority = 0;
        hover = Resources.Load<AudioClip>("SFX/UI/ButtonHover");
        if (hover != null) hover.LoadAudioData();
        click = Resources.Load<AudioClip>("SFX/UI/ButtonClick");
        if (click != null) click.LoadAudioData();
    }

    /// <summary>The hover sound, once.</summary>
    public static void Hover()
    {
        UiSounds s = Ensure();
        if (s.hover != null)
            s.source.PlayOneShot(s.hover, 0.5f);
    }

    /// <summary>The click sound, once.</summary>
    public static void Click()
    {
        UiSounds s = Ensure();
        if (s.click != null)
            s.source.PlayOneShot(s.click, 0.6f);
    }

    private void Update()
    {
        EventSystem es = EventSystem.current;
        if (es == null || (Cursor.lockState == CursorLockMode.Locked && !Cursor.visible))
        {
            last = null;
            return;
        }
        if (pointer == null || pointerOwner != es)
        { pointer = new PointerEventData(es); pointerOwner = es; }
        pointer.position = Input.mousePosition;
        hits.Clear();
        es.RaycastAll(pointer, hits);

        Selectable over = null;
        foreach (RaycastResult r in hits)
        {
            if (r.gameObject == null) continue;
            over = r.gameObject.GetComponentInParent<Selectable>();
            break; // only the top-most thing under the cursor
        }
        if (over != null && Input.GetMouseButtonDown(0) && over.IsInteractable() && over.isActiveAndEnabled)
        {
            UIButtonSound mine = over.GetComponent<UIButtonSound>();
            if (mine == null || mine.clickSound == null || mine.audioSource == null)
                Click();
        }
        if (over == last)
            return;
        last = over;
        if (over == null || !over.IsInteractable() || !over.isActiveAndEnabled)
            return;
        UIButtonSound own = over.GetComponent<UIButtonSound>();
        if (own != null && own.hoverSound != null && own.audioSource != null)
            return;
        Hover();
    }
}
