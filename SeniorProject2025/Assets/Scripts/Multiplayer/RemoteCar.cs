using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// A teammate's cop car on your screen (Phase 4). It's a copy of your own car with everything that
/// makes it drivable taken out (scripts, physics, cameras, UI, sounds), so it's just the body,
/// wheels and lights. It follows the position the teammate's game sends, and shows their model,
/// paint and light bar. It's solid, so you can't drive through it. A name tag floats above it
/// ("Luke's car") so two identical cars can be told apart.
/// </summary>
public class RemoteCar : MonoBehaviour
{
    private const float FollowSharpness = 10f;
    private const float SnapDistance = 25f;
    private const float TagHeight = 3.1f;

    private GameObject[] bodies;
    private GameObject defaultBody;
    private GameObject[] sharedWheels;
    private GameObject lights;
    private Rigidbody body;

    private string shownModel;
    private string shownPaint;
    private bool shownLights;
    private bool hasShown;
    private TextMeshPro nameTag;
    private string shownName;
    private Camera cachedCamera;
    private Transform mapIcon; // the car's icon on the map, kept upright like your own (CarMapMarker)
    private Transform[] spinWheels; // the wheel meshes, rolled by how far the car moves
    private Vector3 lastSpinAt;
    private bool spinStarted;

    // ---------------------------------------------------------------- Building

    /// <summary>Copies your own car for a teammate. Returns null if your car isn't loaded yet.</summary>
    public static RemoteCar Create(NetworkPlayer owner)
    {
        EnterCarScript enter = LocalPlayer.Car;
        if (enter == null || enter.car == null)
            return null;
        GameObject source = enter.car;

        // Copy under a switched-off holder, so none of the copy's scripts wake up
        var holder = new GameObject("RemoteCarHolder");
        holder.SetActive(false);
        GameObject copy = Instantiate(source, holder.transform);
        copy.name = owner.DisplayName + "'s car";

        var remote = copy.AddComponent<RemoteCar>();
        remote.ReadLayout(copy);
        Strip(copy);
        remote.body = copy.AddComponent<Rigidbody>();
        remote.body.isKinematic = true;
        remote.body.interpolation = RigidbodyInterpolation.Interpolate;

        copy.transform.SetParent(null, false);
        Destroy(holder);
        remote.MakeNameTag(owner.SlotColor);
        return remote;
    }

    /// <summary>
    /// A copy of your cop car with nobody's name on it (your hired officers drive these): standard
    /// model and paint, light bar on, no map icon. Null if your car isn't loaded.
    /// </summary>
    public static RemoteCar CreateUnowned(string name)
    {
        EnterCarScript enter = LocalPlayer.Car;
        if (enter == null || enter.car == null)
            return null;
        var holder = new GameObject("RemoteCarHolder");
        holder.SetActive(false);
        GameObject copy = Instantiate(enter.car, holder.transform);
        copy.name = name;
        var remote = copy.AddComponent<RemoteCar>();
        remote.ReadLayout(copy);
        Strip(copy);
        copy.transform.SetParent(null, false);
        Destroy(holder);
        remote.Show("", "", "", true);
        if (remote.mapIcon != null)
            remote.mapIcon.gameObject.SetActive(false);
        return remote;
    }

