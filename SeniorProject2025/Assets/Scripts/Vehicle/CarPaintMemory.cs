using System.Collections.Generic;
using UnityEngine;

/// <summary>Remembers which material slots on a car are its body paint, and the factory material.</summary>
public class CarPaintMemory : MonoBehaviour
{
    public Material bodyMaterial;
    private readonly List<(Renderer renderer, int slot)> slots = new List<(Renderer, int)>();
    private Material ownedMaterial;

    public void Remember(GameObject car)
    {
        // Add up how much of the car each material covers (triangle indices per sub-mesh)
        var coverage = new Dictionary<Material, long>();
        foreach (MeshRenderer r in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (IsWheel(r.transform, car.transform))
                continue; // dense tyre meshes would outweigh the body
            MeshFilter filter = r.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            Material[] mats = r.sharedMaterials;
            if (mesh == null)
                continue;
            for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
            {
                Material m = mats[i];
                if (m == null || IsGlassOrLight(m))
                    continue;
                coverage.TryGetValue(m, out long count);
                coverage[m] = count + mesh.GetSubMesh(i).indexCount;
            }
        }

        long best = 0;
        foreach (var pair in coverage)
            if (pair.Value > best) { best = pair.Value; bodyMaterial = pair.Key; }
        if (bodyMaterial == null)
            return;

        foreach (MeshRenderer r in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (IsWheel(r.transform, car.transform))
                continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] == bodyMaterial)
                    slots.Add((r, i));
        }
    }

    public void SetBody(Material material)
    {
        if (ownedMaterial != null && ownedMaterial != material)
            Destroy(ownedMaterial);
        // Solid paints are made for this car; wraps and the factory paint are shared assets
        ownedMaterial = material != bodyMaterial && material.name.StartsWith("CarPaint ") ? material : null;

        foreach (var (renderer, slot) in slots)
        {
            if (renderer == null)
                continue;
            Material[] mats = renderer.sharedMaterials;
            if (slot < mats.Length)
            {
                mats[slot] = material;
                renderer.sharedMaterials = mats;
            }
        }
    }

    // Wheels are separate objects ("Tube001" on the Law Cruiser, "Wheel_FL"...): never paint them
    private static bool IsWheel(Transform t, Transform car)
    {
        for (; t != null && t != car; t = t.parent)
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("tube") || n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre"))
                return true;
        }
        return false;
    }

    private static bool IsGlassOrLight(Material m)
    {
        string n = m.name.ToLowerInvariant();
        if (n.Contains("glass") || n.Contains("window") || n.Contains("light") || n.Contains("tire")
            || n.Contains("tyre") || n.Contains("wheel") || n.Contains("rubber") || n.Contains("chrome"))
            return true;
        // The shared accent colours (tail lights, neon trim): the Morgane GT3 has more red triangles
        // than body ones, so paint went on its lights instead of the body
        if (n == "red" || n.StartsWith("neon"))
            return true;
        // Transparent materials are glass
        return m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f;
    }

    void OnDestroy()
    {
        if (ownedMaterial != null)
            Destroy(ownedMaterial);
    }
}
