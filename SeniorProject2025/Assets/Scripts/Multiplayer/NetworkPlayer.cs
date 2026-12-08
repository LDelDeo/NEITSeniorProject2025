using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One per connected player: the body other people see.
///
/// The owner doesn't drive this with input. It copies the position and facing of its local
/// first-person rig (see <see cref="LocalPlayer"/>) every frame, and an owner-authority
/// NetworkTransform sends that to everyone else. Name, health, money and "in car" are owner-written
/// NetworkVariables, read by the nameplate.
///
/// On your own machine your body only casts a shadow (you still see your first-person arms).
/// Everyone else's body is fully visible, animated from how fast it's moving, and has a
/// nameplate and a map marker.
/// </summary>
[RequireComponent(typeof(NetworkObject))]
public class NetworkPlayer : NetworkBehaviour
{
    /// <summary>Every spawned player, including yours. Order is spawn order.</summary>
    public static readonly List<NetworkPlayer> All = new List<NetworkPlayer>();

    /// <summary>Your own player object, once spawned.</summary>
    public static NetworkPlayer Local { get; private set; }

    public static event Action RosterChanged;

    // One colour per slot, used for the map marker and the name
    public static readonly Color[] SlotColors =
    {
        new Color(0.30f, 0.62f, 1.00f), // blue (host)
        new Color(0.35f, 0.90f, 0.40f), // green
        new Color(1.00f, 0.65f, 0.20f), // orange
        new Color(0.85f, 0.45f, 1.00f), // purple
    };

    [Header("Body")]
    [Tooltip("The officer model (child object). Hidden for the owner except for its shadow.")]
    [SerializeField] private Transform body;
    [SerializeField] private Animator bodyAnimator;

    [Header("Animation")]
    [Tooltip("Speed (m/s) is smoothed so network jitter doesn't flicker between idle and walk")]
    [SerializeField] private float speedSmoothing = 10f;

    [Header("Size")]
    [Tooltip("Height the setup tool scaled the body to. Used to work out the in-game scale.")]
    [SerializeField] private float designHeight = 1.8f;
    [Tooltip("Body height as a multiple of the player's capsule height (2 m). 1.02 matches the city NPCs (~2.05 m).")]
    [SerializeField] private float heightMultiplier = 1.02f;

    [Header("Nameplate")]
    [Tooltip("Gap between the top of the head and the nameplate")]
    [SerializeField] private float nameplateGap = 0.45f;

