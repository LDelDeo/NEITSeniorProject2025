using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Finds a character's shirt and pants, so they can be coloured separately, for any model with a
/// humanoid skeleton (the human officer and the race models).
///
/// Heights come from the skeleton (feet, hips, neck), not from guesses about the whole model. Each
/// clothing material is split into its pieces (groups of triangles with a gap between them, e.g.
/// the officer's shirt and his shoes share one material). A piece is the shirt if it sits between
/// the waist and the neck, the pants between the ankles and the waist, and is left alone at the head
/// or the feet. A piece that runs from the chest down the legs (the elf's one-piece outfit) is cut at
/// the waist. Pieces that need it get their own part of a copy of the mesh, with their own material.
/// Needs Read/Write on the model.
/// </summary>
public static class ClothesSplitter
{
    public class Result
    {
        public readonly List<Material> shirts = new List<Material>();
        public readonly List<Material> pants = new List<Material>();
        public Mesh mesh;                                              // the copy, if one was made
        public readonly List<Material> made = new List<Material>();   // new materials, to destroy later
    }

    private static readonly System.Text.RegularExpressions.Regex ElfSkin =
        new System.Text.RegularExpressions.Regex(@"elves( \d+)?_lambert2", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Whether a material is a character's skin, which keeps its own colour (never the shirt's).
    /// Orcs: the green "lambert5". Goblins: "GoblinGreen". Elves: "elves_lambert2" (their whole body
    /// under the clothes, arms included, so missing it painted the arms the shirt colour). Humans:
    /// "HumanBody" / "SkinTone", and the boots that share the body's material.
    /// </summary>
    public static bool IsSkin(Material m)
    {
        if (m == null)
            return false;
        string n = m.name;
        if (n.Contains("MorganOrcs"))
            return n.Contains("lambert5");
        return n.Contains("HumanBody") || n.Contains("SexyBoot_standardSurface") || n.Contains("SkinTone")
            || n.Contains("GoblinGreen") || ElfSkin.IsMatch(n);
    }

    /// <param name="materials">The renderer's own material copies (from renderer.materials).</param>
    /// <param name="leaveAlone">Parts that are never clothes (the skin).</param>
    /// <param name="skeleton">The whole model: where to find the hips, neck and feet when this part
    /// isn't skinned to all of them (the elf's pants, jacket and head are separate parts, and each
    /// only keeps the bones that move it).</param>
    /// <param name="feetArePants">Shoes take the pants colour (the human officer's boots).</param>
    public static Result Split(SkinnedMeshRenderer r, Material[] materials, Func<int, bool> leaveAlone, StringBuilder log,
        Transform skeleton = null, bool feetArePants = false)
    {
        Mesh mesh = r != null ? r.sharedMesh : null;
        if (mesh == null || !mesh.isReadable)
            return null;
        bool own = Bone(r, mesh, "Hips", out Vector3 hips) && Bone(r, mesh, "Neck", out _)
            && (Bone(r, mesh, "LeftFoot", out _) || Bone(r, mesh, "RightFoot", out _));
        Vector3 neck, foot;
        if (own)
        {
            Bone(r, mesh, "Neck", out neck);
            if (!Bone(r, mesh, "LeftFoot", out foot)) Bone(r, mesh, "RightFoot", out foot);
        }
        else if (!FromSkeleton(r, mesh, skeleton, out hips, out neck, out foot))
            return null;

        Vector3 up = (neck - hips).normalized;
        float neckH = Vector3.Dot(neck, up), hipsH = Vector3.Dot(hips, up), footH = Vector3.Dot(foot, up);
        float tall = Mathf.Max(0.0001f, neckH - footH);
        float waist = hipsH + 0.1f * (neckH - hipsH);
        float ankle = footH + 0.05f * tall;
        float gap = 0.06f * tall;

        Vector3[] verts = mesh.vertices;
        var h = new float[verts.Length];
        for (int v = 0; v < verts.Length; v++)
            h[v] = Vector3.Dot(verts[v], up);

        var result = new Result();
        var list = new List<Material>(materials);
        int parts = Mathf.Min(materials.Length, mesh.subMeshCount);
        Mesh copy = null;

        for (int i = 0; i < parts; i++)
        {
            Material m = materials[i];
            if (m == null || leaveAlone(i))
                continue;
            int[] tris = mesh.GetTriangles(i);
            int count = tris.Length / 3;
            if (count == 0)
                continue;
            if (!own && Span(tris, h) < 0.1f * tall)
            {
                // A thin band on a separate part (wristbands, a badge): not the shirt or pants
                log?.Append("\n  ").Append(r.name).Append(" / ").Append(m.name).Append(": left alone (small part)");
                continue;
            }

            // Triangles from bottom to top, then into pieces wherever there's a gap
            var order = new int[count];
            var centre = new float[count];
            for (int k = 0; k < count; k++)
            {
                order[k] = k;
                centre[k] = (h[tris[3 * k]] + h[tris[3 * k + 1]] + h[tris[3 * k + 2]]) / 3f;
            }
            Array.Sort(order, (a, b) => centre[a].CompareTo(centre[b]));

            var tops = new List<int>();
            var bottoms = new List<int>();
            var rest = new List<int>();
            int start = 0;
            for (int k = 1; k <= count; k++)
            {
                if (k < count && centre[order[k]] - centre[order[k - 1]] < gap)
                    continue;
                Piece(order, start, k, centre, tris, waist, ankle, neckH, feetArePants, tops, bottoms, rest);
                start = k;
            }

            log?.Append("\n  ").Append(r.name).Append(" / ").Append(m.name).Append(": ")
                .Append(tops.Count / 3).Append(" shirt, ").Append(bottoms.Count / 3).Append(" pants, ")
                .Append(rest.Count / 3).Append(" left alone (triangles)");

            if (tops.Count == 0 && bottoms.Count == 0)
                continue;
            // All of it is one thing: colour the part as it is
            if (rest.Count == 0 && (tops.Count == 0 || bottoms.Count == 0))
            {
                (tops.Count > 0 ? result.shirts : result.pants).Add(m);
                continue;
            }

            // Otherwise the shirt and pants get parts of their own; the rest keeps the original look
            if (copy == null)
            {
                copy = UnityEngine.Object.Instantiate(mesh);
                copy.name = mesh.name + " (clothes)";
            }
            copy.SetTriangles(rest, i);
            if (tops.Count > 0)
                AddPart(copy, list, tops, m, " (shirt)", result.shirts, result.made);
            if (bottoms.Count > 0)
                AddPart(copy, list, bottoms, m, " (pants)", result.pants, result.made);
        }

        if (copy != null)
        {
            // Extra materials past the original parts would draw the last part again on top
            while (list.Count > copy.subMeshCount)
                list.RemoveAt(parts);
            r.sharedMesh = copy;
            r.sharedMaterials = list.ToArray();
            result.mesh = copy;
        }
        return result;
    }

