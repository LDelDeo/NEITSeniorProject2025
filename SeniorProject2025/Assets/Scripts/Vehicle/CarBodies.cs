using UnityEngine;
using System.Collections;

public class CarBodies : MonoBehaviour
{
    [Header("Cars Available in Gameplay")]
    public GameObject[] cars;

    [Header("Default Car (Used if none selected or found)")]
    public GameObject defaultCar;

    [Header("Wheels")]
    public GameObject[] wheels;

    private void Start()
    {
        ApplySelected();
    }

    /// <summary>Shows the selected car with its paint (again after the car shop, online).</summary>
    public void ApplySelected()
    {
        // Load selected car name
        string selectedCarName = GameSave.GetString("SelectedCar", "");

        // Deactivate all cars
        foreach (var car in cars)
        {
            if (car != null)
                car.SetActive(false);
        }

        // Find selected car
        GameObject selectedCar = null;
        foreach (var car in cars)
        {
            if (car != null && car.name == selectedCarName)
            {
                selectedCar = car;
                break;
            }
        }

        // If no selected car or not found, use default
        if (selectedCar == null)
        {
            selectedCar = defaultCar;

            if (selectedCar == null)
            {
                Debug.LogWarning("No car selected and no default car assigned!");
                return;
            }

            GameSave.SetString("SelectedCar", selectedCar.name); // Ensure fallback is saved
        }

        selectedCar.SetActive(true);
        CarPaint.ApplySaved(selectedCar, selectedCar.name); // paint job from the car shop

        // The Hanna-R7 model has its own wheels, so hide the shared ones for it
        bool showSharedWheels = selectedCar.name != "Hanna-R7";
        foreach (var wheel in wheels)
        {
            if (wheel != null)
            {
                wheel.SetActive(showSharedWheels);
                BlackenPinkRims(wheel);
            }
        }

        BlackenPinkRims(selectedCar, wheelsOnly: true); // cars with their own wheels too
        StartCoroutine(RefreshCar(selectedCar));
    }

    // The shared wheel model (from the CyberTruck) has bright pink rims, which looked like a missing
    // texture on the police car: any pink-ish (or broken-shader magenta) wheel material becomes a dark black
    private static void BlackenPinkRims(GameObject wheel, bool wheelsOnly = false)
    {
        foreach (Renderer r in wheel.GetComponentsInChildren<Renderer>(true))
        {
            if (wheelsOnly)
            {
                string n = r.name.ToLowerInvariant();
                if (!(n.Contains("wheel") || n.Contains("rim") || n.Contains("tire") || n.Contains("tyre")))
                    continue;
            }
            Material[] mats = r.materials;
            bool changed = false;
            foreach (Material m in mats)
            {
                if (m == null) continue;
                bool broken = m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader";
                if (broken)
                {
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                    if (lit != null) m.shader = lit;
                }
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop == null) continue;
                Color c = m.GetColor(prop);
                Color.RGBToHSV(c, out float h, out float s, out float v);
                bool pink = s > 0.35f && v > 0.3f && (h > 0.75f || h < 0.02f) && c.b > c.g + 0.15f;
                if (!pink && !broken) continue;
                m.SetColor(prop, new Color(0.06f, 0.06f, 0.07f, c.a));
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                changed = true;
            }
            if (changed) r.materials = mats;
        }
    }

    // Toggling the car off and on for a frame makes sure its components re-initialise
    private IEnumerator RefreshCar(GameObject car)
    {
        car.SetActive(false);
        yield return null; // Wait 1 frame
        car.SetActive(true);
    }
}
