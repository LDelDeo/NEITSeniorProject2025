using UnityEngine;
using TMPro;

public class CarController : MonoBehaviour
{
    public float horizontalInput, verticalInput;
    public float currentSteerAngle, currentbreakForce;
    private bool isBreaking;
    private bool held; // hands off the wheel: the car rolls to a stop

    /// <summary>
    /// The crime results card or the pause menu is up: let go of the pedals and gently brake.
    /// (Turning this script off instead left the last motor torque on the wheels, so the car kept
    /// accelerating behind the card.)
    /// </summary>
    public static bool HoldCars => CrimeStoppedCard.AnyOpen || PauseMenu.IsPausedNow;
    private const float HoldBrakeShare = 0.35f;

    private EnterCarScript enterCarScript;

    [Header("Car Settings")]
    [SerializeField] public float motorForce = 5000f;
    [SerializeField] public float breakForce = 1500f;
    [SerializeField] public float maxSteerAngle = 28f;
    [SerializeField] public float decelerationSpeed = 2.5f;
    [SerializeField] private float maxSpeed = 18f; // ~39 mph
    [SerializeField] private float downforce = 100f;
    [SerializeField] public Rigidbody rb;

    [Header("Engine Audio")]
    [SerializeField] public AudioSource engineAudioSource;
    [SerializeField] private float minPitch = 0.8f;
    [SerializeField] private float maxPitch = 2.0f;
    private bool engineWasPlaying = false;
    private float currentPitch = 1f;

    [Header("Wheel Colliders")]
    [SerializeField] public WheelCollider frontLeftWheelCollider, frontRightWheelCollider;
    [SerializeField] public WheelCollider rearLeftWheelCollider, rearRightWheelCollider;

    [Header("Wheel Transforms")]
    [SerializeField] private Transform frontLeftWheelTransform, frontRightWheelTransform;
    [SerializeField] private Transform rearLeftWheelTransform, rearRightWheelTransform;

    /// <summary>The four wheel meshes (a copy of this car spins them itself, see RemoteCar).</summary>
    public Transform[] WheelTransforms => new[] { frontLeftWheelTransform, frontRightWheelTransform, rearLeftWheelTransform, rearRightWheelTransform };

    [Header("UI")]
    [SerializeField] private TMP_Text speedText;

    [Header("VFX")]
    public ParticleSystem[] exhaustSmokes;

    [Header("Skid Trails")]
    [SerializeField] private TrailRenderer[] skidTrails;

    // Friction handling
    private float currentForwardStiffness = 2.0f;
    private float currentSidewaysStiffness = 2.5f;
    private float targetForwardStiffness = 2.0f;
    private float targetSidewaysStiffness = 2.5f;
    private float frictionLerpSpeed = 3f;

    // Distance Tracking (used by the car shop "drive X meters" unlock)
    private Vector3 lastPosition;
    private float unsavedDriveDistance;
    private const float MaxDistancePerStep = 5f; // Anything bigger is a teleport (respawn, reset), not driving
    private const float DriveDistanceSaveThreshold = 10f;

    private void Start()
    {
        enterCarScript = GetComponent<EnterCarScript>();
        rb = GetComponent<Rigidbody>();
        rb.centerOfMass = new Vector3(0, -.05f, 0);

        lastPosition = transform.position;

        AdjustWheelFriction(frontLeftWheelCollider);
        AdjustWheelFriction(frontRightWheelCollider);
        AdjustWheelFriction(rearLeftWheelCollider);
        AdjustWheelFriction(rearRightWheelCollider);
        skidTrails = GetComponentsInChildren<TrailRenderer>(true);
        if (engineAudioSource != null)
        {
            engineAudioSource.loop = true;
            engineAudioSource.playOnAwake = false;
            engineAudioSource.pitch = minPitch;
            engineAudioSource.volume = 1f; // the Audio slider scales it through the listener (GameAudio)


            // UpdateEngineSound starts it when you're in the car (starting it here too made it restart)
            engineAudioSource.Stop();
        }
        rb.linearDamping = 0;
        rb.angularDamping = 0.05f;
    }

    private void OnEnable()
    {
        // The car can be moved while this script is off (respawn), so don't count that as driving
        lastPosition = transform.position;
    }

