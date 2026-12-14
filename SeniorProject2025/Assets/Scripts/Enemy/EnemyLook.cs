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
        int seed = Mathf.RoundToInt(p.x * 3f) * 73856093 ^ Mathf.RoundToInt(p.z * 3f) * 19349663 ^ StableHash(name);
        // Two people starting on the same spot (a respawn point, a route's start) got the same seed and
        // walked around in the same clothes side by side: each later one on that spot rolls differently
        seedUses.TryGetValue(seed, out int uses);
        seedUses[seed] = uses + 1;
        seed ^= uses * unchecked((int)2654435761u);
        var rng = new System.Random(seed);
        // Any colour, not a short list, so no two in a crew match
        Color shirt = Color.HSVToRGB((float)rng.NextDouble(), 0.35f + 0.5f * (float)rng.NextDouble(), 0.3f + 0.6f * (float)rng.NextDouble());
        Color pants = Color.HSVToRGB((float)rng.NextDouble(), 0.15f + 0.4f * (float)rng.NextDouble(), 0.12f + 0.45f * (float)rng.NextDouble());
        // Orcs get their own shade of green too (they were all the one grey-green)
        Color orcSkin = Color.HSVToRGB(0.2f + 0.16f * (float)rng.NextDouble(), 0.22f + 0.38f * (float)rng.NextDouble(), 0.42f + 0.3f * (float)rng.NextDouble());
        // The melee elves (assault, vandalism) get their own skin tone, light to dark
        Color skinTone = Color.HSVToRGB(0.045f + 0.05f * (float)rng.NextDouble(), 0.3f + 0.3f * (float)rng.NextDouble(), 0.35f + 0.62f * (float)rng.NextDouble());
        Animator rig = GetComponentInChildren<Animator>(true);
        bool atmElf = rig != null && rig.name.StartsWith("ElfVandalism"); // this model has its own eyes

        foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!r.gameObject.activeInHierarchy || r.sharedMesh == null)
                continue;
            Material[] mats = r.materials; // our own copies
            // The ranged orcs placed in the city have their skin slot (0) swapped for a plain colour (Red), so it
            // wasn't seen as skin and took the shirt colour: on this model slot 0 is always the skin
            bool ogre = r.sharedMesh.name.Contains("Ogre6");
            if (ogre && mats.Length > 0 && mats[0] != null)
                Tint(mats[0], orcSkin);
            foreach (Material m in mats)
                if (m != null && IsSkin(m) && m.name.StartsWith("MorganOrcs"))
                    Tint(m, orcSkin);
                else if (m != null && addEyes && m.name.StartsWith("SkinTone"))
                    Tint(m, skinTone);
            ownMaterials.AddRange(mats);
            if (atmElf)
            {
                // This elf's outfit is one part (polySurface28) the splitter can't cut, so it takes the shirt
                // colour whole and the boots a dark pants shade. Its head parts (hair, eyes) keep theirs
                if (mats.Length > 0 && mats[0] != null)
                {
                    if (r.name.StartsWith("polySurface28")) Tint(mats[0], shirt);
                    else if (r.name.StartsWith("SexyBoot")) Tint(mats[0], pants * 0.6f);
                }
                continue;
            }
            BareArms(r);
            Mesh source = r.sharedMesh;
            if (splits.TryGetValue(source, out Layout layout))
            {
                // Same model as one already done: share its split mesh (city people come by the
                // dozen, and each used to make its own copy of the mesh)
                if (layout == null)
                    continue;
                var list = new Material[layout.slots.Length];
                for (int s = 0; s < list.Length; s++)
                {
                    Material m = mats[Mathf.Min(layout.slots[s], mats.Length - 1)];
                    if (layout.roles[s] == 0 || (ogre && layout.slots[s] == 0)) { list[s] = m; continue; }
                    if (!layout.copied[s]) { Tint(m, layout.roles[s] == 1 ? shirt : pants); list[s] = m; continue; }
                    Material made = new Material(m) { name = m.name + (layout.roles[s] == 1 ? " (shirt)" : " (pants)") };
                    Tint(made, layout.roles[s] == 1 ? shirt : pants);
                    ownMaterials.Add(made);
                    list[s] = made;
                }
                if (layout.mesh != null) r.sharedMesh = layout.mesh;
                r.sharedMaterials = list;
                continue;
            }
            ClothesSplitter.Result found = ClothesSplitter.Split(r, mats, i => mats[i] == null || IsSkin(mats[i]) || (ogre && i == 0), null, transform);
            splits[source] = Remember(found, mats, r.sharedMaterials, r.sharedMesh != source ? r.sharedMesh : null);
            if (found == null)
                continue;
            foreach (Material m in found.shirts) Tint(m, shirt);
            foreach (Material m in found.pants) Tint(m, pants);
            ownMaterials.AddRange(found.made);
        }

        if (addEyes && !atmElf)
            StartCoroutine(AddEyesSoon());
    }

    // The ranged orc's model (Ogre6) has its whole upper arms in the shirt material, so once shirts got a
    // colour its arms came out in the shirt colour, down to the elbow. Move the arm triangles over to the
    // skin material (slot 0), leaving the shoulders as short sleeves. Done once per mesh and shared.
    private static readonly Dictionary<Mesh, Mesh> bareArms = new Dictionary<Mesh, Mesh>();

    private static void BareArms(SkinnedMeshRenderer r)
    {
        Mesh mesh = r.sharedMesh;
        if (mesh == null || !mesh.name.Contains("Ogre6") || mesh.subMeshCount < 2 || !mesh.isReadable)
            return;
        if (!bareArms.TryGetValue(mesh, out Mesh done))
        {
            done = null;
            Transform[] bones = r.bones;
            BoneWeight[] weights = mesh.boneWeights;
            if (bones != null && bones.Length > 0 && weights.Length == mesh.vertexCount)
            {
                bool Arm(int v)
                {
                    int b = weights[v].boneIndex0;
                    if (b < 0 || b >= bones.Length || bones[b] == null) return false;
                    string n = bones[b].name;
                    return n.Contains("Arm") || n.Contains("Hand");
                }
                int[] skin = mesh.GetTriangles(0), shirt = mesh.GetTriangles(1);
                var keep = new List<int>(shirt.Length);
                var moved = new List<int>(skin);
                for (int i = 0; i + 2 < shirt.Length; i += 3)
                {
                    bool arm = Arm(shirt[i]) && Arm(shirt[i + 1]) && Arm(shirt[i + 2]);
                    (arm ? moved : keep).AddRange(new[] { shirt[i], shirt[i + 1], shirt[i + 2] });
                }
                if (moved.Count > skin.Length)
                {
                    done = Instantiate(mesh);
                    done.name = mesh.name + " (bare arms)";
                    done.SetTriangles(moved, 0);
                    done.SetTriangles(keep, 1);
                }
            }
            bareArms[mesh] = done;
        }
        if (done != null)
            r.sharedMesh = done;
    }

    private static readonly System.Collections.Generic.Dictionary<int, int> seedUses = new System.Collections.Generic.Dictionary<int, int>();

    // The same on every machine (string.GetHashCode isn't guaranteed to be)
    private static int StableHash(string s)
    {
        unchecked
        {
            int h = 23;
            foreach (char c in s) h = h * 31 + c;
            return h;
        }
    }

    // How a model was split, to do the next one of it the same way
    private class Layout
    {
        public Mesh mesh;      // the split mesh (shared), or null if the original was kept
        public int[] slots;    // each final material slot: which original slot it comes from
        public int[] roles;    // 0 kept as is, 1 shirt, 2 pants
        public bool[] copied;  // a new material (a part cut out), or the original slot recoloured
    }

    private static readonly Dictionary<Mesh, Layout> splits = new Dictionary<Mesh, Layout>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSplits() { splits.Clear(); seedUses.Clear(); bareArms.Clear(); }

    private static Layout Remember(ClothesSplitter.Result found, Material[] mats, Material[] final, Mesh mesh)
    {
        if (found == null)
            return null;
        var l = new Layout { mesh = mesh, slots = new int[final.Length], roles = new int[final.Length], copied = new bool[final.Length] };
        for (int s = 0; s < final.Length; s++)
        {
            Material m = final[s];
            int src = System.Array.IndexOf(mats, m);
            bool made = src < 0;
            if (made && m != null)
                for (int i = 0; i < mats.Length && src < 0; i++)
                    if (mats[i] != null && m.name.StartsWith(mats[i].name)) src = i;
            l.slots[s] = Mathf.Max(0, src);
            l.roles[s] = found.shirts.Contains(m) ? 1 : found.pants.Contains(m) ? 2 : 0;
            l.copied[s] = made;
        }
        return l;
    }

    // Skin (and the boots that share the body's material) keeps its colour
    private static bool IsSkin(Material m) => ClothesSplitter.IsSkin(m);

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
        var tris = new List<int>();
        foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh mesh = r.sharedMesh;
            if (mesh == null || !mesh.isReadable)
                continue;
            // Skinned by hand from the bones: BakeMesh put these models (scaled rigs under scaled
            // parents) metres away from where they stand, so the eyes never found the face
            Transform[] bones = r.bones;
            Matrix4x4[] binds = mesh.bindposes;
            var skin = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
                skin[b] = bones[b] != null && b < binds.Length ? bones[b].localToWorldMatrix * binds[b] : r.localToWorldMatrix;
            Vector3[] verts = mesh.vertices;
            BoneWeight[] weights = mesh.boneWeights;
            int first = points.Count;
            for (int v = 0; v < verts.Length; v++)
            {
                if (v >= weights.Length || bones.Length == 0)
                {
                    points.Add(r.localToWorldMatrix.MultiplyPoint3x4(verts[v]));
                    continue;
                }
                BoneWeight w = weights[v];
                Vector3 p = Vector3.zero;
                float sum = 0f;
                if (w.weight0 > 0f && w.boneIndex0 < skin.Length) { p += skin[w.boneIndex0].MultiplyPoint3x4(verts[v]) * w.weight0; sum += w.weight0; }
                if (w.weight1 > 0f && w.boneIndex1 < skin.Length) { p += skin[w.boneIndex1].MultiplyPoint3x4(verts[v]) * w.weight1; sum += w.weight1; }
                if (w.weight2 > 0f && w.boneIndex2 < skin.Length) { p += skin[w.boneIndex2].MultiplyPoint3x4(verts[v]) * w.weight2; sum += w.weight2; }
                if (w.weight3 > 0f && w.boneIndex3 < skin.Length) { p += skin[w.boneIndex3].MultiplyPoint3x4(verts[v]) * w.weight3; sum += w.weight3; }
                points.Add(sum > 0.0001f ? p / sum : r.localToWorldMatrix.MultiplyPoint3x4(verts[v]));
            }
            foreach (int i in mesh.triangles)
                tris.Add(first + i);
        }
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
            return;
        }

        float eyeH = headH + 0.45f * size;
        float apart = 0.14f * size, radius = 0.06f * size;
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
            // The front of the face at this eye: a ray from in front of the face back towards the head
            // finds the first surface it meets (the low-poly faces have too few corners near an eye
            // to find the face from its corners, which left the assault elves without eyes)
            Vector3 centre = head.position + right * (side * apart);
            float reach = 8f * size;
            Vector3 origin = centre + up * (eyeH - headH) + fwd * reach;
            float hit = float.MaxValue;
            for (int t = 0; t + 2 < tris.Count; t += 3)
                if (Ray(origin, -fwd, points[tris[t]], points[tris[t + 1]], points[tris[t + 2]], out float d) && d < hit)
                    hit = d;
            float best = reach - hit; // how far in front of the head the face is
            if (hit == float.MaxValue || best <= 0f)
            {
                continue;
            }
            Vector3 at = centre + up * (eyeH - headH) + fwd * (best - radius * 0.35f);

            GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye.name = side < 0 ? "EyeLeft" : "EyeRight";
            if (Application.isPlaying) Destroy(eye.GetComponent<Collider>()); else DestroyImmediate(eye.GetComponent<Collider>());
            eye.transform.SetPositionAndRotation(at, Quaternion.LookRotation(fwd, up));
            eye.transform.localScale = new Vector3(radius * 2f, radius * 2.3f, radius);
            eye.transform.SetParent(head, true);
            eye.layer = head.gameObject.layer;
            Renderer er = eye.GetComponent<Renderer>();
            if (eyeMaterial != null) er.sharedMaterial = eyeMaterial;
            er.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // Where a ray meets a triangle (either side), as a distance along the ray
    private static bool Ray(Vector3 o, Vector3 dir, Vector3 a, Vector3 b, Vector3 c, out float dist)
    {
        dist = 0f;
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(dir, e2);
        float det = Vector3.Dot(e1, p);
        if (Mathf.Abs(det) < 1e-9f) return false;
        float inv = 1f / det;
        Vector3 s = o - a;
        float u = Vector3.Dot(s, p) * inv;
        if (u < 0f || u > 1f) return false;
        Vector3 q = Vector3.Cross(s, e1);
        float v = Vector3.Dot(dir, q) * inv;
        if (v < 0f || u + v > 1f) return false;
        dist = Vector3.Dot(e2, q) * inv;
        return dist > 0f;
    }
}
