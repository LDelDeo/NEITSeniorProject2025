using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Car paint jobs bought in the car shop. Each car remembers its own paint in PlayerPrefs
/// ("CarPaint_" + car name): either a solid colour ("#RRGGBB") or a wrap ("wrap:" + material name).
///
/// The car models have several materials (glass, lights, trim...). The paint goes on the one that
/// covers the most of the car, which is the body.
/// </summary>
public static class CarPaint
{
    public const int SolidPrice = 200;  // a plain colour
    public const int WrapPrice = 500;   // a wrap (the gun camos, animated ones included)

    public static int PriceOf(string paint) =>
        string.IsNullOrEmpty(paint) ? 0 : paint.StartsWith(WrapPrefix) ? WrapPrice : SolidPrice;

    // Bought once, then free to put on any of your cars
    private static string OwnedKey(string paint) => "CarPaint_Owned_" + paint;
    public static bool IsOwned(string paint) => string.IsNullOrEmpty(paint) || GameSave.GetInt(OwnedKey(paint), 0) == 1;
    public static void SetOwned(string paint) { if (!string.IsNullOrEmpty(paint)) GameSave.SetInt(OwnedKey(paint), 1); }
    public const string WrapPrefix = "wrap:";

    public struct NamedColor
    {
        public string name;
        public Color color;
        public NamedColor(string name, string hex)
        {
            this.name = name;
            ColorUtility.TryParseHtmlString(hex, out color);
        }
    }

    public static readonly NamedColor[] SolidColors =
    {
        new NamedColor("Police Black", "#141414"),
        new NamedColor("Arctic White", "#F2F2F2"),
        new NamedColor("Gunmetal", "#4A4F55"),
        new NamedColor("Silver", "#B8BCC2"),
        new NamedColor("Fire Red", "#C8102E"),
        new NamedColor("Candy Apple", "#FF0800"),
        new NamedColor("Burnt Orange", "#E25822"),
        new NamedColor("Taxi Yellow", "#F7C600"),
        new NamedColor("Lime", "#7ED321"),
        new NamedColor("Racing Green", "#0B5D1E"),
        new NamedColor("Teal", "#008C8C"),
        new NamedColor("Sky Blue", "#4FB3FF"),
        new NamedColor("Police Blue", "#0A3D91"),
        new NamedColor("Midnight", "#101B3D"),
        new NamedColor("Royal Purple", "#5B2A86"),
        new NamedColor("Hot Pink", "#FF3EA5"),
        new NamedColor("Bubblegum", "#FF9ECF"),
        new NamedColor("Chocolate", "#5A3A22"),
        new NamedColor("Sand", "#D8C49A"),
        new NamedColor("Matte Olive", "#556B2F"),
    };

    private static string Key(string carName) => "CarPaint_" + carName;

    public static string GetPaint(string carName) => GameSave.GetString(Key(carName), "");

    public static void SavePaint(string carName, string paint)
    {
        GameSave.SetString(Key(carName), paint);
        GameSave.Save();
    }

    public static string SolidPaint(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    public static string WrapPaint(Material m) => WrapPrefix + m.name;

    /// <summary>Applies this car's saved paint (or its factory paint if it has none).</summary>
    public static void ApplySaved(GameObject car, string carName)
    {
        Apply(car, GetPaint(carName));
    }

    /// <summary>Paints the car's body. An empty paint puts the factory paint back.</summary>
    public static void Apply(GameObject car, string paint)
    {
        if (car == null)
            return;

        CarPaintMemory memory = car.GetComponent<CarPaintMemory>();
        if (memory == null)
        {
            memory = car.AddComponent<CarPaintMemory>();
            memory.Remember(car);
        }
        if (memory.bodyMaterial == null)
            return;

        Material replacement = null;
        if (paint.StartsWith(WrapPrefix))
        {
            replacement = CarPaintCatalog.Current.FindWrap(paint.Substring(WrapPrefix.Length));
        }
        else if (paint.StartsWith("#") && ColorUtility.TryParseHtmlString(paint, out Color color))
        {
            replacement = new Material(memory.bodyMaterial) { name = "CarPaint " + paint };
            // Plain colour: drop the factory texture so the colour isn't tinted by it
            if (replacement.HasProperty("_BaseMap")) replacement.SetTexture("_BaseMap", null);
            if (replacement.HasProperty("_MainTex")) replacement.SetTexture("_MainTex", null);
            if (replacement.HasProperty("_BaseColor")) replacement.SetColor("_BaseColor", color);
            if (replacement.HasProperty("_Color")) replacement.SetColor("_Color", color);
        }

        memory.SetBody(replacement != null ? replacement : memory.bodyMaterial);
    }
}