    private void OnDisable()
    {
        // Don't leave the last frame's throttle on the wheels while nobody is driving
        if (rearLeftWheelCollider != null) rearLeftWheelCollider.motorTorque = 0f;
        if (rearRightWheelCollider != null) rearRightWheelCollider.motorTorque = 0f;
        boosting = false;
        if (boostAudio != null) boostAudio.Stop();
        if (boostBar != null) boostBar.SetActive(false);
        FlushDriveDistance();
    }

    // Paused (single player stops the clock): the engine and boost go quiet until you're back
    private bool soundPaused;

    private void Update()
    {
        bool paused = Time.timeScale == 0f;
        if (paused == soundPaused)
            return;
        soundPaused = paused;
        foreach (AudioSource a in new[] { engineAudioSource, boostAudio })
        {
            if (a == null)
                continue;
            if (paused) a.Pause();
            else a.UnPause();
        }
    }

    // ---------------------------------------------------------------- Boost (Sprint key, Shift / L3)

    private const float BoostSeconds = 4f;        // a full tank lasts this long
    private const float BoostRefillSeconds = 7f;  // and refills in this long
    private const float BoostRefillDelay = 1f;    // after you let go
    private const float BoostAccel = 7f;          // extra push (m/s per second)
    private const float BoostTopSpeed = 1.45f;    // top speed while boosting
    private float boostFuel = 1f;
    private float lastBoostTime = -10f;
    private bool boosting;
    private bool boostLocked; // ran dry: no boost until the bar is full again

    // Boost sound: Resources/SFX/Boost if there is one (a whoosh, played once), otherwise the engine
    // clip an octave up, layered on top while the boost lasts
    private AudioSource boostAudio;
    private bool boostClipIsOwn;

    private void BoostSound(bool on)
    {
        if (boostAudio == null)
        {
            AudioClip own = Juice.Sfx("Boost");
            AudioClip clip = own != null ? own : engineAudioSource != null ? engineAudioSource.clip : null;
            if (clip == null)
                return;
            boostClipIsOwn = own != null;
            boostAudio = gameObject.AddComponent<AudioSource>();
            boostAudio.playOnAwake = false;
            boostAudio.priority = 0; // a gameplay sound: never loses its voice to the city's background sounds
            boostAudio.clip = clip;
            boostAudio.loop = !boostClipIsOwn;
            boostAudio.pitch = boostClipIsOwn ? 1f : 1.9f;
            boostAudio.volume = boostClipIsOwn ? 0.9f : 0.35f;
            if (engineAudioSource != null)
            {
                boostAudio.outputAudioMixerGroup = engineAudioSource.outputAudioMixerGroup;
                boostAudio.spatialBlend = engineAudioSource.spatialBlend;
            }
        }
        if (on)
            boostAudio.Play();
        else if (!boostClipIsOwn)
            boostAudio.Stop();
    }
    private float[] exhaustRates;
    public bool IsBoosting => boosting;

    private UnityEngine.UI.Image boostFill;
    private GameObject boostBar;
    private const float BoostBarWidth = 140f;

    private void UpdateBoost()
    {
        bool wants = !held && !ChatBox.IsTyping && !DevConsole.BlocksKeys && verticalInput > 0.1f && !isBreaking && GameInput.Held(GameAction.Sprint);
        // Run the tank dry and it locks until it has refilled all the way
        if (boostFuel >= 1f)
            boostLocked = false;
        bool wasBoosting = boosting;
        boosting = wants && !boostLocked && boostFuel > 0f;
        if (boosting != wasBoosting)
            BoostSound(boosting);
        if (boosting)
        {
            boostFuel = Mathf.Max(0f, boostFuel - Time.fixedDeltaTime / BoostSeconds);
            if (boostFuel <= 0f)
                boostLocked = true;
            lastBoostTime = Time.time;
            // The car model faces backwards: forward is -transform.forward
            Vector3 drive = -transform.forward;
            drive.y = 0f;
            rb.AddForce(drive.normalized * BoostAccel, ForceMode.Acceleration);
        }
        else if (Time.time - lastBoostTime > BoostRefillDelay)
            boostFuel = Mathf.Min(1f, boostFuel + Time.fixedDeltaTime / BoostRefillSeconds);
        // More exhaust smoke while boosting
        if (exhaustSmokes != null)
        {
            if (exhaustRates == null || exhaustRates.Length != exhaustSmokes.Length)
            {
                exhaustRates = new float[exhaustSmokes.Length];
                for (int i = 0; i < exhaustSmokes.Length; i++)
                    exhaustRates[i] = exhaustSmokes[i] != null ? exhaustSmokes[i].emission.rateOverTimeMultiplier : 0f;
            }
            for (int i = 0; i < exhaustSmokes.Length; i++)
                if (exhaustSmokes[i] != null)
                {
                    var em = exhaustSmokes[i].emission;
                    em.rateOverTimeMultiplier = exhaustRates[i] * (boosting ? 4f : 1f);
                }
        }
        UpdateBoostBar();
    }

