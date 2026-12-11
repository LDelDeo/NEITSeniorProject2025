using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Co-op character customiser (Phase 6): skin tone, shirt colour and pants colour for your officer,
/// picked on the co-op menu and seen by everyone. Saved with your settings (shared by single player
/// and co-op). Option 0 in each list is the officer's original look.
/// </summary>
public static class OfficerLook
{
    public static readonly Color[] Skins =
    {
        default, // original
        new Color(0.98f, 0.84f, 0.73f), new Color(0.91f, 0.72f, 0.58f), new Color(0.80f, 0.58f, 0.43f),
        new Color(0.64f, 0.44f, 0.31f), new Color(0.47f, 0.31f, 0.21f), new Color(0.32f, 0.21f, 0.14f),
    };

    public static readonly Color[] Shirts =
    {
        default, // original
        new Color(0.10f, 0.16f, 0.35f), new Color(0.25f, 0.45f, 0.85f), new Color(0.12f, 0.12f, 0.13f),
        new Color(0.92f, 0.92f, 0.90f), new Color(0.55f, 0.57f, 0.60f), new Color(0.65f, 0.12f, 0.12f),
        new Color(0.15f, 0.42f, 0.22f), new Color(0.55f, 0.45f, 0.30f), new Color(0.95f, 0.55f, 0.10f),
        new Color(0.45f, 0.25f, 0.60f),
        new Color(0.45f, 0.08f, 0.12f), new Color(0.10f, 0.50f, 0.52f), new Color(0.85f, 0.70f, 0.15f),
        new Color(0.95f, 0.55f, 0.70f), new Color(0.40f, 0.26f, 0.15f), new Color(0.55f, 0.80f, 0.20f),
        new Color(0.25f, 0.80f, 0.80f), new Color(0.72f, 0.62f, 0.88f), new Color(0.25f, 0.26f, 0.28f),
    };

    public static readonly Color[] Pants =
    {
        default, // original
        new Color(0.08f, 0.10f, 0.20f), new Color(0.12f, 0.12f, 0.13f), new Color(0.40f, 0.42f, 0.45f),
        new Color(0.55f, 0.45f, 0.30f), new Color(0.20f, 0.30f, 0.20f), new Color(0.20f, 0.30f, 0.55f),
        new Color(0.85f, 0.85f, 0.82f),
        new Color(0.35f, 0.22f, 0.13f), new Color(0.24f, 0.25f, 0.27f), new Color(0.45f, 0.60f, 0.80f),
        new Color(0.33f, 0.36f, 0.22f), new Color(0.40f, 0.10f, 0.12f), new Color(0.75f, 0.62f, 0.45f),
        new Color(0.60f, 0.12f, 0.12f), new Color(0.68f, 0.70f, 0.72f), new Color(0.85f, 0.78f, 0.62f),
    };

    // Names for the customiser list (same order as the colours above)
    public static readonly string[] SkinNames =
        { "Standard", "Fair", "Light", "Medium", "Tan", "Brown", "Dark" };
    public static readonly string[] ShirtNames =
        { "Standard", "Navy", "Sky Blue", "Black", "White", "Grey", "Red", "Forest Green", "Khaki", "Orange", "Purple",
          "Maroon", "Teal", "Mustard", "Pink", "Brown", "Lime", "Turquoise", "Lavender", "Charcoal" };
    public static readonly string[] PantsNames =
        { "Standard", "Navy", "Black", "Grey", "Khaki", "Olive", "Denim", "Off White",
          "Brown", "Charcoal", "Light Denim", "Army Green", "Maroon", "Tan", "Red", "Light Grey", "Sand" };

    public const string SkinKey = "LookSkin";
    public const string ShirtKey = "LookShirt";
    public const string PantsKey = "LookPants";

    public static int Skin
    {
        get => Mathf.Clamp(GameSave.GetInt(SkinKey, 0), 0, Races.Skins(Races.Current).Length - 1); // each race has its own tones
        set { GameSave.SetInt(SkinKey, value); GameSave.Save(); }
    }

    public static int Shirt
    {
        get => Mathf.Clamp(GameSave.GetInt(ShirtKey, 0), 0, Shirts.Length - 1);
        set { GameSave.SetInt(ShirtKey, value); GameSave.Save(); }
    }

    public static int PantsChoice
    {
        get => Mathf.Clamp(GameSave.GetInt(PantsKey, 0), 0, Pants.Length - 1);
        set { GameSave.SetInt(PantsKey, value); GameSave.Save(); }
    }

    /// <summary>Race and the three choices in one number, for the network.</summary>
    public static int Packed => Skin | (Shirt << 8) | (PantsChoice << 16) | ((int)Races.Current << 24);