    // Grab what we need from the copy's car scripts before they're removed
    private void ReadLayout(GameObject copy)
    {
        CarBodies cars = copy.GetComponentInChildren<CarBodies>(true);
        if (cars != null)
        {
            bodies = cars.cars;
            defaultBody = cars.defaultCar;
            sharedWheels = cars.wheels;
        }
        CarController drive = copy.GetComponentInChildren<CarController>(true);
        if (drive != null)
            spinWheels = System.Array.FindAll(drive.WheelTransforms, w => w != null);
        if ((spinWheels == null || spinWheels.Length == 0) && sharedWheels != null)
            spinWheels = System.Array.ConvertAll(System.Array.FindAll(sharedWheels, w => w != null), w => w.transform);
        EnterCarScript enter = copy.GetComponentInChildren<EnterCarScript>(true);
        if (enter != null)
            lights = enter.carLights;
        CarMapMarker marker = copy.GetComponentInChildren<CarMapMarker>(true);
        if (marker != null)
            mapIcon = marker.markerTransform;

        // Our own car may be painted: put the factory paint back on the copy's bodies
        if (bodies != null)
        {
            foreach (GameObject b in bodies)
            {
                if (b == null)
                    continue;
                CarPaintMemory memory = b.GetComponent<CarPaintMemory>();
                if (memory == null || memory.bodyMaterial == null)
                    continue;
                Material factory = memory.bodyMaterial;
                foreach (Renderer r in b.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        Material m = mats[i];
                        if (m != null && m != factory && (m.name.StartsWith("CarPaint ") || CarPaintCatalog.Current.FindWrap(m.name) != null))
                        {
                            mats[i] = factory;
                            changed = true;
                        }
                    }
                    if (changed)
                        r.sharedMaterials = mats;
                }
            }
        }
    }

    // Leaves only what you see (and solid colliders)
    private static void Strip(GameObject copy)
    {
        var doomed = new List<Component>();
        foreach (Component c in copy.GetComponentsInChildren<Component>(true))
        {
            if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is Light
                || c is ParticleSystem || c is LODGroup || c is RemoteCar)
                continue;
            if (c is Collider col)
            {
                if (col.isTrigger || col is WheelCollider)
                    doomed.Add(c);
                continue;
            }
            doomed.Add(c);
        }

        // Some components need others (RequireComponent), so remove in passes until done
        for (int pass = 0; pass < 6 && doomed.Count > 0; pass++)
        {
            for (int i = doomed.Count - 1; i >= 0; i--)
            {
                Component c = doomed[i];
                if (c == null)
                {
                    doomed.RemoveAt(i);
                    continue;
                }
                DestroyImmediate(c);
                if (c == null)
                    doomed.RemoveAt(i);
            }
        }

        // UI over the car (its HUD canvas) has no business on a teammate's car
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            if (t != null && t != copy.transform && t.GetComponent<RectTransform>() != null)
                Destroy(t.gameObject);
    }

    private void MakeNameTag(Color color)
    {
        var go = new GameObject("OwnerTag");
        go.transform.SetParent(transform, false);
        nameTag = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = MultiplayerUIStyle.Current.mainFont;
        if (font != null)
            nameTag.font = font;
        nameTag.fontSize = 2.4f;
        nameTag.fontStyle = FontStyles.Bold;
        nameTag.alignment = TextAlignmentOptions.Center;
        nameTag.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        nameTag.textWrappingMode = TextWrappingModes.NoWrap;
        nameTag.rectTransform.sizeDelta = new Vector2(6f, 0.8f);
        nameTag.outlineWidth = 0.15f;
        nameTag.outlineColor = new Color32(0, 0, 0, 170);
        nameTag.color = color;
    }

    // The tag stays upright above the car and faces your camera
    void LateUpdate()
    {
        SpinWheels();
        if (mapIcon != null && mapIcon.gameObject.activeSelf)
            mapIcon.rotation = Quaternion.Euler(90f, 0f, 0f); // same as CarMapMarker on your own car
        if (nameTag == null)
            return;
        if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            cachedCamera = Camera.main;
        bool showTag = GameSettings.On(GameSettings.Nameplates);
        if (nameTag.enabled != showTag)
            nameTag.enabled = showTag;
        Transform t = nameTag.transform;
        t.position = transform.position + Vector3.up * TagHeight;
        if (cachedCamera != null)
            t.rotation = cachedCamera.transform.rotation;
    }

    private float wheelRadius;

    // The copy has no wheel colliders turning its wheels (it's moved by hand: a teammate's car or
    // an officer on a call), so roll the wheel meshes by how far it went along its length.
    private void SpinWheels()
    {
        if (spinWheels == null || spinWheels.Length == 0)
            return;
        Vector3 now = transform.position;
        if (!spinStarted)
        {
            spinStarted = true;
            lastSpinAt = now;
            foreach (Transform w in spinWheels)
                foreach (Renderer r in w.GetComponentsInChildren<Renderer>())
                    wheelRadius = Mathf.Max(wheelRadius, r.bounds.extents.y);
            if (wheelRadius < 0.15f || wheelRadius > 1f)
                wheelRadius = 0.35f;
            return;
        }
        Vector3 moved = now - lastSpinAt;
        lastSpinAt = now;
        if (moved.sqrMagnitude > 100f)
            return; // jumped there
        float along = Vector3.Dot(moved, transform.forward);
        if (Mathf.Abs(along) < 0.0005f)
            return;
        float degrees = along / wheelRadius * Mathf.Rad2Deg;
        Vector3 axis = transform.right;
        foreach (Transform w in spinWheels)
            if (w != null && w.gameObject.activeInHierarchy)
            {
                // round the hub (the middle of the tyre), in case the mesh pivot is off-centre
                Renderer tyre = w.GetComponentInChildren<Renderer>();
                w.RotateAround(tyre != null ? tyre.bounds.center : w.position, axis, degrees);
            }
    }

    // ---------------------------------------------------------------- Showing

    public void Show(string ownerName, string model, string paint, bool lightsOn)
    {
        if (nameTag != null && ownerName != shownName)
        {
            shownName = ownerName;
            nameTag.text = ownerName + "<size=75%><color=#BBBBBB>'s car</color></size>";
        }

        if (!hasShown || model != shownModel || paint != shownPaint)
        {
            hasShown = true;
            shownModel = model;
            shownPaint = paint;
            ShowModel(model, paint);
        }
        if (lights != null && lightsOn != shownLights)
        {
            shownLights = lightsOn;
            lights.SetActive(lightsOn);
        }
    }

    private void ShowModel(string model, string paint)
    {
        if (bodies == null)
            return;
        GameObject chosen = null;
        foreach (GameObject b in bodies)
            if (b != null && b.name == model)
                chosen = b;
        if (chosen == null)
            chosen = defaultBody;

        foreach (GameObject b in bodies)
            if (b != null)
                b.SetActive(b == chosen);
        if (chosen == null)
            return;
        chosen.SetActive(true);
        CarPaint.Apply(chosen, paint ?? "");

        // Same rule as CarBodies: the Hanna-R7 has its own wheels
        bool showSharedWheels = chosen.name != "Hanna-R7";
        if (sharedWheels != null)
            foreach (GameObject w in sharedWheels)
                if (w != null)
                    w.SetActive(showSharedWheels);
    }

    public void SnapTo(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
    }

    public void MoveTowards(Vector3 position, Quaternion rotation)
    {
        if ((position - transform.position).sqrMagnitude > SnapDistance * SnapDistance)
        {
            SnapTo(position, rotation);
            return;
        }
        float k = 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime);
        Vector3 p = Vector3.Lerp(transform.position, position, k);
        Quaternion r = Quaternion.Slerp(transform.rotation, rotation, k);
        if (body != null)
        {
            body.MovePosition(p);
            body.MoveRotation(r);
        }
        else
        {
            transform.SetPositionAndRotation(p, r);
        }
    }
}
