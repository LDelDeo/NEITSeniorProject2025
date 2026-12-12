using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// The map's place names ("Weapon Painter", "Deldedria", ...) are 3D texts sized for the big map.
/// The minimap camera is zoomed in much closer, so the same texts filled the minimap and ran off its edges.
/// While the minimap camera renders, this shrinks those texts, and puts them back right after,
/// so the big map is unchanged. Crime labels (MapLabel, "PURSUIT") keep their size.
/// </summary>
public class MinimapLabels : MonoBehaviour
{
    private const float Shrink = 0.45f;

    private readonly List<Transform> labels = new List<Transform>();
    private readonly List<Vector3> sizes = new List<Vector3>();
    // Icons that are children of a label (the station badge under "Police Station"): shrinking the
    // label pulled them toward its centre, so on the minimap they sat in the wrong place. They're
    // counter-scaled so they keep their real spot and size.
    private readonly List<(Transform t, Vector3 pos, Vector3 scale)> icons = new List<(Transform, Vector3, Vector3)>();
    private Camera minimapCam;
    private bool shrunk;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name == MultiplayerSession.GameScene && FindFirstObjectByType<MinimapLabels>() == null)
            new GameObject("MinimapLabels").AddComponent<MinimapLabels>();
    }

    private void Start()
    {
        int layer = LayerMask.NameToLayer("MapMarker");
        foreach (TextMeshPro t in FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.gameObject.layer != layer || t.GetComponent<MapLabel>() != null)
                continue;
            labels.Add(t.transform);
            sizes.Add(t.transform.localScale);
            wasAt.Add(t.transform.position);
            foreach (Transform child in t.transform)
                icons.Add((child, child.localPosition, child.localScale));
        }
        Debug.Log("[MinimapLabels] shrinking " + labels.Count + " map names on the minimap");
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += Begin;
        RenderPipelineManager.endCameraRendering += End;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Begin;
        RenderPipelineManager.endCameraRendering -= End;
        Restore();
    }

    private bool IsMinimap(Camera cam)
    {
        if (minimapCam == null)
        {
            if (cam.GetComponent<MinimapFollow>() == null)
                return false;
            minimapCam = cam;
        }
        return cam == minimapCam;
    }

    private void Begin(ScriptableRenderContext ctx, Camera cam)
    {
        if (!IsMinimap(cam))
            return;
        // Each name shrinks towards its own icon (or its own middle when it has none), not towards
        // its pivot: names whose pivot isn't their middle slid off to one side of their icon
        for (int i = 0; i < labels.Count; i++)
        {
            Transform l = labels[i];
            if (l == null)
                continue;
            Vector3 anchor = Anchor(i);
            wasAt[i] = l.position;
            foreach (var icon in icons)
                if (icon.t != null && icon.t.parent == l)
                    iconAt[icon.t] = icon.t.position;
            l.localScale = sizes[i] * Shrink;
            l.position = anchor + (wasAt[i] - anchor) * Shrink;
        }
        foreach (var icon in icons)
            if (icon.t != null && iconAt.TryGetValue(icon.t, out Vector3 at))
            {
                icon.t.position = at; // icons keep their real spot and size
                icon.t.localScale = icon.scale / Shrink;
            }
        shrunk = true;
    }

    private readonly List<Vector3> wasAt = new List<Vector3>();
    private readonly Dictionary<Transform, Vector3> iconAt = new Dictionary<Transform, Vector3>();

    // Where a name shrinks towards: the icon under it, or the middle of the text
    private Vector3 Anchor(int i)
    {
        Transform l = labels[i];
        foreach (var icon in icons)
            if (icon.t != null && icon.t.parent == l && icon.t.gameObject.activeInHierarchy)
                return icon.t.position;
        Renderer r = l.GetComponent<Renderer>();
        return r != null && r.bounds.size.sqrMagnitude > 0f ? r.bounds.center : l.position;
    }

    private void End(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam == minimapCam)
            Restore();
    }

    private void Restore()
    {
        if (!shrunk)
            return;
        for (int i = 0; i < labels.Count; i++)
            if (labels[i] != null)
            {
                labels[i].localScale = sizes[i];
                labels[i].position = wasAt[i];
            }
        foreach (var icon in icons)
            if (icon.t != null)
            {
                icon.t.localPosition = icon.pos;
                icon.t.localScale = icon.scale;
            }
        shrunk = false;
    }
}
