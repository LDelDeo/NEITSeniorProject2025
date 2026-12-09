using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The baton has its own camo, bought separately from the pistol's in the camo shop (toggle at the
/// top). Same camo list as the pistol (<see cref="GunCamos.camoMaterials"/>); the first, free camo
/// ("Default") means the baton's own colours.
///
/// Saved as "SelectedBatonCamo" and "BatonCamo_Purchased_[name]" (the pistol keeps "SelectedCamo"
/// and "Camo_Purchased_[name]").
/// </summary>
public static class BatonCamos
{
    public const string SelectedKey = "SelectedBatonCamo";
    public const string PurchasedPrefix = "BatonCamo_Purchased_";
    public const string DefaultName = "Default";

    // Each baton part's own materials, kept before any camo goes on
    private static readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();

    public static string Selected => GameSave.GetString(SelectedKey, "");

    /// <summary>The baton part's own materials (the colours it has with no camo).</summary>
    public static Material[] Original(Renderer r)
    {
        if (!originals.TryGetValue(r, out Material[] mats))
        {
            mats = r.sharedMaterials;
            originals[r] = mats;
        }
        return mats;
    }

    /// <summary>Puts a camo (by name) on a baton, or its own colours for none/"Default".</summary>
    public static void Apply(GameObject baton, string camoName)
    {
        if (baton == null)
            return;
        Material camo = Find(camoName);
        foreach (MeshRenderer r in baton.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] own = Original(r);
            if (camo == null)
            {
                r.sharedMaterials = own;
                continue;
            }
            var mats = new Material[own.Length];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = camo;
            r.sharedMaterials = mats;
        }
    }

    /// <summary>The camo material by name, or null for none/"Default"/unknown.</summary>
    public static Material Find(string camoName)
    {
        if (string.IsNullOrEmpty(camoName) || camoName == DefaultName)
            return null;
        GunCamos camos = Object.FindFirstObjectByType<GunCamos>(FindObjectsInactive.Include);
        return camos != null ? GunCamos.FindMaterialByName(camos.camoMaterials, camoName) : null;
    }
}