    public static void Unpack(int packed, out int skin, out int shirt, out int pants) =>
        Unpack(packed, out skin, out shirt, out pants, out _);

    public static void Unpack(int packed, out int skin, out int shirt, out int pants, out Races.Race race)
    {
        race = (Races.Race)Mathf.Clamp((packed >> 24) & 0xFF, 0, Races.Names.Length - 1);
        skin = Mathf.Clamp(packed & 0xFF, 0, Races.Skins(race).Length - 1);
        shirt = Mathf.Clamp((packed >> 8) & 0xFF, 0, Shirts.Length - 1);
        pants = Mathf.Clamp((packed >> 16) & 0xFF, 0, Pants.Length - 1);
    }
}

/// <summary>
/// Puts a player's chosen look on their officer model. The uniform is one material on the model,
/// so the first time it's used the mesh is split at the waist into a shirt part and a pants part
/// (shared by all players). Needs Read/Write on OfficerBody.fbx (the co-op setup tool turns it on).
/// </summary>
public class OfficerLookApplier : MonoBehaviour
{
    private static readonly Dictionary<Mesh, Mesh> splitMeshes = new Dictionary<Mesh, Mesh>();

    private SkinnedMeshRenderer body;
    private int skinSlot = -1, shirtSlot = -1, pantsSlot = -1;
    private Color skinOriginal, shirtOriginal, pantsOriginal;
    private Material[] materials;
    private int applied = -1;

    public void Apply(int packed)
    {
        if (packed == applied)
            return;
        if (body == null && !SetUp())
            return;
        applied = packed;

        OfficerLook.Unpack(packed, out int skin, out int shirt, out int pants, out Races.Race race);

        // Elves, orcs and goblins: their own model over the officer, with their own skin tones
        RaceBody raceBody = GetComponent<RaceBody>();
        if (race != Races.Race.Human && raceBody == null)
            raceBody = gameObject.AddComponent<RaceBody>();
        if (raceBody != null)
            raceBody.Set(race, Races.Skins(race)[skin], skin == 0, shirt, pants);
        if (race != Races.Race.Human)
            return;

        SetColor(skinSlot, skin == 0 ? skinOriginal : OfficerLook.Skins[skin]);
        if (clothes != null)
        {
            // Found from the skeleton: every shirt piece and every pants piece
            foreach (var c in shirtParts) Paint(c.mat, shirt == 0 ? c.original : OfficerLook.Shirts[shirt]);
            foreach (var c in pantsParts) Paint(c.mat, pants == 0 ? c.original : OfficerLook.Pants[pants]);
            return;
        }
        SetColor(shirtSlot, shirt == 0 ? shirtOriginal : OfficerLook.Shirts[shirt]);
        SetColor(pantsSlot, pants == 0 ? pantsOriginal : OfficerLook.Pants[pants]);
    }

    private bool SetUp()
    {
        // The officer's body: the skinned mesh with the most material slots
        foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.sharedMesh != null && (body == null || r.sharedMaterials.Length > body.sharedMaterials.Length))
                body = r;
        if (body == null)
            return false;

        Material[] shared = body.sharedMaterials;
        for (int i = 0; i < shared.Length && i < body.sharedMesh.subMeshCount; i++)
        {
            string n = shared[i] != null ? shared[i].name : "";
            if (skinSlot < 0 && n.Contains("Skin")) skinSlot = i;
            else if (shirtSlot < 0 && (n.Contains("StimBlue") || n.Contains("standardSurface1"))) shirtSlot = i;
        }
        if (skinSlot < 0) skinSlot = 0;
        if (shirtSlot < 0) shirtSlot = Mathf.Min(1, body.sharedMesh.subMeshCount - 1);

        // The officer's shirt shares a material with his shoes, and his trousers are another
        // material: find them from the skeleton (needs Read/Write on OfficerBody.fbx)
        Material[] own = body.materials;
        int skinIndex = skinSlot;
        var found = loggedClothes ? null : new System.Text.StringBuilder();
        clothes = ClothesSplitter.Split(body, own, i => i == skinIndex, found, transform, feetArePants: true);
        if (found != null)
        {
            loggedClothes = true; // once: what became the shirt and the pants
            Debug.Log("Officer clothes (skin is part " + skinSlot + "):" + (found.Length > 0 ? found.ToString() : " couldn't read the model"));
        }
        if (clothes != null && (clothes.shirts.Count > 0 || clothes.pants.Count > 0))
        {
            materials = body.sharedMaterials; // this player's own copies, plus the new parts
            skinOriginal = GetColor(skinSlot);
            foreach (Material m in clothes.shirts) shirtParts.Add((m, Colour(m)));
            foreach (Material m in clothes.pants) pantsParts.Add((m, Colour(m)));
            return true;
        }
        clothes = null;
        body.sharedMaterials = shared; // back to the originals for the old way below
        foreach (Material m in own)
            if (m != null) Destroy(m);

