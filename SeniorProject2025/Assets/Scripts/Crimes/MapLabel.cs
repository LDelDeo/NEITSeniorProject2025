using TMPro;
using UnityEngine;

/// <summary>
/// A text label on the minimap/big map in place of an icon, for crimes that don't have art yet
/// ("PURSUIT", "HEIST"). Sits on the same map-only layer as the other crimes' ! icons, lies flat
/// facing the map camera like them, and flashes red/blue the same way.
/// Swap in a real icon later by giving the crime a SpriteRenderer marker instead.
/// </summary>
public class MapLabel : MonoBehaviour
{
    private TextMeshPro text;
    private float t;
    private bool toBlue = true;
    private float speed = 1f;

    /// <param name="source">One of the other crimes' ! icons: gives the layer, size and flash speed.</param>
    public static MapLabel Create(Transform parent, string label, ColorLoop source, float sizeScale = 1f)
    {
        var go = new GameObject("MapLabel_" + label);
        go.layer = source != null ? source.gameObject.layer : parent.gameObject.layer;

        // The icon's size in the world, so the text reads at the same size on the map
        float iconSize = 6f;
        if (source != null)
        {
            SpriteRenderer sr = source.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null)
                iconSize = sr.sprite.bounds.size.x * source.transform.lossyScale.x;
        }
        iconSize *= sizeScale;

        float height = source != null ? source.transform.position.y : 40f;
        go.transform.position = new Vector3(parent.position.x, parent.position.y + Mathf.Max(height, 10f), parent.position.z);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.SetParent(parent, true);

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = MultiplayerUIStyle.Current.mainFont;
        if (font != null)
            tmp.font = font;
        tmp.text = label;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.fontSize = iconSize * 4.5f;
        tmp.rectTransform.sizeDelta = new Vector2(iconSize * 6f, iconSize * 1.5f);
        tmp.color = Color.red;
        tmp.outlineWidth = 0.25f;
        tmp.outlineColor = new Color32(0, 0, 0, 255);
        var shadowOff = tmp.GetComponent<Renderer>();
        if (shadowOff != null)
        {
            shadowOff.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shadowOff.receiveShadows = false;
        }

        MapLabel ml = go.AddComponent<MapLabel>();
        ml.text = tmp;
        if (source != null)
            ml.speed = source.colorChangeSpeed;
        return ml;
    }

    void Update()
    {
        t = Mathf.Clamp01(t + (toBlue ? 1f : -1f) * speed * Time.deltaTime);
        if (t >= 1f) toBlue = false;
        else if (t <= 0f) toBlue = true;
        if (text != null)
            text.color = Color.Lerp(Color.red, Color.blue, t);
    }

    // Flat and facing north like the other map icons, whichever way the car or crime is turned
    void LateUpdate()
    {
        transform.rotation = Quaternion.Euler(90f, 0f, 0f);
    }
}