    // A thin BOOST bar at the bottom middle of the car HUD
    private void UpdateBoostBar()
    {
        if (boostBar == null)
        {
            Canvas c = speedText != null ? speedText.canvas : null;
            if (c == null)
                return;
            UnityEngine.UI.Image bg = RuntimeUI.Panel("BoostBar", c.rootCanvas.transform, new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(BoostBarWidth, 6f), new Color(0.03f, 0.04f, 0.08f, 0.75f));
            bg.raycastTarget = false;
            boostFill = RuntimeUI.Panel("Fill", bg.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(BoostBarWidth, 6f), new Color(0.35f, 0.75f, 1f));
            boostFill.raycastTarget = false;
            RectTransform f = boostFill.rectTransform;
            f.pivot = new Vector2(0f, 0.5f);
            f.anchoredPosition = Vector2.zero;
            TextMeshProUGUI label = RuntimeUI.Text("Label", bg.transform, "SHIFT  BOOST", 9, new Vector2(0.5f, 1f), new Vector2(0f, 8f), new Vector2(BoostBarWidth, 12f));
            label.color = new Color(1f, 1f, 1f, 0.6f);
            label.raycastTarget = false;
            boostBar = bg.gameObject;
        }
        boostBar.SetActive(true);
        boostFill.rectTransform.sizeDelta = new Vector2(BoostBarWidth * boostFuel, 6f);
        boostFill.color = boosting ? new Color(1f, 0.75f, 0.25f) : boostLocked ? new Color(1f, 0.4f, 0.35f) : new Color(0.35f, 0.75f, 1f);
    }

    private void FixedUpdate()
    {
        GetInput();
        UpdateBoost();
        HandleMotor();
        HandleSteering();
        UpdateWheels();
        DisplaySpeed();
        CapMaxSpeedWithFriction();
        ApplyDownforce();
        UpdateDriftFriction();
        UpdateWheelFrictionSmoothly();
        ApplyAntiRoll(frontLeftWheelCollider, frontRightWheelCollider);
        ApplyAntiRoll(rearLeftWheelCollider, rearRightWheelCollider);
        TrackDriveDistance();
        UpdateEngineSound();
        UpdateSkidTrails();
        ReduceSideSlip();
    }

    private void TrackDriveDistance()
    {
        float distanceThisStep = Vector3.Distance(transform.position, lastPosition);
        lastPosition = transform.position;

        if (distanceThisStep > MaxDistancePerStep)
            return;

        // Batch the PlayerPrefs writes instead of doing one every physics step
        unsavedDriveDistance += distanceThisStep;
        if (unsavedDriveDistance >= DriveDistanceSaveThreshold)
            FlushDriveDistance();
    }

    private void FlushDriveDistance()
    {
        if (unsavedDriveDistance <= 0f)
            return;

        float total = GameSave.GetFloat("TotalDriveDistance", 0f) + unsavedDriveDistance;
        GameSave.SetFloat("TotalDriveDistance", total);
        unsavedDriveDistance = 0f;
    }

    private void GetInput()
    {
        held = HoldCars;
        if (ChatBox.IsTyping || DevConsole.BlocksKeys || held)
        {
            // Typing in the co-op chat: let go of the controls
            horizontalInput = 0f;
            verticalInput = 0f;
            isBreaking = false;
            return;
        }
        horizontalInput = GameInput.Steer;
        verticalInput = GameInput.Throttle;   
        isBreaking = GameInput.Held(GameAction.Brake);
    }


