using UnityEngine;
using UnityEngine.Rendering.Universal;

public class MinimapFollow : MonoBehaviour
{
    public Transform target;

    [Header("Performance")]
    [Tooltip("How many times per second the minimap is re-rendered. 0 = every frame (old behaviour)")]
    [SerializeField] private float minimapRenderRate = 30f;
    [Tooltip("Skip shadows, depth/opaque copies and post-processing for the minimap camera")]
    [SerializeField] private bool cheapRendering = true;

    private float fixedY;
    private Camera cam;
    private float renderTimer;

    void Start()
    {
        fixedY = transform.position.y;
        cam = GetComponent<Camera>();

        if (cam != null && cheapRendering)
        {
            // The minimap was rendering the whole city a second time every frame with shadows,
            // depth + colour copies and post-processing, which roughly doubled the rendering cost.
            UniversalAdditionalCameraData data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (data != null)
            {
                data.renderShadows = false;
                data.requiresDepthOption = CameraOverrideOption.Off;
                data.requiresColorOption = CameraOverrideOption.Off;
                data.renderPostProcessing = false;
            }
        }
    }

    void LateUpdate()
    {
        if (target != null)
            transform.position = new Vector3(target.position.x, fixedY, target.position.z);

        if (cam == null || minimapRenderRate <= 0f)
            return;

        // Only let the camera render a limited number of times per second.
        // The RenderTexture keeps the last image in between, so the minimap still looks the same.
        renderTimer -= Time.unscaledDeltaTime;
        bool renderThisFrame = renderTimer <= 0f;
        if (renderThisFrame)
            renderTimer += 1f / minimapRenderRate;
        if (renderTimer < 0f)
            renderTimer = 0f;

        if (cam.enabled != renderThisFrame)
            cam.enabled = renderThisFrame;
    }

    void OnDisable()
    {
        if (cam != null)
            cam.enabled = true;
    }
}
