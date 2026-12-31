using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Everything the PLAYER has to do to get in or out of a vehicle:
/// turn off on-foot movement, switch the input map, walk to the door,
/// play the Entering / Exiting Car animations, and undo it all on exit.
///
/// How the animations line up:
///   ENTER: the player WALKS around the car (a path the Vehicle gives us) to the Door Point and
///          plays "Entering Car" with root motion. TARGET MATCHING bends that root motion so the
///          body lands exactly on the seat, whatever the clip does. Then the Animator goes to "Driving".
///   EXIT:  still on the seat, the player plays "Exiting Car" and the clip moves the body out.
///          When it ends, the player snaps onto the Door Point and walks off.
/// If there is no animation, it just slides in and out like before.
///
/// Put this on the player's root object.
/// </summary>
public class PlayerDriver : MonoBehaviour
{
    [Header("Paused while driving")]
    [Tooltip("Your on-foot scripts, e.g. PlayerController.")]
    [SerializeField] private Behaviour[] onFootBehaviours;

    [Header("Input Action Maps")]
    [SerializeField] private string onFootActionMap = "Player";
    [SerializeField] private string vehicleActionMap = "Vehicle";
    [Tooltip("Maps that stay ON in every mode, e.g. a 'Camera' map holding Look, so the camera works on foot AND driving.")]
    [SerializeField] private string[] alwaysOnActionMaps = { "Camera" };

    [Header("Animator")]
    [Tooltip("The Animator on the character model. Empty = found automatically.")]
    [SerializeField] private Animator animator;
    [SerializeField] private string drivingBoolParam = "IsDriving";
    [SerializeField] private string enterTriggerParam = "EnterVehicle";
    [SerializeField] private string exitTriggerParam = "ExitVehicle";
    [Tooltip("Tag written on the 'Entering Car' state in the Animator.")]
    [SerializeField] private string enterStateTag = "Enter";
    [Tooltip("Tag written on the 'Exiting Car' state in the Animator.")]
    [SerializeField] private string exitStateTag = "Exit";
    [Tooltip("Float set to 1 while walking up to the door, so the legs move.")]
    [SerializeField] private string approachWalkParam = "MoveY";

    [Header("Walking to the door")]
    [Tooltip("Same as the PlayerController's moveSpeed, so the walk looks the same.")]
    [SerializeField] private float approachSpeed = 1.8f;
    [SerializeField] private float approachTurnSpeed = 540f;

    [Header("Target Matching (Entering Car)")]
    [Tooltip("ON: bend the clip's root motion so the body ends exactly on the seat. Needs Bake Into Pose OFF on the Entering Car clip.")]
    [SerializeField] private bool matchSeatWithRootMotion = true;
    [Tooltip("Part of the clip (0..1) during which the body is pulled toward the seat.")]
    [SerializeField, Range(0f, 1f)] private float matchStart = 0.2f;
    [SerializeField, Range(0f, 1f)] private float matchEnd = 0.85f;
    [Tooltip("Safety limit: never wait longer than this for an animation.")]
    [SerializeField] private float maxAnimationWait = 6f;

    public bool IsDriving { get; private set; }
    public string CurrentControlScheme => playerInput != null ? playerInput.currentControlScheme : null;

    private PlayerInput playerInput;
    private CharacterController characterController;
    private Rigidbody body;
    private Transform originalParent;
    private RigidbodyInterpolation savedInterpolation;
    private bool savedRootMotion;
    private VehicleDoor currentDoor;
    private Vector3 modelLocalPosition;
    private Quaternion modelLocalRotation;

    private void Awake()
    {
        playerInput = GetComponentInParent<PlayerInput>();
        characterController = GetComponent<CharacterController>();
        body = GetComponent<Rigidbody>();

        if (animator == null)
        {
            // Skip empty Animators (e.g. one added by mistake on the root).
            foreach (Animator candidate in GetComponentsInChildren<Animator>())
            {
                if (candidate.runtimeAnimatorController != null) { animator = candidate; break; }
            }
        }
    }

    private void Start()
    {
        if (playerInput == null || playerInput.actions == null)
            Debug.LogError($"{name}: PlayerDriver needs a PlayerInput with an Input Actions asset assigned " +
                           "(Player Input → Actions).", this);

        EnableAlwaysOnMaps();
        if (animator != null)
        {
            modelLocalPosition = animator.transform.localPosition;
            modelLocalRotation = animator.transform.localRotation;
        }
    }

    // Called by CarDoorAnimationEvents (Animation Events on the car clips).
    public void OpenCarDoor() { if (currentDoor != null) currentDoor.Open(); }
    public void CloseCarDoor() { if (currentDoor != null) currentDoor.Close(); }

    /// <summary>Finds an action in the vehicle map, e.g. "Drive" → "Vehicle/Drive".</summary>
    public InputAction FindVehicleAction(string actionName)
    {
        return playerInput.actions.FindAction($"{vehicleActionMap}/{actionName}", throwIfNotFound: true);
    }

    // ---------- Getting in ----------

