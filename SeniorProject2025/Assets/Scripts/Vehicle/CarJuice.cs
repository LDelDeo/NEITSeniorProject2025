using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Driving feel for your cruiser, all local: speed lines at the screen edges at high speed (the
/// wider view with speed is the car's own CarCameraEffects; if a car has none, this widens it), sparks, a thud and a camera knock on crashes, and a red/blue glow at the
/// screen edges while the siren is on. Added to the car the first time you're seen driving.
/// </summary>
public class CarJuice : MonoBehaviour
{
    private const float LinesFromMph = 28f, FullMph = 48f;
    private const float ExtraFov = 9f;
    private const int Lines = 18;

    private EnterCarScript car;
    private Rigidbody rb;
    private Camera cam;
    private float baseFov = -1f, speedK;
    private Vector3 camHome;
    private float knock;
    private bool ownFov;

    private Canvas canvas;
    private readonly List<(RectTransform rt, Image img, float angle, float phase, float speed)> lines =
        new List<(RectTransform, Image, float, float, float)>();
    private Image glowLeft, glowRight;
    private ParticleSystem sparks;
    private float lastCrash = -9f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        var go = new GameObject("CarJuiceWatcher");
        DontDestroyOnLoad(go);
        go.AddComponent<Watcher>();
    }

    // Puts CarJuice on the local player's car once there is one
    private class Watcher : MonoBehaviour
    {
        private void Update()
        {
            EnterCarScript c = LocalPlayer.Car;
            if (c == null || c.carControllerScript == null || c.carControllerScript.rb == null)
                return;
            GameObject body = c.carControllerScript.rb.gameObject;
            if (body.GetComponent<CarJuice>() == null)
                body.AddComponent<CarJuice>().car = c;
        }
    }

    private void Start()
    {
        rb = car.carControllerScript.rb;
        cam = car.carCamera;
        if (cam != null)
        {
            ownFov = FindAnyObjectByType<CarCameraEffects>() == null;
            baseFov = cam.fieldOfView;
            camHome = cam.transform.localPosition;
        }

        canvas = RuntimeUI.CreateOverlayCanvas("CarJuiceCanvas", 5);
        canvas.transform.SetParent(transform, false);
        Destroy(canvas.GetComponent<GraphicRaycaster>());

        // Speed lines: thin streaks pointing out from the middle, near the edges
        for (int i = 0; i < Lines; i++)
        {
            float a = i * 360f / Lines + Random.Range(-8f, 8f);
            Image img = RuntimeUI.Panel("Line", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(140f, 2.5f), Color.white);
            img.raycastTarget = false;
            img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, a);
            lines.Add((img.rectTransform, img, a, Random.value, Random.Range(0.8f, 1.4f)));
        }

        // Siren glow at the left and right edges
        glowLeft = Glow("GlowLeft", new Vector2(0f, 0.5f));
        glowRight = Glow("GlowRight", new Vector2(1f, 0.5f));

        sparks = MakeSparks();
        canvas.gameObject.SetActive(false);
    }

    private Image Glow(string name, Vector2 anchor)
    {
        Image img = RuntimeUI.Panel(name, canvas.transform, anchor, Vector2.zero, new Vector2(260f, 1080f), Color.clear);
        img.rectTransform.anchorMin = new Vector2(anchor.x, 0f);
        img.rectTransform.anchorMax = new Vector2(anchor.x, 1f);
        img.rectTransform.pivot = new Vector2(anchor.x, 0.5f);
        img.rectTransform.sizeDelta = new Vector2(260f, 0f);
        img.sprite = EdgeSprite(anchor.x < 0.5f);
        img.raycastTarget = false;
        return img;
    }

    private void Update()
    {
        bool driving = car != null && car.isInCar && !PauseMenu.IsPausedNow && !CrimeStoppedCard.AnyOpen;
        if (canvas.gameObject.activeSelf != driving)
            canvas.gameObject.SetActive(driving);

        float mph = rb != null ? rb.linearVelocity.magnitude * 2.23694f : 0f;
        float target = driving ? Mathf.Clamp01((mph - LinesFromMph) / (FullMph - LinesFromMph)) : 0f;
        float dt = Time.unscaledDeltaTime;
        speedK = Mathf.Lerp(speedK, target, 1f - Mathf.Exp(-5f * dt));

        if (cam != null && baseFov > 0f)
        {
            if (ownFov)
                cam.fieldOfView = baseFov + ExtraFov * speedK;
            // Crash knock: a quick shake that settles
            knock = Mathf.MoveTowards(knock, 0f, dt * 2.5f);
            cam.transform.localPosition = camHome + (knock > 0f ? Random.insideUnitSphere * 0.12f * knock : Vector3.zero);
        }
        if (!driving)
            return;

        // Streaks rush outwards, more and brighter the faster you go
        float t = Time.unscaledTime;
        foreach (var l in lines)
        {
            float k = Mathf.Repeat(l.phase + t * 1.6f * l.speed, 1f);
            Vector2 dir = new Vector2(Mathf.Cos(l.angle * Mathf.Deg2Rad), Mathf.Sin(l.angle * Mathf.Deg2Rad));
            float r = Mathf.Lerp(560f, 1100f, k);
            l.rt.anchoredPosition = new Vector2(dir.x * r * 1.2f, dir.y * r * 0.62f);
            l.rt.sizeDelta = new Vector2(Mathf.Lerp(60f, 200f, k) * speedK, 2.5f);
            l.img.color = new Color(1f, 1f, 1f, 0.35f * speedK * Mathf.Sin(k * Mathf.PI));
        }

        // Siren: the edges flash red and blue in turn
        bool siren = car.areLightsOn;
        float flick = Mathf.Repeat(t * 3f, 1f) < 0.5f ? 1f : 0f;
        float pulse = 0.5f + 0.5f * Mathf.Sin(t * 30f);
        glowLeft.color = siren ? new Color(1f, 0.15f, 0.15f, 0.14f * flick * (0.7f + 0.3f * pulse)) : Color.clear;
        glowRight.color = siren ? new Color(0.2f, 0.4f, 1f, 0.14f * (1f - flick) * (0.7f + 0.3f * pulse)) : Color.clear;
    }

    private void OnCollisionEnter(Collision c)
    {
        if (car == null || !car.isInCar)
            return;
        // Hitting people is its own thing (ragdoll); everything else solid is a crash
        if (c.collider != null && c.collider.isTrigger)
            return;
        float hit = c.relativeVelocity.magnitude;
        if (c.contactCount > 0)
        {
            // Only the push along the contact counts, so scraping along a wall isn't a crash every frame
            ContactPoint p = c.GetContact(0);
            hit = Mathf.Max(Mathf.Abs(Vector3.Dot(c.relativeVelocity, p.normal)), hit * 0.5f);
            Crash(hit, p.point, p.normal);
        }
        else
            Crash(hit, transform.position, -transform.forward);
    }

    // Also a crash when the car suddenly loses a lot of speed in one physics step, in case a hit
    // never reports a collision here (a kinematic traffic car, a collider on another body)
    private float lastSpeed;
    private Vector3 lastPos;

    private void FixedUpdate()
    {
        if (rb == null)
            return;
        float speed = rb.linearVelocity.magnitude;
        float lost = lastSpeed - speed;
        // A respawn or flip-over moves the car and zeroes its speed: not a crash
        bool teleported = (rb.position - lastPos).sqrMagnitude > Mathf.Pow(lastSpeed * Time.fixedDeltaTime * 3f + 1f, 2f);
        lastSpeed = speed;
        lastPos = rb.position;
        if (car != null && car.isInCar && !rb.isKinematic && !teleported && lost > 4f)
            Crash(lost + 1f, transform.position + rb.linearVelocity.normalized * 2f, -rb.linearVelocity.normalized);
    }

    private const float CrashFrom = 3.5f; // m/s of impact

    private void Crash(float hit, Vector3 point, Vector3 normal)
    {
        if (hit < CrashFrom || Time.time - lastCrash < 0.35f)
            return;
        lastCrash = Time.time;
        float k = Mathf.Clamp01((hit - CrashFrom) / 15f);
        if (sparks != null && normal.sqrMagnitude > 0.01f)
        {
            sparks.transform.SetPositionAndRotation(point, Quaternion.LookRotation(normal));
            sparks.Emit(Mathf.RoundToInt(Mathf.Lerp(10f, 45f, k)));
        }
        Juice.Crash(k);
        if (GameSettings.On(GameSettings.CameraShake))
            knock = Mathf.Max(knock, Mathf.Lerp(0.3f, 1f, k));
    }

    private void OnDisable()
    {
        if (cam != null && baseFov > 0f)
        {
            if (ownFov)
                cam.fieldOfView = baseFov;
            cam.transform.localPosition = camHome;
        }
        if (canvas != null)
            canvas.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }

    // Orange sparks that fly off and fall
    private ParticleSystem MakeSparks()
    {
        var go = new GameObject("CrashSparks");
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.5f, 0.1f));
        main.gravityModifier = 1.5f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 50f;
        shape.radius = 0.05f;
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1f;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader != null)
        {
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", Color.white);
            r.sharedMaterial = mat;
        }
        return ps;
    }

    // A soft glow that fades away from one screen edge
    private static Sprite leftEdge, rightEdge;

    private static Sprite EdgeSprite(bool left)
    {
        Sprite s = left ? leftEdge : rightEdge;
        if (s != null)
            return s;
        const int w = 64;
        var tex = new Texture2D(w, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < w; x++)
        {
            float k = left ? 1f - x / (float)(w - 1) : x / (float)(w - 1);
            for (int y = 0; y < 4; y++)
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, k * k));
        }
        tex.Apply();
        s = Sprite.Create(tex, new Rect(0, 0, w, 4), new Vector2(0.5f, 0.5f), 100f);
        if (left) leftEdge = s; else rightEdge = s;
        return s;
    }
}