    // One piece of a clothing material: all shirt, all pants, all left alone, or cut at the waist
    private static void Piece(int[] order, int from, int to, float[] centre, int[] tris, float waist, float ankle, float neck,
        bool feetArePants, List<int> tops, List<int> bottoms, List<int> rest)
    {
        int above = 0, below = 0, feet = 0, n = to - from;
        for (int k = from; k < to; k++)
        {
            float c = centre[order[k]];
            if (c >= waist && c < neck) above++;
            else if (c >= ankle && c < waist) below++;
            else if (c < ankle) feet++;
        }
        bool cut = above >= 0.2f * n && below >= 0.2f * n;
        List<int> whole = above >= below && above > 0.3f * n ? tops : below > 0.3f * n ? bottoms : rest;
        if (feetArePants && whole == rest && feet + below > 0.5f * n)
            whole = bottoms; // shoes
        for (int k = from; k < to; k++)
        {
            int t = order[k];
            List<int> into = whole;
            if (cut)
            {
                float c = centre[t];
                into = c >= neck ? rest : c < ankle ? (feetArePants ? bottoms : rest) : c >= waist ? tops : bottoms;
            }
            into.Add(tris[3 * t]); into.Add(tris[3 * t + 1]); into.Add(tris[3 * t + 2]);
        }
    }

    private static void AddPart(Mesh copy, List<Material> list, List<int> tris, Material from, string suffix,
        List<Material> into, List<Material> made)
    {
        var mat = new Material(from) { name = from.name + suffix };
        copy.subMeshCount++;
        copy.SetTriangles(tris, copy.subMeshCount - 1);
        list.Add(mat);
        into.Add(mat);
        made.Add(mat);
    }

    private static float Span(int[] tris, float[] h)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (int v in tris) { lo = Mathf.Min(lo, h[v]); hi = Mathf.Max(hi, h[v]); }
        return hi - lo;
    }

    // Hips, neck and a foot from the model's skeleton, moved into this part's mesh space through one
    // of the part's own bones (mesh space -> that bone's bind pose -> where the bone is now)
    private static bool FromSkeleton(SkinnedMeshRenderer r, Mesh mesh, Transform skeleton,
        out Vector3 hips, out Vector3 neck, out Vector3 foot)
    {
        hips = neck = foot = Vector3.zero;
        if (skeleton == null)
            return false;
        Transform h = Find(skeleton, "Hips"), n = Find(skeleton, "Neck"), f = Find(skeleton, "LeftFoot") ?? Find(skeleton, "RightFoot");
        if (h == null || n == null || f == null)
            return false;
        Matrix4x4 meshToWorld = r.localToWorldMatrix;
        Transform[] bones = r.bones;
        Matrix4x4[] binds = mesh.bindposes;
        for (int i = 0; i < bones.Length && i < binds.Length; i++)
            if (bones[i] != null)
            {
                meshToWorld = bones[i].localToWorldMatrix * binds[i];
                break;
            }
        Matrix4x4 toMesh = meshToWorld.inverse;
        hips = toMesh.MultiplyPoint3x4(h.position);
        neck = toMesh.MultiplyPoint3x4(n.position);
        foot = toMesh.MultiplyPoint3x4(f.position);
        return true;
    }

    private static Transform Find(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n == name || n.EndsWith(":" + name) || n.EndsWith("_" + name))
                return t;
        }
        return null;
    }

    // A bone's position in the mesh's own space, from the bind pose
    private static bool Bone(SkinnedMeshRenderer r, Mesh mesh, string name, out Vector3 position)
    {
        Transform[] bones = r.bones;
        Matrix4x4[] binds = mesh.bindposes;
        for (int i = 0; i < bones.Length && i < binds.Length; i++)
        {
            if (bones[i] == null) continue;
            string n = bones[i].name;
            if (n == name || n.EndsWith(":" + name) || n.EndsWith("_" + name))
            {
                position = binds[i].inverse.GetColumn(3);
                return true;
            }
        }
        position = Vector3.zero;
        return false;
    }
}
