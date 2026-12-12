using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class FPController : MonoBehaviour
{
    [Header("Script Grabs")]
    public FPShooting fpShooting;


    [Header("Movement Settings")]
    public float moveSpeed = 5f;
    public float sprintSpeed = 10f;
    public float mouseSensitivity = 2f;
    private const float PadLookSpeed = 100f; // x sensitivity (2) = 200 degrees a second
    public float gravity = -9.81f;
    public float gravityMultiplier = 1.5f;
    public float jumpHeight = 1.5f;
    public bool isMoving;
    public bool isSprinting = false;
    private float walkSpeed;


    [Header("Camera Settings")]
    public Transform cameraTransform;
    public Transform groundCheck;
    public float groundDistance = 0.4f;
    public LayerMask groundMask;

    [Header("Bobbing")]
    public float bobAmount = 0.05f;
    public float bobSpeed = 6f;
    public float currentBobSpeed = 6f;
    public float sprintBobSpeed = 8f;


    private float bobTimer = 0f;
    private Vector3 cameraStartPos;

    [Header("Side Sway")]
    public float swayAmount = 0.05f;
    public float swaySpeed = 6f;
    public float currentSwaySpeed = 6f;
    public float sprintSwaySpeed = 8f;

    public CharacterController controller;
    private float verticalVelocity;
    private float xRotation = 0f;
    public bool isGrounded;

    public Vector3 moveDirection;

    /// <summary>Ignore mouse and keyboard but keep gravity and ground contact (online pause menu).</summary>
    private static bool pauseBlocked;
    /// <summary>Movement and look keys ignored (paused, or typing in the co-op chat).</summary>
    public static bool InputBlocked
    {
        get => pauseBlocked || ChatBox.IsTyping;
        set => pauseBlocked = value;
    }

    private Rigidbody body;

    [Header("Offsets")]
    public Vector3 bobAndSwayOffset = Vector3.zero;
    public Vector3 externalShakeOffset = Vector3.zero;

    void Awake()
    {
        LocalPlayer.Register(this);
    }

    void Start()
    {
        fpShooting = LocalPlayer.Shooting;
        controller = GetComponent<CharacterController>();
        body = GetComponent<Rigidbody>();
        InputBlocked = false; // a static, so don't carry a paused state into a newly loaded scene
        Cursor.lockState = CursorLockMode.Locked;

        mouseSensitivity = GameSave.GetFloat("Sensitivity", 2f);

        walkSpeed = moveSpeed;
        // Race (co-op only): elves and goblins are quicker on their feet, orcs slower
        ApplyRaceSpeed();

        if (cameraTransform != null)
            cameraStartPos = cameraTransform.localPosition;
    }

    // The race speed boost only counts online, so it's checked again if you go online or offline
    private float raceSpeed = 1f;

    private void ApplyRaceSpeed()
    {
        float want = Races.ActiveSpeedMultiplier;
        if (Mathf.Approximately(want, raceSpeed))
            return;
        float k = want / raceSpeed;
        raceSpeed = want;
        sprintSpeed *= k;
        walkSpeed *= k;
        moveSpeed = isSprinting ? sprintSpeed : walkSpeed;
    }

    void Update()
    {
        ApplyRaceSpeed();
        GroundCheck();
        HandleMouseLook();
        HandleMovement();
        HandleCameraEffects();
        HandleSprint();
    }
    public void UpdateSensitivityFromPrefs()
    {
        mouseSensitivity = GameSave.GetFloat("Sensitivity", 2f);
    }


    // Stepping up a curb lifts the small ground check off the ground for a moment, which stopped the
    // head bob and gun sway (looked like sliding). The controller's own contact counts too, and a
    // short grace time covers the step itself.
    private const float GroundedGrace = 0.25f;
    private float lastGroundedTime = -10f;

    void GroundCheck()
    {
        bool touching = Physics.CheckSphere(groundCheck.position, groundDistance, groundMask)
                        || (controller != null && controller.isGrounded);
        if (touching)
            lastGroundedTime = Time.time;
        isGrounded = touching || (Time.time - lastGroundedTime < GroundedGrace && verticalVelocity <= 0f);
    }


    void HandleMouseLook()
    {
        if (InputBlocked)
            return;

        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;
        // Controller right stick: about 200 degrees a second at full tilt (scaled by the same sensitivity)
        Vector2 pad = GameInput.PadLook;
        mouseX += pad.x * PadLookSpeed * mouseSensitivity * Time.deltaTime;
        mouseY += pad.y * PadLookSpeed * mouseSensitivity * Time.deltaTime;
        if (GameSettings.On(GameSettings.InvertY))
            mouseY = -mouseY;

        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -90f, 90f);
        
        cameraTransform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        transform.Rotate(Vector3.up * mouseX);
    }

    void HandleMovement()
    {
        float moveX = InputBlocked ? 0f : GameInput.MoveX;
        float moveZ = InputBlocked ? 0f : GameInput.MoveZ;

        Vector3 inputDirection = Vector3.ClampMagnitude(new Vector3(moveX, 0f, moveZ), 1f); // a half-tilted stick walks slower
        Vector3 worldDirection = transform.TransformDirection(inputDirection);

        moveDirection = worldDirection;

        verticalVelocity += gravity * gravityMultiplier * Time.deltaTime;

        // Jump
        if (controller.isGrounded)
        {
            if (verticalVelocity < 0f)
                verticalVelocity = -2f; // Keeps the controller pressed onto the ground

            if (!InputBlocked && GameInput.Down(GameAction.Jump))
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        Vector3 velocity = moveDirection * moveSpeed;
        velocity.y = verticalVelocity;

        controller.Move(velocity * Time.deltaTime);
    }


    void HandleCameraEffects()
    {
        isMoving = moveDirection.magnitude > 0.1f && isGrounded;

        if (isMoving)
        {
            bobTimer = Mathf.Repeat(bobTimer + Time.deltaTime * currentBobSpeed, Mathf.PI * 2f);
            float wave = Mathf.Sin(bobTimer);
            bobAndSwayOffset = new Vector3(wave * swayAmount, wave * bobAmount, 0f);
            if (!GameSettings.On(GameSettings.HeadBob))
                bobAndSwayOffset = Vector3.zero;
        }
        else
        {
            bobTimer = 0f;
            bobAndSwayOffset = Vector3.zero;
        }

        cameraTransform.localPosition = Vector3.Lerp(
            cameraTransform.localPosition,
            cameraStartPos + bobAndSwayOffset + externalShakeOffset,
            Time.deltaTime * currentSwaySpeed
        );
    }



    private static readonly int IsSprintingHash = Animator.StringToHash("IsSprintingBool");

    void HandleSprint()
    {
        if (InputBlocked)
        {
            if (isSprinting)
                SetSprintValues(false);
        }
        else if (GameInput.Down(GameAction.Sprint) && !isSprinting)
            SetSprintValues(true);
        else if (isSprinting && (Input.GetKeyUp(GameInput.Key(GameAction.Sprint))
                 || (GameInput.UsingGamepad && new Vector2(GameInput.MoveX, GameInput.MoveZ).sqrMagnitude < 0.04f)))
            SetSprintValues(false); // keyboard: let go of the key; controller: L3 sprints until you stop

        // Keep the gun animator in sync with the actual sprint state every frame.
        // Before, the bool was only set on the Shift key-down, and skipped if the gun was still in its
        // "Sprinting" state; switching weapons also reset it. Either way the gun dropped out of the
        // sprint sway while the player kept sprinting, which looked like sliding.
        Animator gunAnim = fpShooting.gunAnim;
        if (gunAnim == null || !gunAnim.isActiveAndEnabled)
            return;

        gunAnim.applyRootMotion = false;
        if (gunAnim.GetBool(IsSprintingHash) != isSprinting)
            gunAnim.SetBool(IsSprintingHash, isSprinting);
    }

    private void SetSprintValues(bool sprinting)
    {
        isSprinting = sprinting;
        currentBobSpeed = sprinting ? sprintBobSpeed : bobSpeed;
        currentSwaySpeed = sprinting ? sprintSwaySpeed : swaySpeed;
        moveSpeed = sprinting ? sprintSpeed : walkSpeed;
    }

    public void ResetSprint()
    {
        // OnDisable can run before Start, so fall back to the inspector walk speed
        if (walkSpeed <= 0f)
            walkSpeed = moveSpeed;

        SetSprintValues(false);

        if (fpShooting != null && fpShooting.gunAnim != null)
            fpShooting.gunAnim.SetBool("IsSprintingBool", false);
    }

    // Held still while movement is off (frozenBody), then given back as it was
    private bool frozenBody;

    void OnEnable()
    {
        if (frozenBody && body != null)
        {
            body.isKinematic = false;
            frozenBody = false;
        }
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null)
            cc.enabled = true;
    }

    void OnDisable()
    {
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null)
        {
            ResetSprint();
            cc.enabled = false;
        }

        // Without the CharacterController the Rigidbody takes over; drop any leftover speed so the
        // player doesn't drift while a crime screen or minigame has movement turned off
        if (body == null)
            body = GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            // ... and keep it from sliding down a slope on its own (writing a ticket on a hill)
            body.isKinematic = true;
            frozenBody = true;
        }
    }
}
