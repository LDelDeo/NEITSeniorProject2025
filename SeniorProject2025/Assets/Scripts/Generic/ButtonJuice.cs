using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Menu polish: every button grows a little when you hover it and squashes when you click, with a
/// springy ease (unscaled time, so it works while paused). Added at runtime to the buttons in each
/// scene; buttons that already have an Animator (their own animations) are left alone.
/// </summary>
public class ButtonJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    private const float HoverScale = 1.06f;
    private const float PressScale = 0.94f;
    private const float Speed = 18f;

    private Vector3 baseScale;
    private float target = 1f, current = 1f;
    private bool hovered;
    private Selectable selectable;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        AddToScene(SceneManager.GetActiveScene());
        SceneManager.sceneLoaded += (scene, mode) => AddToScene(scene);
    }

    private static void AddToScene(Scene scene)
    {
        if (!scene.IsValid())
            return;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Button b in root.GetComponentsInChildren<Button>(true))
                Add(b);
    }

    public static void Add(Button b)
    {
        if (b == null || b.GetComponent<ButtonJuice>() != null || b.GetComponent<Animator>() != null)
            return;
        b.gameObject.AddComponent<ButtonJuice>();
    }

    private void Awake()
    {
        baseScale = transform.localScale;
        selectable = GetComponent<Selectable>();
    }

    private void OnDisable()
    {
        hovered = false;
        target = current = 1f;
        transform.localScale = baseScale;
    }

    private bool Usable => selectable == null || (selectable.interactable && selectable.enabled);

    public void OnPointerEnter(PointerEventData e) { hovered = true; target = Usable ? HoverScale : 1f; }
    public void OnPointerExit(PointerEventData e) { hovered = false; target = 1f; }
    public void OnPointerDown(PointerEventData e) { if (Usable) target = PressScale; }
    public void OnPointerUp(PointerEventData e) { target = hovered && Usable ? HoverScale : 1f; }

    private void Update()
    {
        if (Mathf.Approximately(current, target))
            return;
        current = Mathf.Lerp(current, target, 1f - Mathf.Exp(-Speed * Time.unscaledDeltaTime));
        if (Mathf.Abs(current - target) < 0.001f)
            current = target;
        transform.localScale = baseScale * current;
    }
}
