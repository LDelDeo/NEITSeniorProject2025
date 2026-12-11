using UnityEngine;

/// <summary>
/// A live 3D preview of your officer for the character customiser: a copy of the co-op officer
/// model, far below the menu, slowly turning, filmed by its own camera into a texture that the menu
/// shows. Only that camera sees it (its own layer), and it has its own light.
/// </summary>
public class OfficerPreview : MonoBehaviour
{
    private const int PreviewLayer = 31;  // unused in the project
    private static readonly Vector3 Spot = new Vector3(0f, -1000f, 0f);
    private const float TurnSpeed = 25f;  // degrees a second

    private Transform model;
    private OfficerLookApplier look;
    private Camera cam;
    private RenderTexture texture;

    public RenderTexture Texture => texture;

    public static OfficerPreview Create(int width, int height)
    {
        var go = new GameObject("OfficerPreview");
        var preview = go.AddComponent<OfficerPreview>();
        if (!preview.Build(width, height))
        {
            Destroy(go);
            return null;
        }
        return preview;
    }

    private bool Build(int width, int height)
    {
        var root = new GameObject("Model").transform;
        root.SetParent(transform, false);
        root.position = Spot;
        Transform body = BuildBody(root, PreviewLayer, withGun: true);
        if (body == null)
            return false;
        model = root;
        look = root.gameObject.AddComponent<OfficerLookApplier>();

        // Frame the whole body
        Bounds bounds = new Bounds(Spot + Vector3.up, Vector3.one);
        bool any = false;
        foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
        {
            if (!any) { bounds = r.bounds; any = true; }
            else bounds.Encapsulate(r.bounds);
        }
        float tall = Mathf.Clamp(bounds.size.y, 1f, 3f);
        Vector3 aim = new Vector3(Spot.x, Spot.y + tall * 0.5f, Spot.z);

        texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "OfficerPreview" };
        texture.Create();

        var camGo = new GameObject("PreviewCamera");
        camGo.transform.SetParent(transform, false);
        cam = camGo.AddComponent<Camera>();
        cam.cullingMask = 1 << PreviewLayer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.fieldOfView = 30f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 50f;
        cam.targetTexture = texture;
        float distance = tall * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.2f;
        camGo.transform.position = aim + new Vector3(0f, tall * 0.05f, distance);
        camGo.transform.LookAt(aim);

        var lightGo = new GameObject("PreviewLight");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.rotation = Quaternion.Euler(25f, 200f, 0f); // from the front, a little to the side
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        light.cullingMask = 1 << PreviewLayer;

        Refresh();
        return true;
    }

    /// <summary>
    /// A copy of the co-op officer's body (the part with the Animator) under <paramref name="parent"/>,
    /// with no scripts or colliders, for previews and the hired officers in the city. No gun or baton
    /// unless <paramref name="withGun"/> (the pistol in hand, as teammates see you in co-op).
    /// </summary>
    public static Transform BuildBody(Transform parent, int layer, bool withGun = false)
    {
        GameObject prefab = Resources.Load<GameObject>("Multiplayer/NetworkPlayer");
        if (prefab == null)
            return null;

        // Copy the player under an inactive object so none of its network scripts start, then keep
        // only the body (the part with the Animator)
        var holder = new GameObject("Holder");
        holder.SetActive(false);
        GameObject copy = Instantiate(prefab, holder.transform);
        Animator anim = copy.GetComponentInChildren<Animator>(true);
        if (anim == null)
        {
            Destroy(holder);
            return null;
        }

        Transform body = anim.transform;
        body.SetParent(parent, false);
        body.localPosition = Vector3.zero;
        body.localRotation = Quaternion.identity;
        Destroy(holder);

        foreach (Transform t in body.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = layer;
            if (t.name.StartsWith("WeaponHold"))
                t.gameObject.SetActive(withGun && t.name == "WeaponHold_Gun");
        }
        foreach (MonoBehaviour b in body.GetComponentsInChildren<MonoBehaviour>(true))
            Destroy(b);
        foreach (Collider c in body.GetComponentsInChildren<Collider>(true))
            Destroy(c);
        foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
            r.enabled = true;
        if (withGun)
            PaintGunBlack(body);
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        return body;
    }

    // In the city the held pistol gets its colour (or camo) from the gun shop; on the menu there is
    // none, so it showed plain white. Paint it the pistol's normal black.
    private static Material gunBlack;

    private static void PaintGunBlack(Transform body)
    {
        foreach (Transform t in body.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "WeaponHold_Gun")
                continue;
            foreach (MeshRenderer r in t.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                if (gunBlack == null && mats.Length > 0 && mats[0] != null)
                {
                    gunBlack = new Material(mats[0]) { name = "PreviewGunBlack" };
                    Color black = new Color(0.07f, 0.07f, 0.08f);
                    if (gunBlack.HasProperty("_BaseColor")) gunBlack.SetColor("_BaseColor", black);
                    if (gunBlack.HasProperty("_Color")) gunBlack.SetColor("_Color", black);
                    if (gunBlack.HasProperty("_BaseMap")) gunBlack.SetTexture("_BaseMap", null);
                    if (gunBlack.HasProperty("_MainTex")) gunBlack.SetTexture("_MainTex", null);
                    if (gunBlack.HasProperty("_Smoothness")) gunBlack.SetFloat("_Smoothness", 0.45f);
                }
                if (gunBlack == null)
                    continue;
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = gunBlack;
                r.sharedMaterials = mats;
            }
        }
    }

    /// <summary>Shows a given look (a hired officer's) instead of yours.</summary>
    public void Show(int packed)
    {
        if (look != null)
            look.Apply(packed);
    }

    /// <summary>Puts the saved look on the model (call after a pick).</summary>
    public void Refresh()
    {
        if (look != null)
            look.Apply(OfficerLook.Packed);
    }

    void Update()
    {
        if (model != null)
            model.Rotate(0f, TurnSpeed * Time.unscaledDeltaTime, 0f, Space.World);
    }

    void OnDestroy()
    {
        if (cam != null)
            cam.targetTexture = null;
        if (texture != null)
        {
            texture.Release();
            Destroy(texture);
        }
    }
}