    private void HandleMotor()
    {

        float input = -verticalInput; // The car model faces backwards
        float velZ = Vector3.Dot(rb.linearVelocity, transform.forward);

        bool switchingDirection = Mathf.Abs(velZ) > 0.2f && Mathf.Sign(input) != Mathf.Sign(velZ);
        float torque = motorForce * input;

        if (switchingDirection)
        {
            torque = 0f;
            currentbreakForce = breakForce * 0.6f;
        }
        else
        {
            currentbreakForce = isBreaking ? breakForce : held ? breakForce * HoldBrakeShare : 0f;
        }

        // Rear wheel drive
        rearLeftWheelCollider.motorTorque = torque;
        rearRightWheelCollider.motorTorque = torque;

        ApplyBraking();
    }



    private void ApplyBraking()
    {
        frontRightWheelCollider.brakeTorque = currentbreakForce;
        frontLeftWheelCollider.brakeTorque = currentbreakForce;
        rearLeftWheelCollider.brakeTorque = currentbreakForce;
        rearRightWheelCollider.brakeTorque = currentbreakForce;
    }

    private void HandleSteering()
    {
        float speedFactor = Mathf.Clamp01(rb.linearVelocity.magnitude / 10f);
        float steerLimit = Mathf.Lerp(maxSteerAngle, maxSteerAngle * 0.4f, speedFactor);
        currentSteerAngle = steerLimit * horizontalInput;

        frontLeftWheelCollider.steerAngle = currentSteerAngle;
        frontRightWheelCollider.steerAngle = currentSteerAngle;
    }

    private void UpdateWheels()
    {
        UpdateSingleWheel(frontLeftWheelCollider, frontLeftWheelTransform, true);
        UpdateSingleWheel(frontRightWheelCollider, frontRightWheelTransform, false);
        UpdateSingleWheel(rearLeftWheelCollider, rearLeftWheelTransform, true);
        UpdateSingleWheel(rearRightWheelCollider, rearRightWheelTransform, false);
    }

    private void UpdateSingleWheel(WheelCollider collider, Transform transform, bool isLeft)
    {
        collider.GetWorldPose(out Vector3 pos, out Quaternion rot);
        transform.rotation = rot * Quaternion.Euler(0, isLeft ? 90 : -90, 90);
        transform.position = pos;
    }

    private void UpdateSkidTrails()
    {
        if (skidTrails == null || skidTrails.Length == 0) return;

        float speed = rb.linearVelocity.magnitude;
        float turnAmount = Mathf.Abs(horizontalInput);
        float acceleration = Mathf.Abs(verticalInput);

        //Conditions
        bool isBrakingHard = isBreaking && speed > 2f;
        bool isAcceleratingFast = acceleration > 0.7f && speed > 4f;
        bool isDrifting = speed > 6f && turnAmount > 0.5f;

        bool shouldEmit = isBrakingHard || isAcceleratingFast || isDrifting;

        foreach (var trail in skidTrails)
        {
            if (trail == null)
                continue;
            PlaceSkidTrail(trail);
            trail.emitting = shouldEmit;
        }
    }

    // The trail objects were placed by hand on each car body and several sat off to one side.
    // Keep each one right under its rear tyre instead (left or right by its name, or its side).
    // The one-wheel Hanna-R7 has a single tyre in the middle: its trails all go there (two trails a
    // car's width apart, under no wheel, made a messy double line behind it).
    private void PlaceSkidTrail(TrailRenderer trail)
    {
        if (!trail.gameObject.activeInHierarchy)
            return;
        if (OnOneWheeler(trail.transform))
        {
            Vector3 l = RearPoint(rearLeftWheelCollider), r = RearPoint(rearRightWheelCollider);
            trail.transform.position = (l + r) * 0.5f + transform.up * 0.02f;
            return;
        }
        string n = trail.name;
        bool left = n.Contains("Left") || (!n.Contains("Right") && transform.InverseTransformPoint(trail.transform.position).x < 0f);
        WheelCollider wheel = left ? rearLeftWheelCollider : rearRightWheelCollider;
        if (wheel == null)
            return;
        trail.transform.position = RearPoint(wheel) + transform.up * 0.02f; // just above the road
    }

