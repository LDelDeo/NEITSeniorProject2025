using UnityEngine;

/// <summary>
/// The wraps you can put on a car in the car shop (the gun camo materials, animated ones included).
/// Solid colours are listed in code (<see cref="CarPaint.SolidColors"/>). Lives in Resources so the
/// car shop and the city can both load it.
/// </summary>
[CreateAssetMenu(menuName = "Clocked In/Car Paint Catalog")]
public class CarPaintCatalog : ScriptableObject
{
    public Material[] wraps;

    private static CarPaintCatalog current;

    public static CarPaintCatalog Current
    {
        get
        {
            if (current == null)
                current = Resources.Load<CarPaintCatalog>("CarPaintCatalog");
            if (current == null)
                current = CreateInstance<CarPaintCatalog>();
            return current;
        }
    }

    public Material FindWrap(string name)
    {
        if (wraps == null)
            return null;
        foreach (Material m in wraps)
            if (m != null && m.name == name)
                return m;
        return null;
    }
}
