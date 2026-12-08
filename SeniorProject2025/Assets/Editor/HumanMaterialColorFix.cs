using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

/// <summary>
/// Fixes the white skin on the human models (NPCs and the co-op police officer).
///
/// The humans were made in Maya with "standardSurface" materials. Their real colour (skin tone,
/// grey uniform...) is stored in the Maya "baseColor" property. Unity's FBX import ignores that and
/// uses the generic "DiffuseColor", which Maya always writes as light grey (0.8), so skin and
/// clothes came out almost white.
///
/// This hooks the import of the human FBX files and uses the Maya baseColor instead. Maya stores
/// it in linear space, so it's converted to the sRGB value the material Inspector shows.
///
/// Only touches models under "Charecters/Humans" and the generated co-op copies in
/// "Assets/Multiplayer". To apply it to existing files, reimport them (the co-op setup tool does
/// this for you): right-click the Humans folder > Reimport.
/// </summary>
public class HumanMaterialColorFix : AssetPostprocessor
{
    // Bump this to force Unity to reimport the affected models after changing this script
    private const uint Version = 1;

    public override uint GetVersion() => Version;

    // Run after the render pipeline's own material setup so this colour wins
    public override int GetPostprocessOrder() => 100;

    private bool IsHumanModel
    {
        get
        {
            string path = assetPath.Replace('\\', '/');
            return path.Contains("/Charecters/Humans/") || path.StartsWith("Assets/Multiplayer/");
        }
    }

    void OnPreprocessMaterialDescription(MaterialDescription description, Material material, AnimationClip[] animations)
    {
        if (!IsHumanModel)
            return;

        if (!description.TryGetProperty("Maya|baseColor", out Vector4 baseColor))
            return;

        float weight = 1f;
        if (description.TryGetProperty("Maya|base", out float baseWeight))
            weight = baseWeight;

        // Maya colours are linear; material colours are stored as sRGB
        Color color = new Color(baseColor.x * weight, baseColor.y * weight, baseColor.z * weight, 1f).gamma;

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
    }
}
