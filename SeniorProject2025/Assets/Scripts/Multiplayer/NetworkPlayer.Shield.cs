using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Teammates' riot shields: while a player has their shield up, everyone else sees a copy of the
/// shield in front of their officer and hears it open and close. (Blocking itself, and the damage
/// it stops, is still decided on the blocker's own machine like in single-player.)
/// </summary>
public partial class NetworkPlayer
{
    /// <summary>True while this player's shield is up.</summary>
    public readonly NetworkVariable<bool> Blocking = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Where the shield sits, as fractions of the officer's height: held up in front of the chest,
    // a little to the left (the shield arm), and about half their height tall
    private const float ShieldSide = -0.09f;
    private const float ShieldUp = 0.55f;
    private const float ShieldForward = 0.24f;
    private const float ShieldTall = 0.65f;
    private const float ShieldStretch = 1.35f; // taller only (same width): 0.65 -> ~0.88 of the body

    private GameObject shieldVisual;
    private bool shieldBuildFailed;

    private void SyncOwnShield()
    {
        PlayerStats stats = LocalPlayer.Stats;
        SetIfChanged(Blocking, stats != null && stats.isBlocking && !stats.isRespawning);
    }

    private void OnBlockingChanged(bool previous, bool current)
    {
        if (IsOwner || previous == current || !bodyVisible)
            return;
        if (Combat != null)
            Combat.PlayShieldSound(current);
    }

    private void UpdateShield()
    {
        bool show = !IsOwner && Blocking.Value && bodyVisible && !IsDead.Value && !InCar.Value;
        if (show && shieldVisual == null)
            BuildShieldVisual();
        if (shieldVisual != null && shieldVisual.activeSelf != show)
            shieldVisual.SetActive(show);
    }

    /// <summary>
    /// Copies the riot shield from your own first-person rig (same model and look), keeps only what
    /// draws it, and stands it upright facing forward in front of the teammate's officer.
    /// </summary>
    private void BuildShieldVisual()
    {
        if (shieldBuildFailed)
            return;
        FPShooting shooting = LocalPlayer.Shooting;
        if (shooting == null || shooting.shieldAnim == null)
            return; // try again once your rig is loaded

        GameObject source = shooting.shieldAnim.gameObject;
        var holder = new GameObject("Teammate Shield");
        holder.SetActive(false);
        holder.transform.SetParent(transform, false);

        GameObject copy = Instantiate(source, holder.transform, false);
        copy.name = "Shield Model";
        StripToVisuals(copy);
        int layer = body != null ? body.gameObject.layer : gameObject.layer;
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
        copy.SetActive(true);

        // Measure the model in its own space: its thinnest side is the face, its longest is its height
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one;
        if (!MeasureLocal(copy.transform, out Bounds bounds))
        {
            Destroy(holder);
            shieldBuildFailed = true;
            return;
        }

        Vector3 size = bounds.size;
        int thin = 0, tall = 0;
        for (int i = 1; i < 3; i++)
        {
            if (size[i] < size[thin]) thin = i;
            if (size[i] > size[tall]) tall = i;
        }
        if (thin == tall)
            tall = (thin + 1) % 3;
        Vector3 thinAxis = Vector3.zero; thinAxis[thin] = 1f;
        Vector3 tallAxis = Vector3.zero; tallAxis[tall] = 1f;

        Quaternion turn = Quaternion.Inverse(Quaternion.LookRotation(thinAxis, tallAxis));
        float height = bodyHeight > 0.5f ? bodyHeight : 1.8f;
        float scale = height * ShieldTall / Mathf.Max(0.0001f, size[tall]);

        copy.transform.localRotation = turn;
        Vector3 modelScale = Vector3.one * scale;
        modelScale[tall] *= ShieldStretch; // stretched along its height only
        copy.transform.localScale = modelScale;
        copy.transform.localPosition = -(turn * Vector3.Scale(bounds.center, modelScale));

        holder.transform.localPosition = new Vector3(ShieldSide * height, ShieldUp * height, ShieldForward * height);
        holder.transform.localRotation = Quaternion.identity;
        // Undo any scale on the player object, so the shield is the size we measured
        Vector3 s = transform.lossyScale;
        holder.transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, s.x), 1f / Mathf.Max(0.0001f, s.y), 1f / Mathf.Max(0.0001f, s.z));
        holder.transform.localPosition = Vector3.Scale(holder.transform.localPosition, holder.transform.localScale);

        shieldVisual = holder;
        appliedShield = -1; // colour it (UpdateLook)
    }

    private static void StripToVisuals(GameObject root)
    {
        // Scripts first (they may require other components), then physics, sound and animation
        foreach (MonoBehaviour b in root.GetComponentsInChildren<MonoBehaviour>(true))
            DestroyImmediate(b);
        foreach (Animator a in root.GetComponentsInChildren<Animator>(true))
            DestroyImmediate(a);
        foreach (Joint j in root.GetComponentsInChildren<Joint>(true))
            DestroyImmediate(j);
        foreach (Rigidbody r in root.GetComponentsInChildren<Rigidbody>(true))
            DestroyImmediate(r);
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            DestroyImmediate(c);
        foreach (AudioSource a in root.GetComponentsInChildren<AudioSource>(true))
            DestroyImmediate(a);
        foreach (Light l in root.GetComponentsInChildren<Light>(true))
            DestroyImmediate(l);
        foreach (Camera c in root.GetComponentsInChildren<Camera>(true))
            DestroyImmediate(c);
        foreach (ParticleSystem p in root.GetComponentsInChildren<ParticleSystem>(true))
            p.gameObject.SetActive(false);
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            r.enabled = true;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
    }

    /// <summary>Bounds of every mesh under <paramref name="root"/>, in the root's own space.</summary>
    private static bool MeasureLocal(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        Matrix4x4 toRoot = root.worldToLocalMatrix;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = null;
            if (r is MeshRenderer)
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                mesh = f != null ? f.sharedMesh : null;
            }
            else if (r is SkinnedMeshRenderer skinned)
                mesh = skinned.sharedMesh;
            if (mesh == null)
                continue;

            Bounds mb = mesh.bounds;
            Matrix4x4 m = toRoot * r.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                else bounds.Encapsulate(p);
            }
        }
        return any && bounds.size.sqrMagnitude > 0f;
    }

    private void DestroyShieldVisual()
    {
        if (shieldVisual != null)
            Destroy(shieldVisual);
        shieldVisual = null;
    }
}