    private Vector3 RearPoint(WheelCollider wheel)
    {
        if (wheel == null)
            return transform.position;
        if (wheel.GetGroundHit(out WheelHit hit))
            return hit.point;
        wheel.GetWorldPose(out Vector3 centre, out _);
        return centre - transform.up * wheel.radius;
    }

    private Transform oneWheeler;
    private bool lookedForOneWheeler;

    // Is the Hanna-R7 the body being driven? (its trails may hang off the car, not the body)
    private bool OnOneWheeler(Transform _)
    {
        if (!lookedForOneWheeler)
        {
            lookedForOneWheeler = true;
            foreach (Transform c in GetComponentsInChildren<Transform>(true))
                if (c.name == "Hanna-R7") { oneWheeler = c; break; }
        }
        return oneWheeler != null && oneWheeler.gameObject.activeInHierarchy;
    }


    private void UpdateEngineSound()
    {
        if (engineAudioSource == null || rb == null || enterCarScript == null)
            return;

        bool inCar = enterCarScript.isInCar;

        if (inCar)
        {
            // (Also if something else stopped it, e.g. a shop opening on top of the city)
            if (!engineWasPlaying || !engineAudioSource.isPlaying)
            {
                engineAudioSource.Play();
                engineWasPlaying = true;
            }

            float speedPercent = Mathf.Clamp01(rb.linearVelocity.magnitude / maxSpeed);
            float targetPitch = Mathf.Lerp(minPitch, maxPitch, speedPercent);

            currentPitch = Mathf.Lerp(currentPitch, targetPitch, Time.deltaTime * 5f);
            engineAudioSource.pitch = currentPitch;
        }
        else
        {
            if (engineWasPlaying)
            {
                engineAudioSource.Stop();
                engineWasPlaying = false;
            }
        }
    }

    public void StopEngineSound()
    {
        if (engineAudioSource != null && engineAudioSource.isPlaying)
            engineAudioSource.Stop();
    }

    public void OnExitCar()
    {
        StopEngineSound();
        engineWasPlaying = false;
        foreach (ParticleSystem smoke in exhaustSmokes)
        {
            if (smoke != null && smoke.isPlaying)
                smoke.Stop();
        }
    }

    private int shownSpeed = int.MinValue;

    private void DisplaySpeed()
    {
        float speed = rb.linearVelocity.magnitude * 2.23694f;
        speed = Mathf.Min(speed, 50f);
        int rounded = Mathf.RoundToInt(speed);
        if (rounded != shownSpeed)
        {
            shownSpeed = rounded;
            speedText.text = rounded.ToString();
        }
    }

    private float easeCap;

    private void CapMaxSpeedWithFriction()
    {
        float frictionFactor = Mathf.Lerp(0.75f, 1f, currentForwardStiffness / 2.0f);
        float adjustedMaxSpeed = maxSpeed * frictionFactor * (boosting ? BoostTopSpeed : 1f);
        // Coming off a boost, ease back down instead of snapping to the normal top speed. The
        // limit itself comes down (not just "a bit under your speed"), or the engine kept pushing
        // you back up to it and holding Shift with the boost empty still did 50 mph.
        if (boosting)
            easeCap = rb.linearVelocity.magnitude;
        else
        {
            easeCap = Mathf.Min(easeCap, rb.linearVelocity.magnitude) - 6f * Time.fixedDeltaTime;
            adjustedMaxSpeed = Mathf.Max(adjustedMaxSpeed, easeCap);
        }

        if (rb.linearVelocity.magnitude > adjustedMaxSpeed)
        {
            rb.linearVelocity = rb.linearVelocity.normalized * adjustedMaxSpeed;
        }
    }

    private void ApplyDownforce()
    {
        rb.AddForce(-transform.up * downforce * rb.linearVelocity.magnitude);
    }

