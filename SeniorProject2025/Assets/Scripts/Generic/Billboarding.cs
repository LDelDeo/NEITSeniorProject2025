using UnityEngine;

public class Billboarding : MonoBehaviour
{
    [Header("Target")]
    private Camera cameraToFace;

    /// <summary>The camera you are looking through: the player camera, or the car camera while
    /// driving (it isn't tagged MainCamera, so Camera.main is null in the car).</summary>
    public static Camera ActiveCamera()
    {
        Camera main = Camera.main;
        if (main != null && main.isActiveAndEnabled)
            return main;
        Camera best = null;
        foreach (Camera c in Camera.allCameras)
            if (c.targetTexture == null && (best == null || c.depth > best.depth))
                best = c;
        return best;
    }

    void Start()
    {
        cameraToFace = ActiveCamera();
    }

    // LateUpdate, so a parent that turns in Update (like the reckless driver's arrow) can't undo it
    void LateUpdate()
    {
        // Getting in or out of a car switches cameras
        if (cameraToFace == null || !cameraToFace.isActiveAndEnabled)
            cameraToFace = ActiveCamera();
        if (cameraToFace == null) return;

        // Make the object face the camera
        transform.LookAt(cameraToFace.transform.position);

        // Lock rotation to Y axis only (no tilting up/down)
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    }
}