    // Owner writes, everyone reads
    public readonly NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<int> Health = new NetworkVariable<int>(
        200, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<int> MaxHealth = new NetworkVariable<int>(
        200, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<int> Credits = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<bool> InCity = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<bool> InCar = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // How fast the owner is really moving (m/s), for the walk/run animation. Working it out from the
    // smoothed network position on each machine made the animation flicker.
    public readonly NetworkVariable<float> MoveSpeed = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Only resend the speed when it changes this much
    private const float SpeedSendStep = 0.25f;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");

    // Jumps bigger than this (respawn, leaving the car) snap instead of sliding across the map
    private const float TeleportDistance = 8f;
    // Movement smaller than this (metres) is treated as standing still
    private const float StillDeadband = 0.01f;
    // Snap the feet to ground that's at most this far below the controller's bottom
    private const float GroundSnapDistance = 0.3f;

    private Renderer[] bodyRenderers;
    private Collider[] colliders;
    private NetworkTransform networkTransform;
    private CharacterController rigController;
    private PlayerNameplate nameplate;
    private RemoteMapMarker mapMarker;

    private Transform headBone;
    private bool sizeApplied;
    private float bodyHeight;

    private float smoothedSpeed;
    private bool bodyVisible;
    private ShadowCastingMode currentShadowMode = (ShadowCastingMode)(-1);

    public string DisplayName
    {
        get
        {
            string n = PlayerName.Value.ToString();
            return string.IsNullOrEmpty(n) ? "Officer " + (OwnerClientId + 1) : n;
        }
    }

    /// <summary>World position for the nameplate: just above the head bone, so it's centred over the head.</summary>
    public Vector3 NameplatePosition
    {
        get
        {
            if (headBone != null)
                return headBone.position + Vector3.up * (nameplateGap + 0.12f * bodyHeight / designHeight);
            return transform.position + Vector3.up * (bodyHeight + nameplateGap);
        }
    }

    public int Slot => (int)(OwnerClientId % (ulong)SlotColors.Length);
    public Color SlotColor => SlotColors[Slot];

    void Awake()
    {
        networkTransform = GetComponent<NetworkTransform>();
        if (body == null && transform.childCount > 0)
            body = transform.GetChild(0);
        if (bodyAnimator == null)
            bodyAnimator = GetComponentInChildren<Animator>();

        bodyRenderers = body != null ? body.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        colliders = GetComponents<Collider>();
        bodyHeight = designHeight;
        if (bodyAnimator != null && bodyAnimator.isHuman)
            headBone = bodyAnimator.GetBoneTransform(HumanBodyBones.Head);

        // Start hidden; UpdateVisibility shows the body once this player is in the city
        bodyVisible = false;
        foreach (Renderer r in bodyRenderers)
            r.enabled = false;
        foreach (Collider col in colliders)
            col.enabled = false;
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        gameObject.name = "NetworkPlayer " + OwnerClientId;

        if (IsOwner)
        {
            // Your own collider stays off: it would block your own first-person CharacterController
            Local = this;
        }
        else
        {
            // Others are not "the Player": crime triggers, car doors etc. only react to your own rig
            gameObject.tag = "Untagged";
        }

        PlayerName.OnValueChanged += OnNameChanged;
        RosterChanged?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        if (Local == this)
            Local = null;

        PlayerName.OnValueChanged -= OnNameChanged;

        if (nameplate != null)
            Destroy(nameplate.gameObject);
        if (mapMarker != null)
            Destroy(mapMarker.gameObject);

        RosterChanged?.Invoke();
    }

    private void OnNameChanged(FixedString32Bytes previous, FixedString32Bytes current)
    {
        RosterChanged?.Invoke();
    }

    void Update()
    {
        if (!IsSpawned)
            return;

        if (IsOwner)
            FollowLocalRig();

        if (!sizeApplied)
            ApplySize();

        UpdateVisibility();
        UpdateAnimation();
        UpdateMapMarker();
    }

    // ---------------------------------------------------------------- Owner

    private void FollowLocalRig()
    {
        // Name (cheap to check; only sent when it changes)
        string wanted = MultiplayerSession.PlayerName;
        if (PlayerName.Value.ToString() != wanted)
            PlayerName.Value = new FixedString32Bytes(wanted);

        Transform rig = LocalPlayer.Transform;
        SetIfChanged(InCity, rig != null);
        if (rig == null)
            return;

        // The rig's pivot is in the middle of its capsule; the body's pivot is at its feet
        if (rigController == null || rigController.transform != rig)
            rigController = rig.GetComponent<CharacterController>();

        Vector3 feet = FindFeet(rig);
        Quaternion facing = Quaternion.Euler(0f, rig.eulerAngles.y, 0f);

        if ((feet - transform.position).sqrMagnitude > TeleportDistance * TeleportDistance && networkTransform != null)
        {
            networkTransform.Teleport(feet, facing, transform.localScale);
        }
        else
        {
            // Ignore sub-centimetre wobble (the rig's physics settling while standing still),
            // so a still player stays still for everyone instead of jittering
            Vector3 delta = feet - transform.position;
            bool moved = delta.x * delta.x + delta.z * delta.z > StillDeadband * StillDeadband
                         || Mathf.Abs(delta.y) > StillDeadband;
            bool turned = Quaternion.Angle(facing, transform.rotation) > 0.5f;

            if (moved && turned)
                transform.SetPositionAndRotation(feet, facing);
            else if (moved)
                transform.position = feet;
            else if (turned)
                transform.rotation = facing;
        }

        PlayerStats stats = LocalPlayer.Stats;
        if (stats != null)
        {
            SetIfChanged(Health, Mathf.CeilToInt(Mathf.Max(0f, stats.health)));
            SetIfChanged(MaxHealth, Mathf.CeilToInt(stats.maxHealth));
        }

        PlayerData data = LocalPlayer.Data;
        if (data != null)
            SetIfChanged(Credits, data.credits);

        SetIfChanged(InCar, LocalPlayer.IsInCar);

        // Real movement speed from the CharacterController (not the camera bob or network smoothing)
        float speed = 0f;
        if (rigController != null && rigController.enabled && !LocalPlayer.IsInCar)
        {
            Vector3 v = rigController.velocity;
            v.y = 0f;
            speed = v.magnitude;
            if (speed < 0.3f)
                speed = 0f; // physics settling, not walking
        }
        if (Mathf.Abs(speed - MoveSpeed.Value) >= SpeedSendStep || (speed == 0f && MoveSpeed.Value != 0f))
            MoveSpeed.Value = speed;
    }

    private static void SetIfChanged<T>(NetworkVariable<T> variable, T value) where T : IEquatable<T>
    {
        if (!variable.Value.Equals(value))
            variable.Value = value;
    }

    // Feet = the ground under the rig. The CharacterController floats a little above the ground
    // (its skin width), which made the body hover, so snap to the ground when it's close.
    private Vector3 FindFeet(Transform rig)
    {
        if (rigController == null)
            return rig.position;

        Vector3 bottom = rig.TransformPoint(rigController.center - Vector3.up * (rigController.height * 0.5f));
        Vector3 center = rig.TransformPoint(rigController.center);

        FPController fp = LocalPlayer.Controller;
        int mask = fp != null && fp.groundMask.value != 0 ? fp.groundMask.value : Physics.DefaultRaycastLayers;
        float reach = (center.y - bottom.y) + GroundSnapDistance;

        // Starts inside the player's own capsule, so it doesn't hit it
        if (Physics.Raycast(center, Vector3.down, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore))
            bottom.y = hit.point.y;

        return bottom;
    }

    // ---------------------------------------------------------------- Everyone

    /// <summary>
    /// Scales the body to the first-person player's capsule (2 m tall), which is also about the size
    /// of the city's human NPCs. Every machine runs the same rig, so each one works this out locally.
    /// </summary>
    private void ApplySize()
    {
        FPController controller = LocalPlayer.Controller;
        if (controller == null || body == null)
            return;

        CharacterController cc = controller.GetComponent<CharacterController>();
        if (cc == null)
            return;

        float capsuleHeight = cc.height * controller.transform.lossyScale.y;
        if (capsuleHeight < 0.5f)
            return;

        sizeApplied = true;
        bodyHeight = Mathf.Clamp(capsuleHeight * heightMultiplier, 1.2f, 4f);
        float scale = bodyHeight / designHeight;

        body.localScale *= scale;
        body.localPosition *= scale;

        foreach (Collider col in colliders)
        {
            if (col is CapsuleCollider capsule)
            {
                capsule.height *= scale;
                capsule.radius *= scale;
                capsule.center *= scale;
            }
        }
    }

    private void UpdateVisibility()
    {
        // Hidden in the menu (players spawn as soon as they join the room) and while driving,
        // since the cop car itself isn't shared until a later phase
        // and while we're not in the city ourselves.
        bool show = InCity.Value && !InCar.Value && (IsOwner || LocalPlayer.Transform != null);

        if (show != bodyVisible)
        {
            bodyVisible = show;
            foreach (Renderer r in bodyRenderers)
                if (r != null) r.enabled = show;

            if (!IsOwner)
                foreach (Collider col in colliders)
                    col.enabled = show;
        }

        // Owner: shadow only, so you don't see the inside of your own head
        ShadowCastingMode mode = IsOwner ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        if (mode != currentShadowMode)
        {
            currentShadowMode = mode;
            foreach (Renderer r in bodyRenderers)
                if (r != null) r.shadowCastingMode = mode;
        }

        // Created lazily: the nameplate lives in the current scene, so it goes away on a scene change
        if (!IsOwner && show && nameplate == null)
            nameplate = PlayerNameplate.Create(this);
        if (nameplate != null && nameplate.gameObject.activeSelf != show)
            nameplate.gameObject.SetActive(show);
    }

    private void UpdateAnimation()
    {
        float dt = Time.deltaTime;
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, MoveSpeed.Value, 1f - Mathf.Exp(-speedSmoothing * dt));

        if (bodyAnimator != null && bodyAnimator.isActiveAndEnabled && bodyAnimator.runtimeAnimatorController != null)
            bodyAnimator.SetFloat(SpeedHash, smoothedSpeed);
    }

    private void UpdateMapMarker()
    {
        if (IsOwner)
            return; // your own marker is the original one in the scene

        if (!InCity.Value || LocalPlayer.Map == null)
        {
            if (mapMarker != null)
                mapMarker.gameObject.SetActive(false);
            return;
        }

        if (mapMarker == null)
            mapMarker = RemoteMapMarker.Create(this);
        else if (!mapMarker.gameObject.activeSelf)
            mapMarker.gameObject.SetActive(true);
    }
}
