using UnityEngine;
using UnityEngine.InputSystem; // Event-driven New Input System ("Send Messages": OnMove, OnJump)

/// <summary>
/// On-foot movement with a Rigidbody, moving relative to the camera, and feeding
/// the Animator. Two modes:
///   • Normal (default): the character turns to face where it walks.
///   • Strafe mode: the character faces where the camera looks and walks sideways or backwards.
///     It also turns in place when the camera goes too far to one side. (Ready for aiming/shooting.)
///
/// Put this on the player ROOT (Rigidbody + CapsuleCollider). The Animator lives on the
/// character MODEL (a child), so it is found automatically.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(PlayerInput))]
public class PlayerController : MonoBehaviour
{
    // Animator parameter names, turned into IDs once. Faster, and a typo only needs fixing here.
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveYHash = Animator.StringToHash("MoveY");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int JumpHash = Animator.StringToHash("Jump");
    private static readonly int IsTurningHash = Animator.StringToHash("IsTurning");
    private static readonly int TurnDirectionHash = Animator.StringToHash("TurnDirection");
    private static readonly int WalkAnimSpeedHash = Animator.StringToHash("WalkAnimSpeed");

    [Header("Movement")]
    [Tooltip("Meters per second. Match it to the walking clip (~1.8) or the feet slide.")]
    [SerializeField] private float moveSpeed = 1.8f;
    [Tooltip("Meters per second while holding Sprint. Match it to your run clip (~4.5).")]
    [SerializeField] private float runSpeed = 4.5f;
    [Tooltip("The Sprint action (hold). Format: Map/Action.")]
    [SerializeField] private string sprintActionPath = "Player/Sprint";
    [Tooltip("No run clip yet? Tick this and add a float 'WalkAnimSpeed' as the Locomotion state's Speed Multiplier: the walk plays faster while running.")]
    [SerializeField] private bool speedUpWalkWhenRunning = false;
    [Tooltip("How fast we reach full speed / stop (m/s per second).")]
    [SerializeField] private float acceleration = 12f;
    [Tooltip("Degrees per second when turning to face the walking direction.")]
    [SerializeField] private float rotationSpeed = 720f;
    [Tooltip("Jump height in meters.")]
    [SerializeField] private float jumpHeight = 1.2f;

    [Header("Strafe Mode (for aiming later)")]
    [SerializeField] private bool strafeMode = false;
    [Tooltip("Standing still in strafe mode: turn in place once the camera is this many degrees off.")]
    [SerializeField] private float turnInPlaceAngle = 60f;
    [SerializeField] private float turnInPlaceSpeed = 150f;

    [Header("Ground Check")]
    [Tooltip("Optional empty at the feet. Empty = uses the player's pivot (which should be at the feet).")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private float groundCheckRadius = 0.25f;
    [Tooltip("What counts as ground. Do NOT include the Player layer.")]
    [SerializeField] private LayerMask groundMask = 1; // 1 = "Default" layer

    [Header("References")]
    [SerializeField] private Transform cameraTransform;
    [Tooltip("The Animator on the character model. Empty = found automatically in the children.")]
    [SerializeField] private Animator animator;
    [Tooltip("Smooths the animation blending (seconds).")]
    [SerializeField] private float animationDamping = 0.1f;
    [SerializeField] private bool lockCursor = true;

    public bool IsGrounded { get; private set; }
    public bool IsSprinting { get; private set; }
    public bool StrafeMode { get => strafeMode; set => strafeMode = value; }

    private Rigidbody rb;
    private Vector2 moveInput;
    private InputAction sprintAction;
    private bool jumpRequested;
    private bool isTurning;
    private float turnDirection;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotation; // we rotate it ourselves
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        if (animator == null) animator = FindModelAnimator();

        PlayerInput playerInput = GetComponent<PlayerInput>();
        if (playerInput != null && playerInput.actions != null)
            sprintAction = playerInput.actions.FindAction(sprintActionPath); // optional: null = no sprint
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;

        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    /// <summary>Picks the Animator that actually has a controller (skips empty ones).</summary>
    private Animator FindModelAnimator()
    {
        foreach (Animator candidate in GetComponentsInChildren<Animator>())
        {
            if (candidate.runtimeAnimatorController != null) return candidate;
        }
        return null;
    }

    /// <summary>
    /// Called when PlayerDriver turns us off to get in a car. Forget the old input,
    /// or the character would keep walking by itself when it gets out.
    /// </summary>
    private void OnDisable()
    {
        moveInput = Vector2.zero;
        jumpRequested = false;
        IsSprinting = false;
        isTurning = false;
        if (animator != null)
        {
            animator.SetFloat(MoveXHash, 0f);
            animator.SetFloat(MoveYHash, 0f);
            animator.SetBool(IsTurningHash, false);
        }
    }

    // ---------- Input (messages from PlayerInput) ----------

    public void OnMove(InputValue value)
    {
        if (!enabled) return; // SendMessage also reaches disabled scripts
        moveInput = value.Get<Vector2>();
    }

    public void OnJump(InputValue value)
    {
        // Only REMEMBER the jump here. Physics happens in FixedUpdate.
        if (enabled && value.isPressed && IsGrounded) jumpRequested = true;
    }

    // ---------- Update loop ----------

    private void Update()
    {
        IsGrounded = CheckGround();

        // Run while Sprint is held and you're moving (in strafe mode only when going forward).
        bool sprintHeld = sprintAction != null && sprintAction.IsPressed();
        bool movingForwardEnough = strafeMode ? moveInput.y > 0.3f : moveInput.sqrMagnitude > 0.01f;
        IsSprinting = sprintHeld && movingForwardEnough && (IsGrounded || IsSprinting); // keep running speed mid-jump
        UpdateAnimator();
    }

    private void FixedUpdate()
    {
        GetCameraAxes(out Vector3 camForward, out Vector3 camRight);

        // ClampMagnitude (not normalized): a half-pushed stick = half speed.
        Vector3 moveDirection = Vector3.ClampMagnitude(camForward * moveInput.y + camRight * moveInput.x, 1f);

        Move(moveDirection);
        Rotate(moveDirection, camForward);

        if (jumpRequested) Jump();
    }

    private void GetCameraAxes(out Vector3 forward, out Vector3 right)
    {
        Transform reference = cameraTransform != null ? cameraTransform : transform;
        // Flatten so looking up or down doesn't change how we walk.
        forward = Vector3.ProjectOnPlane(reference.forward, Vector3.up).normalized;
        right = Vector3.ProjectOnPlane(reference.right, Vector3.up).normalized;
    }

    private void Move(Vector3 moveDirection)
    {
        Vector3 velocity = rb.linearVelocity;
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);

        // Speed up / slow down gradually instead of instantly. This also makes the animation blending smooth.
        float speed = IsSprinting ? runSpeed : moveSpeed;
        horizontal = Vector3.MoveTowards(horizontal, moveDirection * speed, acceleration * Time.fixedDeltaTime);

        rb.linearVelocity = new Vector3(horizontal.x, velocity.y, horizontal.z); // keep gravity
    }

