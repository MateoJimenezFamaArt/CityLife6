using UnityEngine;

/// <summary>
/// A simple AI driver. It follows the city's lane points, picks a random way at every
/// intersection (straight, left or right), slows down for turns, and brakes for anything
/// in front of it: your car, other AI cars, pedestrians.
///
/// It isn't physics-driven like your car. It moves itself (kinematic Rigidbody), which is
/// cheap and predictable for dozens of cars. TrafficManager adds this automatically.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AITrafficCar : PopulationAgent
{
    [Header("Driving")]
    [SerializeField] private Vector2 cruiseSpeedKmh = new Vector2(30f, 45f);
    [SerializeField] private float turnSpeedKmh = 18f;
    [SerializeField] private float acceleration = 3f;     // m/s²
    [SerializeField] private float braking = 8f;          // m/s²
    [SerializeField] private float steerDegreesPerSecond = 80f;

    [Header("Seeing obstacles")]
    [SerializeField] private float minLookAhead = 5f;
    [Tooltip("Extra look-ahead per m/s of speed.")]
    [SerializeField] private float lookAheadPerSpeed = 1.3f;
    [Tooltip("If stuck behind something this long (e.g. two cars blocking each other at a crossing), creep on.")]
    [SerializeField] private float unstickAfter = 5f;

    private CityNavigation nav;
    private Rigidbody rb;
    private BoxCollider box;
    private int target;          // lane point we're driving to
    private float speed;         // m/s
    private float cruise;        // m/s
    private float stuckTimer;
    private float ignoreObstaclesTimer;
    private float groundY;

    public float SpeedKmh => speed * 3.6f;

    private void Awake() => EnsureSetup();

    private void EnsureSetup()
    {
        if (rb != null) return;
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;       // we move it ourselves
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        box = GetComponentInChildren<BoxCollider>();
    }

    /// <summary>Put the car on a lane point, facing where it's going.</summary>
    public void Begin(CityNavigation navigation, int startNode)
    {
        EnsureSetup();
        nav = navigation;
        int[] next = nav.RoadNext(startNode);
        target = next[Random.Range(0, next.Length)];

        Vector3 start = nav.RoadPoint(startNode);
        Vector3 toTarget = nav.RoadPoint(target) - start;
        toTarget.y = 0f;
        Quaternion rotation = toTarget.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toTarget) : Quaternion.identity;

        groundY = start.y;
        transform.SetPositionAndRotation(start, rotation);
        rb.position = start; rb.rotation = rotation;

        cruise = Random.Range(cruiseSpeedKmh.x, cruiseSpeedKmh.y) / 3.6f;
        speed = cruise * 0.6f;
        stuckTimer = ignoreObstaclesTimer = 0f;
    }

    private void FixedUpdate()
    {
        if (nav == null) return;
        float dt = Time.fixedDeltaTime;

        Vector3 position = rb.position;
        Vector3 targetPos = nav.RoadPoint(target);
        Vector3 toTarget = targetPos - position; toTarget.y = 0f;

        // Reached the lane point: choose where to go next.
        if (toTarget.magnitude < 1.8f)
        {
            int[] options = nav.RoadNext(target);
            target = options[Random.Range(0, options.Length)];
            targetPos = nav.RoadPoint(target);
            toTarget = targetPos - position; toTarget.y = 0f;
        }

        // How fast do we want to go?
        float desired = cruise;
        float angleToTarget = Vector3.Angle(transform.forward, toTarget);
        if (angleToTarget > 25f || IsTurnComing(toTarget)) desired = Mathf.Min(desired, turnSpeedKmh / 3.6f);
        desired = Mathf.Min(desired, ObstacleSpeedLimit());

        speed = Mathf.MoveTowards(speed, desired, (desired > speed ? acceleration : braking) * dt);

        // Steer toward the target (turning faster when moving faster, like a real car).
        if (toTarget.sqrMagnitude > 0.01f)
        {
            float turnRate = steerDegreesPerSecond * Mathf.Clamp01(speed / 3f);
            Quaternion look = Quaternion.LookRotation(toTarget);
            rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, look, turnRate * dt));
        }

        // Move forward and follow the ground (roads, curb ramps).
        Vector3 forward = rb.rotation * Vector3.forward;
        Vector3 next = position + forward * speed * dt;
        groundY = Mathf.Lerp(groundY, PopulationSpawner.GroundHeight(next, transform, groundY), 10f * dt);
        next.y = groundY;
        rb.MovePosition(next);
    }

    /// <summary>Is the lane point after this one a sharp turn, and are we close? Then brake early.</summary>
    private bool IsTurnComing(Vector3 toTarget)
    {
        if (toTarget.magnitude > 14f) return false;
        int[] options = nav.RoadNext(target);
        if (options.Length == 0) return false;
        Vector3 after = nav.RoadPoint(options[0]) - nav.RoadPoint(target); after.y = 0f;
        return Vector3.Angle(toTarget, after) > 30f;
    }

    /// <summary>Box-cast ahead: the closer something is, the slower we may go (0 = stop).</summary>
    private float ObstacleSpeedLimit()
    {
        if (ignoreObstaclesTimer > 0f) { ignoreObstaclesTimer -= Time.fixedDeltaTime; return float.MaxValue; }

        float lookAhead = minLookAhead + speed * lookAheadPerSpeed;
        Vector3 halfSize = box != null ? Vector3.Scale(box.size, transform.lossyScale) * 0.5f : new Vector3(0.9f, 0.6f, 2f);
        halfSize = new Vector3(halfSize.x * 0.9f, 0.5f, 0.3f);
        Vector3 origin = rb.position + Vector3.up * 0.8f + transform.forward * ((box != null ? box.size.z * transform.lossyScale.z * 0.5f : 2f) - 0.2f);

        var hits = Physics.BoxCastAll(origin, halfSize, transform.forward, rb.rotation, lookAhead,
                                      Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.attachedRigidbody == null) continue;   // only cars & people, not buildings or the road
            nearest = Mathf.Min(nearest, hit.distance);
        }

        if (nearest == float.MaxValue) { stuckTimer = 0f; return float.MaxValue; }

        stuckTimer += Time.fixedDeltaTime;
        if (stuckTimer > unstickAfter) { ignoreObstaclesTimer = 1.5f; stuckTimer = 0f; }

        const float stopGap = 2.5f;
        return Mathf.Max(0f, (nearest - stopGap) / Mathf.Max(lookAhead - stopGap, 0.1f)) * cruise;
    }
}
