using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Crime enemies get a random shirt and pants colour each, so a
/// crew doesn't look like clones. The colours are picked from where the enemy stands, so every
/// player in co-op sees the same ones. The shirt and pants are found from the skeleton, the same way
/// as the playable races' clothes (<see cref="ClothesSplitter"/>; needs Read/Write on the model).
///
/// The melee elf model (assault and vandalism) was exported without its eyes, so it gets a pair.
/// </summary>
public class EnemyLook : MonoBehaviour
{
    private readonly List<Material> ownMaterials = new List<Material>();
    private readonly List<Mesh> ownMeshes = new List<Mesh>();
    private bool addEyes;

    /// <summary>Call from the enemy's Start. eyes: give it eyes if the model has none.</summary>
    public static void Apply(GameObject enemy, bool eyes = false)
    {
        if (enemy == null || enemy.GetComponent<EnemyLook>() != null)
            return;
        EnemyLook look = enemy.AddComponent<EnemyLook>();
        look.addEyes = eyes;
    }

    private void Start()
    {
        Vector3 p = transform.position;
        int seed = Mathf.RoundToInt(p.x * 3f) * 73856093 ^ Mathf.RoundToInt(p.z * 3f) * 19349663 ^ name.Length;
        var rng = new System.Random(seed);
        // Any colour, not a short list, so no two in a crew match
        Color shirt = Color.HSVToRGB((float)rng.NextDouble(), 0.35f + 0.5f * (float)rng.NextDouble(), 0.3f + 0.6f * (float)rng.NextDouble());
        Color pants = Color.HSVToRGB((float)rng.NextDouble(), 0.15f + 0.4f * (float)rng.NextDouble(), 0.12f + 0.45f * (float)rng.NextDouble());

        foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!r.gameObject.activeInHierarchy || r.sharedMesh == null)
                continue;
            Material[] mats = r.materials; // our own copies
            ownMaterials.AddRange(mats);
            ClothesSplitter.Result found = ClothesSplitter.Split(r, mats, i => mats[i] == null || IsSkin(mats[i]), null, transform);
            if (found == null)
                continue;
            foreach (Material m in found.shirts) Tint(m, shirt);
            foreach (Material m in found.pants) Tint(m, pants);
            ownMaterials.AddRange(found.made);
            if (found.mesh != null) ownMeshes.Add(found.mesh);
        }

        if (addEyes)
            StartCoroutine(AddEyesSoon());
    }

    // Skin (and the boots that share the body's material) keeps its colour
    private static bool IsSkin(Material m)
    {
        string n = m.name;
        if (n.Contains("MorganOrcs"))
            return n.Contains("lambert5");
        return n.Contains("HumanBody") || n.Contains("SexyBoot_standardSurface") || n.Contains("SkinTone");
    }

    private static Shader lit;

    private static void Tint(Material m, Color c)
    {
        // Some outfits use an effect shader (the ranged orcs' galaxy shirts) that has no colour to
        // set, so every one of them looked the same: make those plain lit cloth
        if (!m.HasProperty("_BaseColor") && !m.HasProperty("_Color"))
        {
            if (lit == null) lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null) m.shader = lit;
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    private void OnDestroy()
    {
        foreach (Material m in ownMaterials) if (m != null) Destroy(m);
        foreach (Mesh m in ownMeshes) if (m != null) Destroy(m);
    }

    // ---------------------------------------------------------------- Eyes

    private static Material eyeMaterial;

    private System.Collections.IEnumerator AddEyesSoon()
    {
        yield return null; // posed by the animator first
        AddEyes();
    }

    // Two dark eyes on the front of the face, found from the model itself: halfway up the head,
    // as far forward as the face goes there, and stuck to the head bone so they move with it
    private void AddEyes()
    {
        Transform head = null;
        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
            head = anim.GetBoneTransform(HumanBodyBones.Head);
        if (head == null)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if ((t.name == "Head" || t.name.EndsWith("_Head") || t.name.EndsWith(":Head")) && !t.name.Contains("Ctrl")) { head = t; break; }
        if (head == null)
            return;

        Vector3 up = transform.up, fwd = transform.forward, right = transform.right;
        var points = new List<Vector3>();
        var baked = new Mesh();
        foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (r.sharedMesh == null || !r.sharedMesh.isReadable)
                continue;
            r.BakeMesh(baked, true);
            Matrix4x4 toWorld = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
            foreach (Vector3 v in baked.vertices)
                points.Add(toWorld.MultiplyPoint3x4(v));
        }
        Destroy(baked);
        if (points.Count == 0)
            return;

        // Head size from the height of the head bone above the feet, not from the top of the mesh:
        // an elf's tall ears (or hair) reach well above the head and put the eyes too high and too
        // far apart to land on the face, so the assault elves ended up with none
        float headH = Vector3.Dot(head.position, up), foot = float.MaxValue;
        foreach (Vector3 v in points)
            foot = Mathf.Min(foot, Vector3.Dot(v, up));
        float size = 0.094f * (headH - foot);
        if (size <= 0.01f)
        {
            Debug.Log("[EnemyLook] no eyes for " + name + ": head size " + size);
            return;
        }

        float eyeH = headH + 0.45f * size;
        float apart = 0.14f * size, band = 0.07f * size, radius = 0.06f * size;
        if (eyeMaterial == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            eyeMaterial = lit != null ? new Material(lit) : null;
            if (eyeMaterial != null)
            {
                Tint(eyeMaterial, new Color(0.04f, 0.04f, 0.05f));
                if (eyeMaterial.HasProperty("_Smoothness")) eyeMaterial.SetFloat("_Smoothness", 0.9f);
            }
        }

        for (int side = -1; side <= 1; side += 2)
        {
            // The front of the face at this eye: the furthest-forward point near it
            Vector3 centre = head.position + right * (side * apart);
            float best = float.MinValue;
            foreach (Vector3 v in points)
            {
                Vector3 d = v - head.position;
                if (Mathf.Abs(Vector3.Dot(d, right) - side * apart) > band || Mathf.Abs(Vector3.Dot(v, up) - eyeH) > band)
                    continue;
                best = Mathf.Max(best, Vector3.Dot(d, fwd));
            }
            if (best <= 0f)
            {
                Debug.Log("[EnemyLook] no face found in front of " + name + "'s head");
                continue; // no face found in front of the head
            }
            Vector3 at = centre + up * (eyeH - headH) + fwd * (best - radius * 0.35f);

            GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye.name = side < 0 ? "EyeLeft" : "EyeRight";
            Destroy(eye.GetComponent<Collider>());
            eye.transform.SetPositionAndRotation(at, Quaternion.LookRotation(fwd, up));
            eye.transform.localScale = new Vector3(radius * 2f, radius * 2.3f, radius);
            eye.transform.SetParent(head, true);
            eye.layer = head.gameObject.layer;
            Renderer er = eye.GetComponent<Renderer>();
            if (eyeMaterial != null) er.sharedMaterial = eyeMaterial;
            er.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