    /// <summary>
    /// Walk the path to the door, play the enter animation, end up on the seat. Use with "yield return".
    /// </summary>
    /// <param name="path">Waypoints around the car (from Vehicle). Can be empty.</param>
    /// <param name="carDoor">The door to open/close from Animation Events. Can be null.</param>
    public IEnumerator EnterVehicle(Transform seat, Transform doorPoint, IList<Vector3> path, VehicleDoor carDoor, float fallbackDuration)
    {
        IsDriving = true;
        currentDoor = carDoor;
        SetOnFootEnabled(false);
        SwitchMap(vehicleActionMap);
        originalParent = transform.parent;

        bool animated = doorPoint != null && HasParameter(enterTriggerParam);

        if (animated)
        {
            // 1) Walk AROUND the car to the door (on the ground, at our own height).
            yield return WalkPath(path, doorPoint.position, FlatRotation(doorPoint));

            // 2) Parent to the seat (so we move with the car) but stay at the door, then play the clip.
            transform.SetParent(seat, worldPositionStays: true);
            SetBool(drivingBoolParam, true);
            yield return PlayEnterClip(seat);
        }
        else
        {
            transform.SetParent(seat, worldPositionStays: true);
            SetBool(drivingBoolParam, true);
            yield return MoveToSeat(fallbackDuration);
        }

        // 3) Put the root on the seat and the model back under it. If target matching
        //    worked, the model is already there, so nothing visibly moves.
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        ResetModelPose();
    }

    private IEnumerator WalkPath(IList<Vector3> path, Vector3 doorPosition, Quaternion doorRotation)
    {
        var targets = new List<Vector3>();
        if (path != null) targets.AddRange(path);
        targets.Add(doorPosition);

        float groundY = transform.position.y;
        SetFloat(approachWalkParam, 1f);

        foreach (Vector3 waypoint in targets)
        {
            Vector3 target = new Vector3(waypoint.x, groundY, waypoint.z);
            while ((target - transform.position).sqrMagnitude > 0.0025f) // 5 cm
            {
                Vector3 toTarget = target - transform.position;
                if (toTarget.sqrMagnitude > 0.0001f)
                {
                    Quaternion face = Quaternion.LookRotation(new Vector3(toTarget.x, 0f, toTarget.z));
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, face, approachTurnSpeed * Time.deltaTime);
                }
                transform.position = Vector3.MoveTowards(transform.position, target, approachSpeed * Time.deltaTime);
                yield return null;
            }
        }

