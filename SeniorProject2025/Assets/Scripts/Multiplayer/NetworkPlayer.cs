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
public partial class NetworkPlayer : NetworkBehaviour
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
    public readonly NetworkVariable<bool> InShop = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<int> Level = new NetworkVariable<int>(
        1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<bool> InCity = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<bool> InCar = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // How fast the owner is really moving (m/s), for the walk/run animation. Working it out from the
    // smoothed network position on each machine made the animation flicker.
    public readonly NetworkVariable<float> MoveSpeed = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Weapon in hand (FPShooting.WeaponType as a byte) and whether the player is dead / respawning
    public readonly NetworkVariable<byte> Weapon = new NetworkVariable<byte>(
        (byte)FPShooting.WeaponType.None, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<bool> IsDead = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Friendly fire damage per hit, multiplied by the shooter's weapon upgrade level (1x - 4x).
    // Players have 200 HP: 4-10 gunshots or 4-14 baton hits to take a teammate down.
    public const float FriendlyGunDamage = 20f;
    public const float FriendlyBatonDamage = 15f;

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
    private Transform leftFoot, rightFoot, hips;
    private bool sizeApplied;
    private int animatedFrames;

    // Smoothing reset after spawning in / teleporting (see NetworkPlayerReset)
    private const float ResetDelay = 0.5f;
    private float resetAt = -1f;
    private Vector3 lastPosition;
    private bool hasLastPosition;

    // Feet kept on the ground locally (see KeepFeetOnGround)
    private float bodyBaseY;
    private bool bodyBaseSet;
    private const float GroundLookUp = 0.5f;    // ray starts this far above the synced feet
    private const float GroundMaxGap = 0.4f;    // further than this from the ground = jumping/falling
    private static readonly RaycastHit[] groundHits = new RaycastHit[8];

    // Proportions of a standing person, as a fraction of their height
    private const float HeadBoneToFootBone = 0.845f; // head bone (base of skull) above the ankle bones
    private const float AnkleHeight = 0.045f;        // ankle bones above the ground
    private float bodyHeight;

    private float smoothedSpeed;
    private bool bodyVisible;
    private ShadowCastingMode currentShadowMode = (ShadowCastingMode)(-1);

    public Animator BodyAnimator => bodyAnimator;
    public bool IsBodyVisible => bodyVisible;
    public NetworkPlayerCombat Combat { get; private set; }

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
                return headBone.position + Vector3.up * (nameplateGap + 0.07f * bodyHeight);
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
        Combat = GetComponent<NetworkPlayerCombat>();
        bodyHeight = 2f;
        if (bodyAnimator != null && bodyAnimator.isHuman)
        {
            headBone = bodyAnimator.GetBoneTransform(HumanBodyBones.Head);
            leftFoot = bodyAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = bodyAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
            hips = bodyAnimator.GetBoneTransform(HumanBodyBones.Hips);
        }
        if (bodyAnimator != null)
            bodyAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // bones must move even while hidden, to measure them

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
            CoopRoster.Ensure(); // hold P / pause: room code and player list
            Bounty.Ensure();     // bounty banner at the top of the screen
            CashBags.Ensure();   // crime cash on the ground
            CoinFlip.Ensure();   // coin-flip bets
            ChatBox.Ensure();    // text chat (T)
        }
        else
        {
            // Others are not "the Player": crime triggers, car doors etc. only react to your own rig
            gameObject.tag = "Untagged";
        }

        PlayerName.OnValueChanged += OnNameChanged;
        Blocking.OnValueChanged += OnBlockingChanged;
        RosterChanged?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        if (Local == this)
            Local = null;

        PlayerName.OnValueChanged -= OnNameChanged;
        Blocking.OnValueChanged -= OnBlockingChanged;
        DestroyShieldVisual();

        if (nameplate != null)
            Destroy(nameplate.gameObject);
        if (mapMarker != null)
            Destroy(mapMarker.gameObject);
        DestroyRemoteCar();

        RosterChanged?.Invoke();
    }

    private void OnNameChanged(FixedString32Bytes previous, FixedString32Bytes current)
    {
        RosterChanged?.Invoke();
    }

    // After the Animator has posed the skeleton this frame
    void LateUpdate()
    {
        if (IsSpawned && !sizeApplied)
            ApplySize();
        if (IsSpawned && sizeApplied && !IsOwner)
        {
            KeepFeetOnGround();
            CounterTwistChest();
        }
    }

    /// <summary>
    /// Each machine puts a teammate's feet on the ground it sees under them, instead of trusting
    /// the synced height exactly. The synced height could drift up and down by a few centimetres on
    /// a player who was standing still, which showed as the body bobbing. Only the visible body moves;
    /// jumps and falls (more than <see cref="GroundMaxGap"/> off the ground) use the synced height.
    /// </summary>
    private void KeepFeetOnGround()
    {
        if (body == null)
            return;
        if (!bodyBaseSet)
        {
            bodyBaseY = body.localPosition.y;
            bodyBaseSet = true;
        }

        float offset = 0f;
        Vector3 feet = transform.position;
        int count = Physics.RaycastNonAlloc(feet + Vector3.up * GroundLookUp, Vector3.down, groundHits,
            GroundLookUp + GroundMaxGap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider c = groundHits[i].collider;
            // Skip players: this body, other teammates and your own first-person rig
            if (c == null || c.GetComponentInParent<NetworkPlayer>() != null || c is CharacterController
                || c.transform.IsChildOf(transform))
                continue;
            if (groundHits[i].distance < best)
            {
                best = groundHits[i].distance;
                offset = groundHits[i].point.y - feet.y;
            }
        }

        Vector3 local = body.localPosition;
        float wanted = bodyBaseY + offset / Mathf.Max(0.0001f, transform.lossyScale.y);
        if (!Mathf.Approximately(local.y, wanted))
        {
            local.y = wanted;
            body.localPosition = local;
        }
    }

    void Update()
    {
        if (!IsSpawned)
            return;

        if (IsOwner)
        {
            FollowLocalRig();
            if (IsServer)
                EnemySync.HostTick(); // host: send the shared enemies' positions
            SyncOwnCar();
            SyncOwnLook();
            SyncOwnShield();
        }
        else
        {
            UpdateRemoteCar();
        }

        WatchForTeleport();

        UpdateVisibility();
        UpdateLook();
        UpdateShield();
        UpdateAnimation();
        UpdateMapMarker();
    }

    // A spawn or a long jump (entering the city, respawning) could leave Netcode's smoothing in a
    // state that kept nudging the height up and down. Turning the object off and on for a frame
    // clears it, so do that shortly after each jump, on every machine.
    private void WatchForTeleport()
    {
        Vector3 position = transform.position;
        if (hasLastPosition && (position - lastPosition).sqrMagnitude > TeleportDistance * TeleportDistance)
            ScheduleReset();
        lastPosition = position;
        hasLastPosition = true;

        // Getting back up without a teleport (a teammate's revive): the dead pose left the body
        // floating, so reset it the same way
        bool dead = IsDead.Value;
        if (wasDead && !dead)
            ScheduleReset();
        wasDead = dead;

        if (resetAt >= 0f && Time.time >= resetAt)
        {
            resetAt = -1f;
            NetworkPlayerReset.Toggle(gameObject);
        }
    }

    private bool wasDead;

    private void ScheduleReset()
    {
        resetAt = Time.time + ResetDelay;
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
        SetIfChanged(InShop, OnlineOverlay.IsOpen); // in a shop or casino game: still visible, but can't be hurt
        SetIfChanged(IsDev, DevTag.On);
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
        {
            SetIfChanged(Credits, data.credits);
            SetIfChanged(Level, data.level);
        }

        SetIfChanged(InCar, LocalPlayer.IsInCar);

        FPShooting shooting = LocalPlayer.Shooting;
        if (shooting != null)
            SetIfChanged(Weapon, (byte)shooting.currentWeapon);
        if (stats != null)
            SetIfChanged(IsDead, stats.isRespawning);

        // Real movement speed from the CharacterController (not the camera bob or network smoothing)
        // Only while the player is actually pressing a move key: standing still, the rig's
        // Rigidbody and CharacterController nudge each other, and that noise read as a little
        // walking speed, which blended the walk cycle into the idle (the idle "bob")
        float speed = 0f;
        FPController mover = LocalPlayer.Controller;
        bool tryingToMove = mover == null || mover.moveDirection.sqrMagnitude > 0.01f;
        if (tryingToMove && rigController != null && rigController.enabled && !LocalPlayer.IsInCar)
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

    // ---------------------------------------------------------------- Combat helpers (called by FPShooting)

    /// <summary>True if this collider belongs to another player's body.</summary>
    public static bool IsTeammate(Collider col)
    {
        if (col == null || !MultiplayerSession.IsOnline)
            return false;
        NetworkPlayer p = col.GetComponentInParent<NetworkPlayer>();
        return p != null && !p.IsOwner;
    }

    /// <summary>Your shot or baton hit a teammate: damage them on their machine. Returns true if it did.</summary>
    public static bool TryHitTeammate(Collider col, float damage)
    {
        if (!IsTeammate(col))
            return false;
        NetworkPlayer target = col.GetComponentInParent<NetworkPlayer>();
        if (target.IsDead.Value || target.InShop.Value || target.Combat == null)
            return true; // still counts as hitting them, so the bullet doesn't pass through (in a shop: immune)
        target.Combat.HitRpc(damage);
        return true;
    }

    public static void ReportLocalShot(bool hit, Vector3 point, Vector3 normal, Vector3 missEnd)
    {
        if (Local != null && Local.Combat != null && Local.IsSpawned)
            Local.Combat.ShotRpc(hit ? point : missEnd, hit, normal);
    }

    public static void ReportLocalMelee()
    {
        if (Local != null && Local.Combat != null && Local.IsSpawned)
            Local.Combat.MeleeRpc();
    }

    // ---------------------------------------------------------------- Everyone

    /// <summary>
    /// Sizes and places the body from its actual skeleton, once it's standing in its idle pose:
    /// scaled to the player's capsule height (about as tall as the city NPCs), feet on the ground at
    /// this object's origin and hips centred over it. The model's own pivot and import scale are
    /// unreliable (its pivot is 2.6 m off to one side), so they're ignored.
    /// </summary>
    private void ApplySize()
    {
        FPController controller = LocalPlayer.Controller;
        if (controller == null || body == null)
            return;

        // Let the Animator pose the skeleton for a couple of frames first
        if (++animatedFrames < 3)
            return;

        CharacterController cc = controller.GetComponent<CharacterController>();
        float capsuleHeight = cc != null ? cc.height * controller.transform.lossyScale.y : 2f;
        bodyHeight = Mathf.Clamp(capsuleHeight * heightMultiplier, 1.2f, 4f);
        sizeApplied = true;

        if (headBone == null || leftFoot == null || rightFoot == null || hips == null)
            return; // not Humanoid: leave the model as imported

        // Measure in this object's local space (it only ever rotates around Y)
        Vector3 head = transform.InverseTransformPoint(headBone.position);
        Vector3 lFoot = transform.InverseTransformPoint(leftFoot.position);
        Vector3 rFoot = transform.InverseTransformPoint(rightFoot.position);
        Vector3 hip = transform.InverseTransformPoint(hips.position);
        float footY = Mathf.Min(lFoot.y, rFoot.y);

        float measured = head.y - footY;
        if (measured < 0.01f)
            return;

        float factor = bodyHeight * HeadBoneToFootBone / measured;

        // Scale about the body's pivot, then work out where the feet and hips end up
        Vector3 pivot = body.localPosition;
        body.localScale *= factor;
        Vector3 scaledFoot = pivot + (new Vector3(0f, footY, 0f) - new Vector3(0f, pivot.y, 0f)) * factor;
        Vector3 scaledHip = pivot + (hip - pivot) * factor;

        body.localPosition = new Vector3(
            pivot.x - scaledHip.x,
            pivot.y - (scaledFoot.y - AnkleHeight * bodyHeight),
            pivot.z - scaledHip.z);

        foreach (Collider col in colliders)
        {
            if (col is CapsuleCollider capsule)
            {
                capsule.height = bodyHeight;
                capsule.radius = 0.2f * bodyHeight;
                capsule.center = new Vector3(0f, bodyHeight * 0.5f, 0f);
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
            if (show)
                ScheduleReset(); // just arrived in the city
            foreach (Renderer r in bodyRenderers)
                if (r != null) r.enabled = show;

        }

        // Teammates are solid and can be shot, except while dead
        if (!IsOwner)
        {
            bool solid = show && !IsDead.Value;
            foreach (Collider col in colliders)
                if (col.enabled != solid)
                    col.enabled = solid;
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
        if (MoveSpeed.Value == 0f && smoothedSpeed < 0.05f)
            smoothedSpeed = 0f; // settle on the pure idle instead of a sliver of walk

        // The blend tree's walk and run clips sit at 4.5 and 9; you walk at 5 and sprint at 10.
        // Scaled to match, walking plays the pure walk and sprinting the pure run (no in-between shuffle).
        if (bodyAnimator != null && bodyAnimator.isActiveAndEnabled && bodyAnimator.runtimeAnimatorController != null)
            bodyAnimator.SetFloat(SpeedHash, smoothedSpeed * AnimSpeedScale);

        if (!IsOwner)
            UpdateLegTwist(dt);
    }

    // ---------------------------------------------------------------- Strafing
    // There's only a forward walk/run, so a teammate strafing used to walk forward while sliding
    // sideways. Their legs now turn toward where they're going (up to 50 degrees) while the chest
    // turns back toward where they're aiming.

    private const float AnimSpeedScale = 0.9f;
    private const float MaxLegTwist = 50f;
    private const float TwistSharpness = 8f;
    private const float ChestCounterTwist = 0.75f;

    private Vector3 lastTwistPosition;
    private Vector3 moveDirection;
    private float legTwist;
    private Quaternion bodyBaseRotation;
    private bool bodyRotationSet;
    private Transform spineBone;

    private void UpdateLegTwist(float dt)
    {
        if (body == null || dt <= 0f)
            return;
        if (!bodyRotationSet)
        {
            bodyBaseRotation = body.localRotation;
            bodyRotationSet = true;
            lastTwistPosition = transform.position;
            if (bodyAnimator != null && bodyAnimator.isHuman)
                spineBone = bodyAnimator.GetBoneTransform(HumanBodyBones.Spine);
        }

        Vector3 delta = transform.position - lastTwistPosition;
        lastTwistPosition = transform.position;
        delta.y = 0f;
        if (delta.sqrMagnitude > 0.0001f)
            moveDirection = Vector3.Lerp(moveDirection, delta.normalized, 1f - Mathf.Exp(-10f * dt));

        float target = 0f;
        if (MoveSpeed.Value > 0f && moveDirection.sqrMagnitude > 0.01f && !InCar.Value && !IsDead.Value)
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            float angle = Vector3.SignedAngle(forward, moveDirection, Vector3.up);
            if (Mathf.Abs(angle) <= 110f)
                target = Mathf.Clamp(angle, -MaxLegTwist, MaxLegTwist); // sideways: turn into it
            // (backwards: keep facing forward)
        }
        legTwist = Mathf.LerpAngle(legTwist, target, 1f - Mathf.Exp(-TwistSharpness * dt));
        body.localRotation = bodyBaseRotation * Quaternion.Euler(0f, legTwist, 0f);
    }

    // After the Animator: turn the chest back toward where they're aiming
    private void CounterTwistChest()
    {
        if (spineBone != null && Mathf.Abs(legTwist) > 0.5f)
            spineBone.rotation = Quaternion.AngleAxis(-legTwist * ChestCounterTwist, Vector3.up) * spineBone.rotation;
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
