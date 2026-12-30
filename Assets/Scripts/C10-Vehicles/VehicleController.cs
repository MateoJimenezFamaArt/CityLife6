using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public class VehicleController : MonoBehaviour
{
    [Header("Vehiculo")]
    [SerializeField] private VehicleObject vehicleData;

    [Header("Punto de Salida y Entrada del conductor")]
    [SerializeField] private Transform driverSeat;
    [SerializeField] private Transform driverAccess;

    [Header("Animación del Conductor (Opcional)")]
    [SerializeField] private string drivingBoolParam = "IsDriving";
    [SerializeField] private string enterTriggerParam = "EnterVehicle";
    [SerializeField] private float enterAnimDuration = 0.6f;

    [Header("Componentes a Pausar al Conducir")]
    [Tooltip("Arrastra aquí tu script de movimiento a pie (ej. PlayerMovement).")]
    [SerializeField] private Behaviour[] disablePlayerBehavioursWhileDriving;
    [SerializeField] private bool disableCharacterControllerWhileDriving = true;

    [Header("Cámara / Zoom (Opcional)")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private float normalFov = 60f;
    [SerializeField] private float drivingFov = 72f;
    [SerializeField] private float zoomSpeed = 6f;

    [Header("Input Action Maps")]
    [SerializeField] private string playerActionMap = "Player";
    [SerializeField] private string vehicleActionMap = "Vehicle";
    [SerializeField] private float enterExitCooldown = 0.25f;

    public bool IsOccupied => isOccupied;
    public int CurrentGearIndex => currentGearIndex;

    private Rigidbody rb;
    private GameObject currentDriver;
    private PlayerInput driverInput;
    private Animator driverAnimator;
    private CharacterController driverCharacterController;

    private Vector2 driveInput;
    private float currentSpeed = 0f;
    private int currentGearIndex = 0;

    private float shiftTimer = 0f;
    private bool isShifting = false;
    private bool isOccupied = false;
    private bool isEnteringOrExiting = false;
    private float stateCooldownTimer = 0f;
    private Coroutine transitionRoutine;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }
        if (targetCamera != null)
        {
            normalFov = targetCamera.fieldOfView;
        }
    }

    private void Update()
    {
        if (stateCooldownTimer > 0f)
        {
            stateCooldownTimer -= Time.deltaTime;
        }

        if (targetCamera != null)
        {
            float desiredFov = isOccupied ? drivingFov : normalFov;
            targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, desiredFov, zoomSpeed * Time.deltaTime);
        }

        if (!isOccupied || isEnteringOrExiting) return;

        if (isShifting)
        {
            shiftTimer -= Time.deltaTime;
            if (shiftTimer <= 0f)
            {
                isShifting = false;
            }
        }
    }

    private void FixedUpdate()
    {
        if (!isOccupied || isEnteringOrExiting || vehicleData == null) return;
        HandleMechanicalPhysics();
    }

    private void HandleMechanicalPhysics()
    {
        if (vehicleData.gears == null || vehicleData.gears.Length == 0) return;

        currentGearIndex = Mathf.Clamp(currentGearIndex, 0, vehicleData.gears.Length - 1);
        GearSettings currentGear = vehicleData.gears[currentGearIndex];

        float throttle = driveInput.y;
        float steer = driveInput.x;

        if (throttle > 0.01f)
        {
            if (currentSpeed < currentGear.minSpeed && currentGearIndex > 0)
            {
                currentSpeed = Mathf.MoveTowards(
                    currentSpeed,
                    0f,
                    vehicleData.engineBoggedPenalty * Time.fixedDeltaTime
                );
            }
            else
            {
                currentSpeed = Mathf.MoveTowards(
                    currentSpeed,
                    currentGear.maxSpeed,
                    currentGear.acceleration * Time.fixedDeltaTime
                );
            }
        }
        else if (throttle < -0.01f)
        {
            float reverseAccel = currentGear.acceleration > 0.1f ? currentGear.acceleration : 6f;
            currentSpeed = Mathf.MoveTowards(
                currentSpeed,
                -vehicleData.reverseMaxSpeed,
                reverseAccel * Time.fixedDeltaTime
            );
        }
        else
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, 12f * Time.fixedDeltaTime);
        }

        if (isShifting)
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, 4f * Time.fixedDeltaTime);
        }

        float speedFactor = Mathf.Clamp01(Mathf.Abs(currentSpeed) / 5f);
        float reverseSign = currentSpeed < -0.1f ? -1f : 1f;
        if (Mathf.Abs(steer) > 0.01f && speedFactor > 0.01f)
        {
            float yawDelta = steer * vehicleData.turnSpeed * speedFactor * reverseSign * Time.fixedDeltaTime;
            rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, yawDelta, 0f));
        }

        Vector3 moveVelocity = transform.forward * currentSpeed;
        rb.linearVelocity = new Vector3(moveVelocity.x, rb.linearVelocity.y, moveVelocity.z);
    }

    public void OnDrive(InputValue value)
    {
        if (!isOccupied || isEnteringOrExiting) return;
        driveInput = value.Get<Vector2>();
    }

    public void OnShiftUp(InputValue value)
    {
        if (!isOccupied || isEnteringOrExiting || isShifting || !value.isPressed || vehicleData == null) return;

        if (currentGearIndex < vehicleData.gears.Length - 1)
        {
            currentGearIndex++;
            isShifting = true;
            shiftTimer = vehicleData.shiftDelay;
        }
    }

    public void OnShiftDown(InputValue value)
    {
        if (!isOccupied || isEnteringOrExiting || isShifting || !value.isPressed || vehicleData == null) return;

        if (currentGearIndex > 0)
        {
            currentGearIndex--;
            isShifting = true;
            shiftTimer = vehicleData.shiftDelay;
        }
    }

    public void OnInteract(InputValue value)
    {
        if (isOccupied && !isEnteringOrExiting && value.isPressed && stateCooldownTimer <= 0f)
        {
            ExitVehicle();
        }
    }

    public void EnterVehicle(GameObject player, PlayerInput pInput)
    {
        if (isOccupied || isEnteringOrExiting || stateCooldownTimer > 0f) return;

        if (transitionRoutine != null) StopCoroutine(transitionRoutine);
        transitionRoutine = StartCoroutine(EnterRoutine(player, pInput));
    }

    public void ExitVehicle()
    {
        if (!isOccupied || isEnteringOrExiting || stateCooldownTimer > 0f) return;

        if (transitionRoutine != null) StopCoroutine(transitionRoutine);
        transitionRoutine = StartCoroutine(ExitRoutine());
    }

    private IEnumerator EnterRoutine(GameObject player, PlayerInput pInput)
    {
        isOccupied = true;
        isEnteringOrExiting = true;
        stateCooldownTimer = enterExitCooldown;

        currentDriver = player;
        driverInput = pInput;
        driveInput = Vector2.zero;
        currentSpeed = 0f;
        currentGearIndex = 0;
        isShifting = false;
        shiftTimer = 0f;

        PlayerInteraction interaction = player.GetComponent<PlayerInteraction>();
        if (interaction != null) interaction.SetInVehicle(true);

        SetPlayerOnFootState(player, activeOnFoot: false);

        if (driverInput != null && !string.IsNullOrEmpty(vehicleActionMap))
        {
            driverInput.SwitchCurrentActionMap(vehicleActionMap);
        }

        Transform seat = driverSeat != null ? driverSeat : transform;
        player.transform.SetParent(seat);

        driverAnimator = player.GetComponentInChildren<Animator>();
        if (driverAnimator != null)
        {
            if (!string.IsNullOrEmpty(enterTriggerParam)) driverAnimator.SetTrigger(enterTriggerParam);
            if (!string.IsNullOrEmpty(drivingBoolParam)) driverAnimator.SetBool(drivingBoolParam, true);
        }

        Vector3 startPos = player.transform.position;
        Quaternion startRot = player.transform.rotation;
        float elapsed = 0f;

        while (elapsed < enterAnimDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / enterAnimDuration);
            player.transform.position = Vector3.Lerp(startPos, seat.position, t);
            player.transform.rotation = Quaternion.Slerp(startRot, seat.rotation, t);
            yield return null;
        }

        player.transform.localPosition = Vector3.zero;
        player.transform.localRotation = Quaternion.identity;

        isEnteringOrExiting = false;
    }

    private IEnumerator ExitRoutine()
    {
        isEnteringOrExiting = true;
        stateCooldownTimer = enterExitCooldown;
        driveInput = Vector2.zero;
        rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);

        if (currentDriver != null)
        {
            Transform exitPoint = driverAccess != null ? driverAccess : transform;
            Vector3 targetPos = driverAccess != null
                ? driverAccess.position
                : transform.position + transform.right * 2f;

            currentDriver.transform.SetParent(null);

            if (driverAnimator != null && !string.IsNullOrEmpty(drivingBoolParam))
            {
                driverAnimator.SetBool(drivingBoolParam, false);
            }

            Vector3 startPos = currentDriver.transform.position;
            float elapsed = 0f;
            float exitDuration = Mathf.Min(0.35f, enterAnimDuration);

            while (elapsed < exitDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / exitDuration);
                currentDriver.transform.position = Vector3.Lerp(startPos, targetPos, t);
                yield return null;
            }

            currentDriver.transform.position = targetPos;
            currentDriver.transform.rotation = Quaternion.Euler(0f, exitPoint.eulerAngles.y, 0f);

            SetPlayerOnFootState(currentDriver, activeOnFoot: true);

            PlayerInteraction interaction = currentDriver.GetComponent<PlayerInteraction>();
            if (interaction != null) interaction.SetInVehicle(false);
        }

        if (driverInput != null && !string.IsNullOrEmpty(playerActionMap))
        {
            driverInput.SwitchCurrentActionMap(playerActionMap);
        }

        isOccupied = false;
        isEnteringOrExiting = false;
        currentSpeed = 0f;
        currentGearIndex = 0;
        isShifting = false;
        shiftTimer = 0f;
        currentDriver = null;
        driverInput = null;
        driverAnimator = null;
    }

    private void SetPlayerOnFootState(GameObject player, bool activeOnFoot)
    {
        if (disablePlayerBehavioursWhileDriving != null)
        {
            foreach (var b in disablePlayerBehavioursWhileDriving)
            {
                if (b != null) b.enabled = activeOnFoot;
            }
        }

        if (disableCharacterControllerWhileDriving)
        {
            driverCharacterController = player.GetComponent<CharacterController>();
            if (driverCharacterController != null)
            {
                driverCharacterController.enabled = activeOnFoot;
            }
        }

        Rigidbody playerRb = player.GetComponent<Rigidbody>();
        if (playerRb != null)
        {
            playerRb.isKinematic = !activeOnFoot;
            playerRb.detectCollisions = activeOnFoot;
        }
    }
}