        // Turn on the spot to face the way the clip expects.
        SetFloat(approachWalkParam, 0f);
        while (Quaternion.Angle(transform.rotation, doorRotation) > 1f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, doorRotation, approachTurnSpeed * Time.deltaTime);
            yield return null;
        }
    }

    private IEnumerator PlayEnterClip(Transform seat)
    {
        animator.SetTrigger(enterTriggerParam);

        // Wait until we're fully inside the state (target matching can't start mid-transition).
        float timer = 0f;
        while (!animator.GetCurrentAnimatorStateInfo(0).IsTag(enterStateTag) || animator.IsInTransition(0))
        {
            timer += Time.deltaTime;
            if (timer > 1f)
            {
                Debug.LogWarning($"Animator never reached a state tagged '{enterStateTag}'. Check the tag and the '{enterTriggerParam}' transition.", this);
                yield break;
            }
            yield return null;
        }

        if (matchSeatWithRootMotion)
        {
            // TARGET MATCHING: Unity bends the clip's root motion so that, between matchStart and
            // matchEnd, the character's root slides onto the seat (position AND rotation).
            animator.applyRootMotion = true;
            float now = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            float start = Mathf.Max(matchStart, now + 0.01f);
            float end = Mathf.Max(matchEnd, start + 0.05f);
            // The seat marks where the PLAYER ROOT goes, but target matching moves the MODEL.
            // If the model sits offset under the root (e.g. Y = -1.3), aim for where the model
            // will be once the root is on the seat. Otherwise he ends up that far off (on the roof).
            Vector3 modelTargetPosition = seat.TransformPoint(modelLocalPosition);
            Quaternion modelTargetRotation = seat.rotation * modelLocalRotation;

            animator.MatchTarget(modelTargetPosition, modelTargetRotation, AvatarTarget.Root,
                                 new MatchTargetWeightMask(Vector3.one, 1f), start, end);
        }

        yield return WaitForStateToFinish(enterStateTag, timer);
        animator.applyRootMotion = false;
    }

    private void ResetModelPose()
    {
        if (animator == null) return;
        animator.transform.localPosition = modelLocalPosition;
        animator.transform.localRotation = modelLocalRotation;
    }

    // ---------- Getting out ----------

    /// <summary>Play the exit animation, end up at the door. Use with "yield return".</summary>
    public IEnumerator ExitVehicle(Vector3 exitPosition, Quaternion exitRotation, float duration, VehicleDoor carDoor)
    {
        currentDoor = carDoor;
        SetBool(drivingBoolParam, false);
        bool animated = HasParameter(exitTriggerParam);

        // Still parented to the seat: the clip moves the body out of the car.
        if (animated) yield return PlayAndWait(exitTriggerParam, exitStateTag);

        transform.SetParent(originalParent, worldPositionStays: true);

        if (animated) transform.SetPositionAndRotation(exitPosition, exitRotation);
        else yield return MoveTo(exitPosition, exitRotation, duration);

        SetOnFootEnabled(true);
        SwitchMap(onFootActionMap);
        IsDriving = false;
        currentDoor = null;
    }

    // ---------- Helpers ----------

    /// <summary>Fire a trigger, wait for the state with this tag to start, then wait for it to finish.</summary>
    private IEnumerator PlayAndWait(string trigger, string stateTag)
    {
        animator.SetTrigger(trigger);
        float timer = 0f;

        // Wait for the transition INTO the state.
        while (!animator.GetCurrentAnimatorStateInfo(0).IsTag(stateTag))
        {
            timer += Time.deltaTime;
            if (timer > 0.75f)
            {
                Debug.LogWarning($"Animator never reached a state tagged '{stateTag}'. Check the tag and the '{trigger}' transition.", this);
                yield break;
            }
            yield return null;
        }

        yield return WaitForStateToFinish(stateTag, timer);
    }

    /// <summary>Wait until the clip has played to the end (or the Animator left the state).</summary>
    private IEnumerator WaitForStateToFinish(string stateTag, float timer)
    {
        while (timer < maxAnimationWait)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            if (!info.IsTag(stateTag) || info.normalizedTime >= 1f) yield break;
            timer += Time.deltaTime;
            yield return null;
        }
    }

    private IEnumerator MoveTo(Vector3 position, Quaternion rotation, float duration)
    {
        Vector3 startPos = transform.position;
        Quaternion startRot = transform.rotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(duration, 0.01f))
        {
            transform.SetPositionAndRotation(Vector3.Lerp(startPos, position, t), Quaternion.Slerp(startRot, rotation, t));
            yield return null;
        }
        transform.SetPositionAndRotation(position, rotation);
    }

    private IEnumerator MoveToSeat(float duration)
    {
        // In LOCAL space, so it still works if the car moves.
        Vector3 startPos = transform.localPosition;
        Quaternion startRot = transform.localRotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(duration, 0.01f))
        {
            transform.localPosition = Vector3.Lerp(startPos, Vector3.zero, t);
            transform.localRotation = Quaternion.Slerp(startRot, Quaternion.identity, t);
            yield return null;
        }
    }

    private static Quaternion FlatRotation(Transform t) => Quaternion.Euler(0f, t.eulerAngles.y, 0f);

    // Only touch parameters that exist, so a missing one never spams warnings.
    private bool HasParameter(string paramName)
    {
        if (animator == null || string.IsNullOrEmpty(paramName)) return false;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == paramName) return true;
        }
        return false;
    }

    private void SetBool(string paramName, bool value) { if (HasParameter(paramName)) animator.SetBool(paramName, value); }
    private void SetFloat(string paramName, float value) { if (HasParameter(paramName)) animator.SetFloat(paramName, value); }

    /// <summary>SwitchCurrentActionMap turns the old map OFF; maps listed in Always On come back on.</summary>
    private void SwitchMap(string mapName)
    {
        playerInput.SwitchCurrentActionMap(mapName);
        EnableAlwaysOnMaps();
    }

    private void EnableAlwaysOnMaps()
    {
        if (playerInput == null || playerInput.actions == null || alwaysOnActionMaps == null) return;
        foreach (string mapName in alwaysOnActionMaps)
        {
            InputActionMap map = playerInput.actions.FindActionMap(mapName);
            if (map != null) map.Enable();
        }
    }

    private void SetOnFootEnabled(bool enabledOnFoot)
    {
        if (onFootBehaviours != null)
        {
            foreach (Behaviour behaviour in onFootBehaviours)
            {
                if (behaviour != null) behaviour.enabled = enabledOnFoot;
            }
        }

        // A CharacterController overrides our position every frame, so it must be off while seated.
        if (characterController != null) characterController.enabled = enabledOnFoot;

        // A player Rigidbody would fight the car's physics.
        if (body != null)
        {
            if (!enabledOnFoot)
            {
                savedInterpolation = body.interpolation;
                body.linearVelocity = Vector3.zero; // must be done BEFORE it becomes kinematic
            }
            body.isKinematic = !enabledOnFoot;
            body.detectCollisions = enabledOnFoot;
            if (enabledOnFoot) body.linearVelocity = Vector3.zero;

            // JITTER FIX: an interpolated Rigidbody snaps back to its OWN physics position,
            // fighting the car it's parented to. Off while seated.
            body.interpolation = enabledOnFoot ? savedInterpolation : RigidbodyInterpolation.None;
        }

        // Root motion would move the player on top of our own positioning.
        if (animator != null)
        {
            if (!enabledOnFoot) savedRootMotion = animator.applyRootMotion;
            animator.applyRootMotion = enabledOnFoot && savedRootMotion;
        }
    }
}
