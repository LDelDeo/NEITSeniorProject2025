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
        string selectedCarName = PlayerPrefs.GetString("SelectedCar", "");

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

            PlayerPrefs.SetString("SelectedCar", selectedCar.name); // Ensure fallback is saved
        }

        selectedCar.SetActive(true);
        CarPaint.ApplySaved(selectedCar, selectedCar.name); // paint job from the car shop

        // The Hanna-R7 model has its own wheels, so hide the shared ones for it
        bool showSharedWheels = selectedCar.name != "Hanna-R7";
        foreach (var wheel in wheels)
        {
            if (wheel != null)
                wheel.SetActive(showSharedWheels);
        }

        StartCoroutine(RefreshCar(selectedCar));
    }

    // Toggling the car off and on for a frame makes sure its components re-initialise
    private IEnumerator RefreshCar(GameObject car)
    {
        car.SetActive(false);
        yield return null; // Wait 1 frame
        car.SetActive(true);
    }
}
