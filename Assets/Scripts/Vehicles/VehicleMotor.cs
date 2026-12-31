using UnityEngine;

/// <summary>
/// Turns the drivetrain's wheel force into real Rigidbody physics:
/// engine force, air drag, rolling resistance, brakes, tyre grip and steering.
/// It does NOT read input or know about players: Vehicle (or an AI) calls
/// SetInput / ShiftUp / ShiftDown.
///
/// The car body floats on 4 raycast "springs" (one per corner) instead of sliding on the road,
/// so it can't snag on road seams, lane markings or curbs.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public class VehicleMotor : MonoBehaviour
{
    private const float Gravity = 9.81f;

    [SerializeField] private VehicleData data;

    public VehicleData Data => data;
    public Drivetrain Drivetrain { get; private set; }
    public bool EngineOn { get; private set; }
    public float SpeedKmh { get; private set; }   // negative = going backwards
    public float SteerAngle { get; private set; } // degrees, useful later for wheel meshes
    public bool IsGrounded { get; private set; }   // at least one spring touching the ground

    /// <summary>Gas pedal 0..1 (for engine sound, HUD...).</summary>
    public float Throttle => EngineOn ? Mathf.Clamp01(driveInput.y) : 0f;

    public ShiftResult LastShiftResult { get; private set; } = ShiftResult.Ok;
    public float LastShiftTime { get; private set; } = -10f;

    private Rigidbody rb;
    private BoxCollider body;
    private readonly Vector3[] springPoints = new Vector3[4]; // local positions, bottom corners of the box
    private const float RayStartAbove = 0.25f;                 // rays start a bit inside the box
    private int groundMask;
    private Vector2 driveInput; // x = steering, y = gas (+) / brake (-)
    private float steer;        // smoothed steering wheel position, -1..1
    private float clutchInput;  // what the player asks for: 0 = key up, 1 = key held

    /// <summary>The clutch PEDAL position: 0 = foot off (engaged), 1 = on the floor (disengaged).</summary>
    public float ClutchPedal { get; private set; }

    /// <summary>Is the pedal far enough down to change gear?</summary>
    public bool ClutchIn => ClutchPedal >= data.clutchShiftThreshold;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        if (data == null || data.forwardRatios == null || data.forwardRatios.Length == 0)
        {
            Debug.LogError($"{name}: VehicleMotor needs a VehicleData with at least one forward gear.", this);
            enabled = false;
            return;
        }

        rb.mass = data.mass;
        rb.linearDamping = 0f;  // we calculate drag ourselves
        rb.angularDamping = 0f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Drivetrain = new Drivetrain(data);
        Drivetrain.TurnOff();

        // Spring positions: the 4 bottom corners of the Box Collider, pulled in a little.
        body = GetComponent<BoxCollider>();
        Vector3 c = body.center, h = body.size * 0.5f;
        float bottom = c.y - h.y;
        float sx = h.x * 0.8f, sz = h.z * 0.8f;
        springPoints[0] = new Vector3(c.x - sx, bottom, c.z + sz); // front left
        springPoints[1] = new Vector3(c.x + sx, bottom, c.z + sz); // front right
        springPoints[2] = new Vector3(c.x - sx, bottom, c.z - sz); // rear left
        springPoints[3] = new Vector3(c.x + sx, bottom, c.z - sz); // rear right

        // Hit everything except the car's own layer.
        groundMask = Physics.DefaultRaycastLayers & ~(1 << gameObject.layer);
    }

    // ---------- Commands ----------

    public void StartEngine()
    {
        Drivetrain.Reset(); // engine on, in Neutral
        ClutchPedal = 0f;
        EngineOn = true;
    }

    public void StopEngine()
    {
        EngineOn = false;
        driveInput = Vector2.zero;
        clutchInput = 0f;
        Drivetrain.TurnOff();
    }

    public void SetInput(Vector2 input) => driveInput = input;

    /// <summary>0..1 from a key (0 or 1) or an analog trigger.</summary>
    public void SetClutchInput(float value) => clutchInput = Mathf.Clamp01(value);

    public void ShiftUp() { if (EngineOn) Report(Drivetrain.ShiftUp(ForwardSpeed(), ClutchIn)); }
    public void ShiftDown() { if (EngineOn) Report(Drivetrain.ShiftDown(ForwardSpeed(), ClutchIn)); }

    private void Report(ShiftResult result)
    {
        LastShiftResult = result;
        LastShiftTime = Time.time;
    }

    private float ForwardSpeed() => Vector3.Dot(rb.linearVelocity, rb.rotation * Vector3.forward);

    // ---------- Physics ----------

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        Vector3 forward = rb.rotation * Vector3.forward;
        Vector3 right = rb.rotation * Vector3.right;

        float forwardSpeed = Vector3.Dot(rb.linearVelocity, forward); // m/s
        SpeedKmh = forwardSpeed * 3.6f;

        // S never reverses: it's the brake pedal. Reverse is a gear.
        float throttle = EngineOn ? Mathf.Clamp01(driveInput.y) : 0f;
        float brake = EngineOn ? Mathf.Clamp01(-driveInput.y) * data.brakeForce : data.handbrakeForce;

        // 1) Clutch pedal: a key is either up or down, so the PEDAL moves smoothly:
        //    it drops quickly while you hold the key, and rises slowly after you let go.
        //    Tap the key while it's rising to hold it at the bite point (feathering).
        float pedalSpeed = clutchInput > ClutchPedal ? data.clutchPressSpeed : data.clutchReleaseSpeed;
        ClutchPedal = Mathf.MoveTowards(ClutchPedal, clutchInput, pedalSpeed * dt);

        // 2) Suspension: hold the body off the road
        IsGrounded = ApplySuspension();

        // 3) Engine → clutch → gearbox → wheels
        float driveForce = 0f;
        if (EngineOn)
        {
            Drivetrain.Tick(dt, forwardSpeed, throttle, ClutchPedal);
            driveForce = Drivetrain.WheelForce;
        }

        // 4) Air drag grows with speed²: that's what sets the real top speed.
        float airDrag = -data.dragCoefficient * forwardSpeed * Mathf.Abs(forwardSpeed);
        if (!IsGrounded) driveForce = 0f;                 // wheels in the air can't push
        float pushForce = driveForce + airDrag;
        rb.AddForce(forward * pushForce);

        if (!IsGrounded) return;                          // no brakes, grip or steering in the air

        // 5) Brakes + rolling resistance: they slow the car down, but never push it backwards.
        float predictedSpeed = forwardSpeed + pushForce / rb.mass * dt;
        float resistance = brake + data.rollingResistance * data.mass * Gravity;
        ApplyResistance(forward, predictedSpeed, resistance, dt);

        // 6) Tyres don't slide sideways (much).
        float sideSpeed = Vector3.Dot(rb.linearVelocity, right);
        rb.AddForce(-right * sideSpeed * data.lateralGrip, ForceMode.Acceleration);

        // 7) Steering
        ApplySteering(forwardSpeed, dt);
    }

    /// <summary>
    /// One spring per corner: a ray finds the road, and the closer the road is, the harder the
    /// spring pushes up (Hooke's law: force = stiffness × squash). A damper stops the bouncing.
    /// Stiffness is worked out so the car's weight squashes each spring by exactly "sag".
    /// </summary>
    private bool ApplySuspension()
    {
        float weightPerSpring = rb.mass * Gravity / springPoints.Length;
        float stiffness = weightPerSpring / Mathf.Max(data.suspensionSag, 0.01f);
        float damping = 2f * data.suspensionDamping * Mathf.Sqrt(stiffness * rb.mass / springPoints.Length);
        float restLength = RayStartAbove + data.rideHeight + data.suspensionSag; // from ray start to road
        float rayLength = restLength + 0.3f;                                     // a bit of droop

        bool anyContact = false;
        foreach (Vector3 local in springPoints)
        {
            Vector3 origin = transform.TransformPoint(local) + Vector3.up * RayStartAbove;
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, rayLength, groundMask, QueryTriggerInteraction.Ignore))
                continue;

            anyContact = true;
            float squash = restLength - hit.distance;
            if (squash <= 0f) continue;

            float upSpeed = Vector3.Dot(rb.GetPointVelocity(origin), Vector3.up);
            float force = Mathf.Max(0f, stiffness * squash - damping * upSpeed);
            rb.AddForceAtPosition(Vector3.up * force, origin);
        }
        return anyContact;
    }

    /// <summary>Debug help: names anything that hits the car hard, so you can find what stopped it.</summary>
    private void OnCollisionEnter(Collision collision)
    {
        float speedChange = collision.impulse.magnitude / rb.mass * 3.6f; // km/h lost in the hit
        if (speedChange > 8f)
            Debug.Log($"[VehicleMotor] Hit '{collision.collider.name}' and lost {speedChange:0} km/h.", collision.collider);
    }

    private void OnDrawGizmosSelected()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = Color.cyan;
        Vector3 c = box.center, h = box.size * 0.5f;
        foreach (var (x, z) in new[] { (-1, 1), (1, 1), (-1, -1), (1, -1) })
        {
            Vector3 p = transform.TransformPoint(new Vector3(c.x + x * h.x * 0.8f, c.y - h.y, c.z + z * h.z * 0.8f));
            float ride = data != null ? data.rideHeight : 0.12f;
            Gizmos.DrawLine(p, p + Vector3.down * ride);
            Gizmos.DrawWireSphere(p + Vector3.down * ride, 0.05f);
        }
    }

    private void ApplyResistance(Vector3 forward, float speed, float force, float dt)
    {
        if (Mathf.Abs(speed) < 0.001f) return;
        float forceToStop = Mathf.Abs(speed) * rb.mass / dt; // never more than needed to stop
        float applied = Mathf.Min(force, forceToStop);
        rb.AddForce(forward * (-Mathf.Sign(speed) * applied));
    }

    /// <summary>
    /// "Bicycle model": a car turns around a circle whose size depends on its
    /// wheelbase and front-wheel angle. Turn rate = speed × tan(angle) ÷ wheelbase.
    /// A stopped car can't turn, and going backwards flips the turn automatically.
    /// </summary>
    private void ApplySteering(float forwardSpeed, float dt)
    {
        steer = Mathf.MoveTowards(steer, driveInput.x, data.steerSpeed * dt);

        float speedKmh = Mathf.Abs(forwardSpeed) * 3.6f;
        float maxAngle = Mathf.Lerp(data.maxSteerAngle, data.highSpeedSteerAngle, speedKmh / data.highSpeedSteerAt);
        SteerAngle = steer * maxAngle;

        float yawRate = forwardSpeed * Mathf.Tan(SteerAngle * Mathf.Deg2Rad) / data.wheelbase; // rad/s
        rb.angularVelocity = new Vector3(0f, yawRate, 0f);
    }
}
