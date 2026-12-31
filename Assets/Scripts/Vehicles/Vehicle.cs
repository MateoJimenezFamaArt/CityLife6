using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Connects the pieces:
///   Player presses Interact → Vehicle.Interact → driver gets in → driver's input goes to the motor.
///
/// It's an IInteractable, so the PlayerInteractor treats it like any other interactable.
/// </summary>
[RequireComponent(typeof(VehicleMotor))]
public class Vehicle : MonoBehaviour, IInteractable
{
    [Header("Seat & exit")]
    [SerializeField] private Transform driverSeat;
    [Tooltip("DOOR POINT: where the player stands to start the Entering Car animation, and where they end up after Exiting Car. If empty: 2 m to the car's right, with no enter animation.")]
    [SerializeField] private Transform exitPoint;
    [Tooltip("Seconds to slide into the seat, ONLY used if there's no enter animation.")]
    [SerializeField] private float enterDuration = 0.6f;
    [SerializeField] private float exitDuration = 0.35f;
    [Tooltip("You can't jump out above this speed (km/h).")]
    [SerializeField] private float maxExitSpeed = 10f;

    [Header("Door & walking around the car")]
    [Tooltip("Optional: the driver door (a VehicleDoor on its hinge).")]
    [SerializeField] private VehicleDoor driverDoor;
    [Tooltip("The car's main box collider, used to walk AROUND the car. Empty = the BoxCollider on this object.")]
    [SerializeField] private BoxCollider bodyCollider;
    [Tooltip("How far from the car body the player walks (m).")]
    [SerializeField] private float walkAroundMargin = 0.6f;

    [Header("Action names inside the Vehicle action map")]
    [SerializeField] private string driveAction = "Drive";
    [SerializeField] private string shiftUpAction = "ShiftUp";
    [SerializeField] private string shiftDownAction = "ShiftDown";
    [SerializeField] private string exitAction = "Interact";
    [SerializeField] private string clutchAction = "Clutch";

    [Header("Camera (optional)")]
    [Tooltip("Leave empty: it finds the CameraFovController on your Cinemachine camera.")]
    [SerializeField] private CameraFovController cameraFov;
    [SerializeField] private float drivingFov = 72f;
    [Tooltip("What the FreeLook orbits while driving (e.g. a CameraTarget child of the car). Empty = keep following the player.")]
    [SerializeField] private Transform cameraTarget;

    /// <summary>Other systems (HUD, audio, missions) can listen to these.</summary>
    public event Action<Vehicle> DriverEntered;
    public event Action<Vehicle> DriverExited;

    public bool IsOccupied => driver != null;
    public VehicleMotor Motor => motor;

    private VehicleMotor motor;
    private PlayerDriver driver;
    private bool isTransitioning;
    private InputAction drive, shiftUp, shiftDown, exit, clutch;

    // Key names for the HUD, e.g. "Left Shift" on keyboard or "RB" on a gamepad.
    public string ShiftUpKey => KeyName(shiftUp);
    public string ShiftDownKey => KeyName(shiftDown);
    public string DriveKeys => KeyName(drive);
    public string ExitKey => KeyName(exit);
    public string ClutchKey => KeyName(clutch);

    private string KeyName(InputAction action)
    {
        if (action == null) return "-";

        // Show only the keys for the device being used right now (keyboard OR gamepad).
        string scheme = driver != null ? driver.CurrentControlScheme : null;
        if (!string.IsNullOrEmpty(scheme))
        {
            string forScheme = action.GetBindingDisplayString(InputBinding.MaskByGroup(scheme));
            if (!string.IsNullOrEmpty(forScheme)) return forScheme;
        }
        return action.GetBindingDisplayString();
    }

    private void Awake()
    {
        motor = GetComponent<VehicleMotor>();
        if (bodyCollider == null) bodyCollider = GetComponent<BoxCollider>();
        if (cameraFov == null)
            cameraFov = FindFirstObjectByType<CameraFovController>();
    }

    // ---------- IInteractable ----------

    public string InteractionPrompt => $"Drive {motor.Data.vehicleName}";

    public bool CanInteract(PlayerInteractor interactor) =>
        motor.enabled && !IsOccupied && !isTransitioning && interactor.Driver != null;

    public void Interact(PlayerInteractor interactor)
    {
        if (CanInteract(interactor)) StartCoroutine(EnterRoutine(interactor.Driver));
    }

    // ---------- Driving ----------

    private void Update()
    {
        if (!IsOccupied || isTransitioning) return;

        // We READ the driver's actions directly (polling). This works whatever
        // "Behavior" the PlayerInput uses, because PlayerInput only sends messages
        // to the player's own GameObject — never to the car.
        motor.SetInput(drive.ReadValue<Vector2>());
        motor.SetClutchInput(clutch.ReadValue<float>());
        if (shiftUp.WasPressedThisFrame()) motor.ShiftUp();
        if (shiftDown.WasPressedThisFrame()) motor.ShiftDown();

        if (exit.WasPressedThisFrame())
        {
            if (Mathf.Abs(motor.SpeedKmh) <= maxExitSpeed) StartCoroutine(ExitRoutine());
            else Debug.Log("Slow down before getting out!");
        }
    }

