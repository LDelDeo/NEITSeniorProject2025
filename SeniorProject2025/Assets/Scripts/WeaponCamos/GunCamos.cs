using UnityEngine;

public class GunCamos : MonoBehaviour
{
    [Header("Gun Camo Materials (Match by Name)")]
    public Material[] camoMaterials;

    [Header("Muzzle Flash Materials (Match by Name)")]
    public Material[] muzzleFlashMaterials;

    [Header("Muzzle Flash Default Material")]
    public Material defaultMuzzleFlashMaterial;

    [Header("Gun Mesh Renderers")]
    public MeshRenderer[] meshRenderers;

    [Header("Muzzle Flash Renderer")]
    public ParticleSystemRenderer muzzleFlashRenderer;

    /// <summary>The gun's own material before any camo (teammates' guns use it when they have no camo).</summary>
    public Material DefaultMaterial { get; private set; }

    private void Start()
    {
        CaptureDefault();
        Apply();
    }

    public void CaptureDefault()
    {
        if (DefaultMaterial != null)
            return;
        foreach (var r in meshRenderers)
            if (r != null && r.sharedMaterial != null)
            {
                DefaultMaterial = r.sharedMaterial;
                return;
            }
    }

    /// <summary>Puts the selected camo on the gun (again after the camo shop, online).</summary>
    public void Apply()
    {
        string selectedCamoName = GameSave.GetString("SelectedCamo", "");

        Material selectedGunMaterial = FindMaterialByName(camoMaterials, selectedCamoName);
        bool applyGunCamo = selectedGunMaterial != null;

        Material selectedMuzzleFlashMaterial = FindMaterialByName(muzzleFlashMaterials, selectedCamoName);
        if (selectedMuzzleFlashMaterial == null)
        {
            selectedMuzzleFlashMaterial = defaultMuzzleFlashMaterial;
        }

        if (applyGunCamo)
        {
            foreach (var renderer in meshRenderers)
            {
                if (renderer != null)
                    renderer.material = selectedGunMaterial;
            }
        }

        if (muzzleFlashRenderer != null)
        {
            muzzleFlashRenderer.material = selectedMuzzleFlashMaterial;
        }

        // The baton has its own camo (bought separately in the camo shop)
        FPShooting shooting = LocalPlayer.Shooting;
        if (shooting != null && shooting.melee != null)
            BatonCamos.Apply(shooting.melee, BatonCamos.Selected);
    }

    public static Material FindMaterialByName(Material[] materials, string name)
    {
        foreach (var mat in materials)
        {
            if (mat != null && mat.name == name)
                return mat;
        }
        return null;
    }
}

