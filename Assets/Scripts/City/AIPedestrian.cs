using UnityEngine;

/// <summary>
/// A simple pedestrian: walks along the city's sidewalk points, picks a random way at every
/// corner, crosses at the crosswalks, sometimes stops for a moment, waits if someone is in the
/// way, and steps aside when a car is coming straight at them.
///
/// Works with any Humanoid character whose Animator has a "MoveY" float (like Alex's
/// Locomotion blend tree: 0 = idle, 1 = walk). PedestrianManager adds this automatically.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AIPedestrian : PopulationAgent
{
    [Header("Walking")]
    [SerializeField] private Vector2 walkSpeed = new Vector2(1.1f, 1.6f);
    [Tooltip("The speed of your walking clip at MoveY = 1, so the feet match.")]
    [SerializeField] private float animationWalkSpeed = 1.8f;
    [SerializeField] private float turnDegreesPerSecond = 240f;
    [Tooltip("Chance (0..1) to pause at a sidewalk point.")]
    [SerializeField] private float pauseChance = 0.12f;
    [SerializeField] private Vector2 pauseSeconds = new Vector2(1.5f, 5f);
    [Tooltip("Walk a little to the side of the line, so people don't move single-file.")]
    [SerializeField] private float sideOffset = 0.8f;

    private static readonly int MoveYHash = Animator.StringToHash("MoveY");
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");

    private CityNavigation nav;
    private Rigidbody rb;
    private Animator animator;
    private bool hasMoveY, hasMoveX;
    private int previous, target;
    private float speed, maxSpeed, pauseTimer, groundY, waitTimer;
    private float offset;
    private Vector3 dodge; // sideways step when a car comes at us

    private void Awake() => EnsureSetup();

    private void EnsureSetup()
    {
        if (rb != null) return;
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.name == "MoveY") hasMoveY = true;
                if (p.name == "MoveX") hasMoveX = true;
            }
        }
    }

    public void Begin(CityNavigation navigation, int startNode)
    {
        EnsureSetup();
        nav = navigation;
        previous = startNode;
        int[] links = nav.WalkLinks(startNode);
        target = links[Random.Range(0, links.Length)];
        maxSpeed = Random.Range(walkSpeed.x, walkSpeed.y);
        offset = Random.Range(-sideOffset, sideOffset);
        speed = maxSpeed;
        pauseTimer = waitTimer = 0f;
        dodge = Vector3.zero;

        Vector3 start = nav.WalkPoint(startNode);
        groundY = start.y;
        Vector3 dir = nav.WalkPoint(target) - start; dir.y = 0f;
        Quaternion rot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir) : Quaternion.identity;
        transform.SetPositionAndRotation(start, rot);
        rb.position = start; rb.rotation = rot;
    }

    private void FixedUpdate()
    {
        if (nav == null) return;
        float dt = Time.fixedDeltaTime;

        Vector3 position = rb.position;
        Vector3 goal = OffsetPoint(previous, target);
        Vector3 toGoal = goal - position; toGoal.y = 0f;

        if (toGoal.magnitude < 0.6f) ArriveAtPoint();

        float desired = maxSpeed;
        if (pauseTimer > 0f) { pauseTimer -= dt; desired = 0f; }
        if (SomeoneInTheWay()) desired = 0f;

        speed = Mathf.MoveTowards(speed, desired, 3f * dt);

        if (toGoal.sqrMagnitude > 0.01f && speed > 0.05f)
            rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(toGoal), turnDegreesPerSecond * dt));

        DodgeCars(dt);

        Vector3 next = position + (rb.rotation * Vector3.forward) * speed * dt + dodge * dt;
        groundY = Mathf.Lerp(groundY, PopulationSpawner.GroundHeight(next, transform, groundY), 12f * dt);
        next.y = groundY;
        rb.MovePosition(next);
    }

    private void Update()
    {
        if (animator == null) return;
        if (hasMoveY) animator.SetFloat(MoveYHash, speed / Mathf.Max(animationWalkSpeed, 0.01f), 0.15f, Time.deltaTime);
        if (hasMoveX) animator.SetFloat(MoveXHash, 0f);
    }

    private void ArriveAtPoint()
    {
        int[] links = nav.WalkLinks(target);
        int next = links[Random.Range(0, links.Length)];
        if (links.Length > 1 && next == previous) next = links[(System.Array.IndexOf(links, next) + 1) % links.Length]; // don't turn back
        previous = target;
        target = next;
        if (Random.value < pauseChance) pauseTimer = Random.Range(pauseSeconds.x, pauseSeconds.y);
    }

    /// <summary>The target point, shifted sideways a bit (each person has their own lane on the sidewalk).</summary>
    private Vector3 OffsetPoint(int from, int to)
    {
        Vector3 a = nav.WalkPoint(from), b = nav.WalkPoint(to);
        Vector3 dir = b - a; dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return b;
        Vector3 side = Vector3.Cross(Vector3.up, dir.normalized);
        return b + side * offset;
    }

    private bool SomeoneInTheWay()
    {
        Vector3 origin = rb.position + Vector3.up * 1f;
        if (Physics.SphereCast(origin, 0.3f, transform.forward, out RaycastHit hit, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && !hit.collider.transform.IsChildOf(transform) && hit.collider.attachedRigidbody != null)
        {
            waitTimer += Time.fixedDeltaTime;
            if (waitTimer < 3f) return true;   // after 3 s, just squeeze past
        }
        else waitTimer = 0f;
        return false;
    }

    /// <summary>If a moving car is heading at us, take a quick step to the side.</summary>
    private void DodgeCars(float dt)
    {
        dodge = Vector3.MoveTowards(dodge, Vector3.zero, 6f * dt);
        Collider[] near = Physics.OverlapSphere(rb.position, 7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider c in near)
        {
            Rigidbody other = c.attachedRigidbody;
            if (other == null || other == rb || other.transform.IsChildOf(transform)) continue;
            Vector3 v = other.linearVelocity; v.y = 0f;
            if (v.magnitude < 3f) continue;                                   // only moving cars (≈ 11 km/h+)
            Vector3 toMe = rb.position - other.position; toMe.y = 0f;
            if (Vector3.Dot(v.normalized, toMe.normalized) < 0.8f) continue;  // not coming at us
            Vector3 away = Vector3.Cross(Vector3.up, v.normalized);
            if (Vector3.Dot(away, toMe) < 0f) away = -away;
            dodge = away * 3.5f;
            break;
        }
    }
}