    // Used to run once per rendered frame, so the car gripped harder at high FPS.
    // Now it runs per physics step, scaled to match how it felt at 60 FPS.
    private void ReduceSideSlip()
    {
        Vector3 localVelocity = transform.InverseTransformDirection(rb.linearVelocity);
        localVelocity.x *= Mathf.Pow(0.95f, Time.fixedDeltaTime * 60f);
        rb.linearVelocity = transform.TransformDirection(localVelocity);
    }

    private void AdjustWheelFriction(WheelCollider wheel)
    {
        WheelFrictionCurve forward = wheel.forwardFriction;
        forward.stiffness = 2.0f;
        wheel.forwardFriction = forward;

        WheelFrictionCurve sideways = wheel.sidewaysFriction;
        sideways.stiffness = 2.5f;
        wheel.sidewaysFriction = sideways;
    }

    private void UpdateWheelFrictionSmoothly()
    {
        currentForwardStiffness = Mathf.Lerp(currentForwardStiffness, targetForwardStiffness, Time.fixedDeltaTime * frictionLerpSpeed);
        currentSidewaysStiffness = Mathf.Lerp(currentSidewaysStiffness, targetSidewaysStiffness, Time.fixedDeltaTime * frictionLerpSpeed);
        ApplyFrictionToAllWheels(currentForwardStiffness, currentSidewaysStiffness);
    }

    private void ApplyFrictionToAllWheels(float forwardStiffness, float sidewaysStiffness)
    {
        SetWheelFriction(frontLeftWheelCollider, forwardStiffness, sidewaysStiffness);
        SetWheelFriction(frontRightWheelCollider, forwardStiffness, sidewaysStiffness);
        SetWheelFriction(rearLeftWheelCollider, forwardStiffness, sidewaysStiffness);
        SetWheelFriction(rearRightWheelCollider, forwardStiffness, sidewaysStiffness);
    }

    private void ApplyAntiRoll(WheelCollider leftWheel, WheelCollider rightWheel)
    {
        WheelHit hit;
        float travelLeft = 1.0f;
        float travelRight = 1.0f;

        bool groundedLeft = leftWheel.GetGroundHit(out hit);
        if (groundedLeft)
            travelLeft = (-leftWheel.transform.InverseTransformPoint(hit.point).y - leftWheel.radius) / leftWheel.suspensionDistance;

        bool groundedRight = rightWheel.GetGroundHit(out hit);
        if (groundedRight)
            travelRight = (-rightWheel.transform.InverseTransformPoint(hit.point).y - rightWheel.radius) / rightWheel.suspensionDistance;

        float antiRollForce = (travelLeft - travelRight) * 5000f;

        if (groundedLeft)
            rb.AddForceAtPosition(leftWheel.transform.up * -antiRollForce, leftWheel.transform.position);
        if (groundedRight)
            rb.AddForceAtPosition(rightWheel.transform.up * antiRollForce, rightWheel.transform.position);
    }


    private void UpdateDriftFriction()
    {
        float speed = rb.linearVelocity.magnitude;
        float turnAmount = Mathf.Abs(horizontalInput);

        bool drifting = speed > 6f && turnAmount > 0.5f;

        if (drifting)
        {
            targetForwardStiffness = 1.0f;
            targetSidewaysStiffness = 1.2f;
        }
        else
        {
            targetForwardStiffness = 2.0f;
            targetSidewaysStiffness = 2.5f;
        }
    }

    private void SetWheelFriction(WheelCollider wheel, float forwardStiffness, float sidewaysStiffness)
    {
        WheelFrictionCurve forward = wheel.forwardFriction;
        forward.stiffness = forwardStiffness;
        wheel.forwardFriction = forward;

        WheelFrictionCurve sideways = wheel.sidewaysFriction;
        sideways.stiffness = sidewaysStiffness;
        wheel.sidewaysFriction = sideways;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (!collision.gameObject.CompareTag("Npc"))
            return;

        SteamAchievementsManager.Unlock("hitPerson");

        NPCRagdoll npc = collision.collider.GetComponent<NPCRagdoll>();
        if (npc == null)
            return;

        npc.Die();

        Rigidbody hitBody = npc.GetMainRagdollBody();
        if (hitBody != null)
        {
            Vector3 forceDir = -collision.GetContact(0).normal;
            hitBody.AddForce(forceDir * 500f, ForceMode.Impulse);
        }
    }
}