        // Split the uniform into shirt (above the waist) and pants (below)
        Mesh split = SplitAtWaist(body, shirtSlot);
        if (split != null)
        {
            pantsSlot = split.subMeshCount - 1;
            body.sharedMesh = split;
            // One material per part (extra materials would draw the pants again on top)
            var list = new Material[split.subMeshCount];
            for (int i = 0; i < list.Length; i++)
                list[i] = i < shared.Length && i != pantsSlot ? shared[i] : shared[shirtSlot];
            body.sharedMaterials = list;
        }

        materials = body.materials; // this player's own copies, so colours don't leak to others
        skinOriginal = GetColor(skinSlot);
        shirtOriginal = GetColor(shirtSlot);
        pantsOriginal = pantsSlot >= 0 ? GetColor(pantsSlot) : shirtOriginal;
        return true;
    }

    private static Mesh SplitAtWaist(SkinnedMeshRenderer renderer, int slot)
    {
        Mesh source = renderer.sharedMesh;
        if (splitMeshes.TryGetValue(source, out Mesh cached))
            return cached;
        splitMeshes[source] = null;
        if (!source.isReadable)
        {
            Debug.LogWarning("Officer look: turn on Read/Write for OfficerBody.fbx to change shirt and pants separately.");
            return null;
        }

        // Up the body (mesh space) from the bind pose: hips to head
        if (!TryBonePosition(renderer, source, "Hips", out Vector3 hips) || !TryBonePosition(renderer, source, "Head", out Vector3 head))
            return null;
        Vector3 up = (head - hips).normalized;
        float waist = Vector3.Dot(hips, up) + 0.12f * Vector3.Dot(head - hips, up);

        Vector3[] vertices = source.vertices;
        int[] tris = source.GetTriangles(slot);
        var upper = new List<int>(tris.Length);
        var lower = new List<int>(tris.Length);
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            Vector3 centre = (vertices[tris[i]] + vertices[tris[i + 1]] + vertices[tris[i + 2]]) / 3f;
            List<int> target = Vector3.Dot(centre, up) >= waist ? upper : lower;
            target.Add(tris[i]); target.Add(tris[i + 1]); target.Add(tris[i + 2]);
        }
        if (upper.Count == 0 || lower.Count == 0)
            return null;

        Mesh copy = Instantiate(source);
        copy.name = source.name + " (shirt/pants)";
        int pants = copy.subMeshCount;
        copy.subMeshCount = pants + 1;
        copy.SetTriangles(upper, slot);
        copy.SetTriangles(lower, pants);
        splitMeshes[source] = copy;
        return copy;
    }

    private static bool TryBonePosition(SkinnedMeshRenderer renderer, Mesh mesh, string name, out Vector3 position)
    {
        Transform[] bones = renderer.bones;
        Matrix4x4[] binds = mesh.bindposes;
        for (int i = 0; i < bones.Length && i < binds.Length; i++)
        {
            if (bones[i] != null && bones[i].name.EndsWith("_" + name))
            {
                position = binds[i].inverse.GetColumn(3);
                return true;
            }
        }
        position = Vector3.zero;
        return false;
    }

    private ClothesSplitter.Result clothes;
    private static bool loggedClothes;
    private readonly List<(Material mat, Color original)> shirtParts = new List<(Material, Color)>();
    private readonly List<(Material mat, Color original)> pantsParts = new List<(Material, Color)>();

    private static Color Colour(Material m) =>
        m == null ? Color.white : m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white;

    private static void Paint(Material m, Color c)
    {
        if (m == null) return;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    private Color GetColor(int slot)
    {
        if (slot < 0 || slot >= materials.Length || materials[slot] == null)
            return Color.white;
        Material m = materials[slot];
        if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
        if (m.HasProperty("_Color")) return m.GetColor("_Color");
        return Color.white;
    }

    private void SetColor(int slot, Color c)
    {
        if (slot < 0 || slot >= materials.Length || materials[slot] == null)
            return;
        Material m = materials[slot];
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    void OnDestroy()
    {
        if (materials != null)
            foreach (Material m in materials)
                if (m != null)
                    Destroy(m);
        if (clothes != null && clothes.mesh != null)
            Destroy(clothes.mesh);
    }
}