    private IEnumerator EnterRoutine(PlayerDriver newDriver)
    {
        isTransitioning = true;
        driver = newDriver;

        Transform seat = driverSeat != null ? driverSeat : transform;
        List<Vector3> path = BuildPathToDoor(driver.transform.position);
        yield return driver.EnterVehicle(seat, exitPoint, path, driverDoor, enterDuration);
        if (driverDoor != null) driverDoor.Close(); // safety, in case the clip has no Close event

        drive = driver.FindVehicleAction(driveAction);
        shiftUp = driver.FindVehicleAction(shiftUpAction);
        shiftDown = driver.FindVehicleAction(shiftDownAction);
        exit = driver.FindVehicleAction(exitAction);
        clutch = driver.FindVehicleAction(clutchAction);

        motor.StartEngine();
        if (cameraFov != null)
        {
            cameraFov.SetFov(drivingFov);
            cameraFov.SetFollowTarget(cameraTarget);
        }

        isTransitioning = false;
        DriverEntered?.Invoke(this);
    }

    private IEnumerator ExitRoutine()
    {
        isTransitioning = true;
        motor.StopEngine(); // the car brakes to a stop by itself

        Vector3 position = exitPoint != null ? exitPoint.position : transform.position + transform.right * 2f;
        float yaw = exitPoint != null ? exitPoint.eulerAngles.y : transform.eulerAngles.y;
        yield return driver.ExitVehicle(position, Quaternion.Euler(0f, yaw, 0f), exitDuration, driverDoor);
        if (driverDoor != null) driverDoor.Close(); // safety

        if (cameraFov != null)
        {
            cameraFov.ResetFov();
            cameraFov.ResetFollowTarget();
        }

        driver = null;
        drive = shiftUp = shiftDown = exit = clutch = null;
        isTransitioning = false;
        DriverExited?.Invoke(this);
    }

    // ---------- Walking around the car ----------

    /// <summary>
    /// Waypoints from where the player stands to the door, going AROUND the car body.
    /// Worked out in the car's own space: x = left/right, z = front/back.
    /// </summary>
    private List<Vector3> BuildPathToDoor(Vector3 playerPosition)
    {
        var path = new List<Vector3>();
        if (exitPoint == null || bodyCollider == null) return path;

        // The car body as a rectangle seen from above, grown by the margin.
        Vector3 center = bodyCollider.center;
        Vector3 half = bodyCollider.size * 0.5f;
        float minX = center.x - half.x - walkAroundMargin, maxX = center.x + half.x + walkAroundMargin;
        float minZ = center.z - half.z - walkAroundMargin, maxZ = center.z + half.z + walkAroundMargin;

        Vector3 player = transform.InverseTransformPoint(playerPosition);
        Vector3 door = transform.InverseTransformPoint(exitPoint.position);

        bool doorOnLeft = door.x < center.x;
        float doorSideX = doorOnLeft ? minX : maxX;
        float otherSideX = doorOnLeft ? maxX : minX;

        // Already standing on the door's side of the car? Walk straight there.
        bool onDoorSide = doorOnLeft ? player.x <= doorSideX : player.x >= doorSideX;
        if (onDoorSide) return path;

        // Otherwise go round the front or the back, whichever is shorter.
        float viaFront = Mathf.Abs(player.z - maxZ) + Mathf.Abs(door.z - maxZ);
        float viaBack = Mathf.Abs(player.z - minZ) + Mathf.Abs(door.z - minZ);
        float cornerZ = viaFront <= viaBack ? maxZ : minZ;

        bool alreadyInFrontOrBehind = player.z > maxZ || player.z < minZ;
        if (!alreadyInFrontOrBehind) path.Add(ToWorld(otherSideX, cornerZ)); // far corner first
        path.Add(ToWorld(doorSideX, cornerZ));                                 // then the door-side corner
        return path;
    }

    private Vector3 ToWorld(float x, float z) => transform.TransformPoint(new Vector3(x, 0f, z));

    private void OnDrawGizmosSelected()
    {
        // Door point: a sphere where the feet go, and an arrow for the way the player faces.
        if (exitPoint != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(exitPoint.position, 0.15f);
            Gizmos.DrawRay(exitPoint.position, exitPoint.forward * 0.8f);
        }

        // The walk-around rectangle.
        BoxCollider box = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.matrix = transform.localToWorldMatrix;
        Vector3 size = box.size + new Vector3(walkAroundMargin * 2f, 0f, walkAroundMargin * 2f);
        Gizmos.DrawWireCube(new Vector3(box.center.x, 0.02f, box.center.z), new Vector3(size.x, 0f, size.z));
    }
}