    private void Rotate(Vector3 moveDirection, Vector3 camForward)
    {
        bool isMoving = moveDirection.sqrMagnitude > 0.01f;

        if (strafeMode && !isMoving)
        {
            TurnInPlace(camForward);
            return;
        }
        isTurning = false;

        // Normal: face the walking direction. Strafe: face the camera direction.
        Vector3 facing = strafeMode ? camForward : moveDirection;
        if (facing.sqrMagnitude < 0.01f) return;

        Quaternion target = Quaternion.LookRotation(facing, Vector3.up);
        // MoveRotation (not transform.rotation) so the Rigidbody's interpolation stays smooth.
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, target, rotationSpeed * Time.fixedDeltaTime));
    }

    /// <summary>Standing still in strafe mode: only turn once the camera is far to one side, like a real person.</summary>
    private void TurnInPlace(Vector3 camForward)
    {
        float angle = Vector3.SignedAngle(rb.rotation * Vector3.forward, camForward, Vector3.up);

        if (!isTurning && Mathf.Abs(angle) > turnInPlaceAngle) isTurning = true;
        if (!isTurning) return;

        turnDirection = Mathf.Sign(angle); // -1 = left, +1 = right
        Quaternion target = Quaternion.LookRotation(camForward, Vector3.up);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, target, turnInPlaceSpeed * Time.fixedDeltaTime));

        if (Mathf.Abs(angle) < 5f) isTurning = false;
    }

    private void Jump()
    {
        jumpRequested = false;
        if (!IsGrounded) return;

        // Physics: the speed needed to reach jumpHeight is √(2·g·h). Works with any Rigidbody mass.
        float jumpSpeed = Mathf.Sqrt(2f * Physics.gravity.magnitude * jumpHeight);
        Vector3 velocity = rb.linearVelocity;
        rb.linearVelocity = new Vector3(velocity.x, jumpSpeed, velocity.z);

        if (animator != null) animator.SetTrigger(JumpHash);
    }

    private bool CheckGround()
    {
        // A small sphere at the feet, slightly poking below them.
        Vector3 origin = groundCheck != null
            ? groundCheck.position
            : transform.position + Vector3.up * (groundCheckRadius - 0.05f);
        return Physics.CheckSphere(origin, groundCheckRadius, groundMask, QueryTriggerInteraction.Ignore);
    }

    // ---------- Animation ----------

    private void UpdateAnimator()
    {
        if (animator == null) return;

        // The REAL velocity, in the character's own space, measured in "walks":
        //   MoveY = forward/back, MoveX = right/left. 1 = walking, runSpeed/moveSpeed (2.5) = running.
        //   Walk into a wall and the legs stop too.
        Vector3 velocity = rb.linearVelocity;
        velocity.y = 0f;
        Vector3 local = transform.InverseTransformDirection(velocity) / Mathf.Max(moveSpeed, 0.01f);

        animator.SetFloat(MoveXHash, local.x, animationDamping, Time.deltaTime);
        animator.SetFloat(MoveYHash, local.z, animationDamping, Time.deltaTime);
        animator.SetBool(IsGroundedHash, IsGrounded);
        animator.SetBool(IsTurningHash, isTurning);
        animator.SetFloat(TurnDirectionHash, turnDirection);

        if (speedUpWalkWhenRunning)
            animator.SetFloat(WalkAnimSpeedHash, Mathf.Max(1f, velocity.magnitude / Mathf.Max(moveSpeed, 0.01f)));
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = IsGrounded ? Color.green : Color.red;
        Vector3 origin = groundCheck != null
            ? groundCheck.position
            : transform.position + Vector3.up * (groundCheckRadius - 0.05f);
        Gizmos.DrawWireSphere(origin, groundCheckRadius);
    }
}
