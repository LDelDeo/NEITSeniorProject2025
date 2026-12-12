using UnityEngine;

/// <summary>
/// Riot shield colours, bought and picked in the weapon painter's SHIELDS tab. The shield is an
/// energy barrier (Barrier shader): a colour changes its glowing dots and its border, on your
/// first-person shield and on the copy teammates see. Saved as "Shield_Purchased_" + name and
/// "SelectedShield" (the index).
/// </summary>
public static class ShieldColors
{
    public static readonly string[] Names =
    {
        "Standard Issue", "Police Blue", "Crimson", "Emerald", "Royal Purple", "Hot Pink", "Gold Plated", "Arctic White",
    };
    // The glow's colour (HDR: brighter than 1 blooms). The first is the shield's own orange.
    public static readonly Color[] Glows =
    {
        new Color(3.51f, 0.28f, 0f),
        new Color(0.15f, 0.8f, 4f),
        new Color(4f, 0.05f, 0.12f),
        new Color(0.2f, 3.6f, 0.6f),
        new Color(1.8f, 0.3f, 4f),
        new Color(4f, 0.4f, 2.2f),
        new Color(3.6f, 2.4f, 0.35f),
        new Color(2.6f, 3f, 3.6f),
    };
    public static readonly int[] Prices = { 0, 250, 400, 600, 600, 900, 1500, 2000 };
    public static readonly int[] RequiredLevels = { 1, 2, 3, 4, 5, 7, 9, 12 };

    public const string PurchasedPrefix = "Shield_Purchased_";
    public const string SelectedKey = "SelectedShield";

    public static int Count => Names.Length;

    public static int Selected => Mathf.Clamp(GameSave.GetInt(SelectedKey, 0), 0, Count - 1);

    public static bool Owned(int i) => i == 0 || (i > 0 && i < Count && GameSave.GetInt(PurchasedPrefix + Names[i], 0) == 1);

    public static int OwnedCount()
    {
        int n = 0;
        for (int i = 0; i < Count; i++)
            if (Owned(i)) n++;
        return n;
    }

    /// <summary>The colour as a plain swatch for the shop (no HDR).</summary>
    public static Color Swatch(int i)
    {
        Color g = Glows[Mathf.Clamp(i, 0, Count - 1)];
        float m = Mathf.Max(g.r, g.g, g.b, 0.0001f);
        return new Color(g.r / m, g.g / m, g.b / m, 1f);
    }

    private static readonly int DotsId = Shader.PropertyToID("_DotsColor");
    private static readonly int BorderId = Shader.PropertyToID("_BorderColor");

    // Each shield renderer's own material (made the first time it's coloured), and the shared one it
    // started with. (A property block didn't take on the barrier shader, so the colour never showed.)
    private static Material plain;
    private static readonly System.Collections.Generic.Dictionary<Renderer, Material> originals =
        new System.Collections.Generic.Dictionary<Renderer, Material>();

    /// <summary>Colours every barrier renderer under <paramref name="shield"/> (0 puts the normal look back).</summary>
    public static void Apply(GameObject shield, int index)
    {
        if (shield == null)
            return;
        index = Mathf.Clamp(index, 0, Count - 1);
        foreach (Renderer r in shield.GetComponentsInChildren<Renderer>(true))
        {
            if (!originals.TryGetValue(r, out Material original) || original == null)
            {
                original = r.sharedMaterial;
                // A copy of a shield that was already coloured (a teammate's, copied from yours) starts from the plain one
                if (original != null && original.name.EndsWith("(shield colour)") && plain != null)
                    original = plain;
                if (original == null || !original.HasProperty(DotsId))
                    continue;
                originals[r] = original;
                if (plain == null) plain = original;
                r.sharedMaterial = new Material(original) { name = original.name + " (shield colour)" };
            }
            Material mine = r.sharedMaterial;
            if (mine == null || mine == original)
            {
                mine = new Material(original) { name = original.name + " (shield colour)" };
                r.sharedMaterial = mine;
            }
            mine.SetColor(DotsId, index == 0 ? original.GetColor(DotsId) : Glows[index]);
            if (original.HasProperty(BorderId))
            {
                Color border = original.GetColor(BorderId);
                if (index != 0)
                {
                    Color s = Swatch(index);
                    float level = Mathf.Max(border.r, border.g, border.b);
                    border = new Color(s.r * level, s.g * level, s.b * level, border.a);
                }
                mine.SetColor(BorderId, border);
            }
        }
    }
}
