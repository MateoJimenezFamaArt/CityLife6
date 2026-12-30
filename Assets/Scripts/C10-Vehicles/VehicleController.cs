using System.Collections;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using static Unity.Burst.Intrinsics.X86.Avx;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public class VehicleController : MonoBehaviour
{
    [Header("Vehiculo")]
    [SerializeField] private VehicleObject vehicleData;

    [Header("Punto de Salida y Entrada del conductor")]
    [SerializeField] private Transform driverAccess;

    [Header("Referencia de  camara")]
    [SerializeField] private Transform cameraTransform;

    private Rigidbody rb;
    private GameObject currentDriver;
    private PlayerInput driverInput;


    private Vector2 driveInput;
    private float currentSpeed = 0f;
    private int currentGearIndex = 0;
    

    //Temporizador 
    private float shifttimer = 0f;
    private bool isShifting = false;
    private bool isOccupied = false;


    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        
        if (cameraTransform == null && Camera.main != null) 
        {
            cameraTransform = Camera.main.transform;
        }
    }

    private void Update()
    {
        if (!isOccupied) return;

        // Gestor de timers
        if (isShifting)
        {
            shifttimer -= Time.deltaTime;
            if(shifttimer <= 0f)
            {
                isShifting = false;
            }
        }
    }

    private void FixedUpdate()
    {
        if (!isOccupied || vehicleData == null) return;
        HandleMechanicalPhysics();
    }

    private void HandleMechanicalPhysics() 
    {
        if (vehicleData.gears == null || vehicleData.gears.Length == 0) return;

        GearSettings currentGear = vehicleData.gears[currentGearIndex];

        // Con Respecto a Camara

        Vector3 camForward = cameraTransform.forward;
        Vector3 camRigth = cameraTransform.right;
        camForward.y = 0f;
        camRigth.y = 0f;
        camForward.Normalize();
        camRigth.Normalize();

        Vector3 driveDirection = (camForward * driveInput.y).normalized;

        float targetSpeed = 0f;

        if (driveInput.y > 0)  //para adelante
        {
            if (currentSpeed < currentGear.minSpeed && currentGearIndex > 0) 
            {
                targetSpeed = Mathf.Max(0f, currentSpeed - vehicleData.engineBoggedPenalty * Time.fixedDeltaTime);
            }
            else
            {
                 targetSpeed = currentGear.maxSpeed;
            }

            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, currentGear.acceleration * Time.fixedDeltaTime);
        }
        else if (driveInput.y < 0)  //para atrás
        {
            targetSpeed = -vehicleData.reverseMaxSpeed;
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, currentGear.acceleration * Time.fixedDeltaTime);
        }
        else // sin input
        {
            
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, 15f * Time.fixedDeltaTime);
        }

        if (isShifting) 
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, 5f * Time.fixedDeltaTime);
        }

        if (driveDirection.magnitude > 0.1f && Mathf.Abs(currentSpeed) > 0.1f) 
        {
            //rotar hacia donde se maneja
            Quaternion targetRotation = Quaternion.LookRotation(driveDirection * Mathf.Sign(currentSpeed));
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, vehicleData.turnSpeed * Time.fixedDeltaTime);
        }

        Vector3 moveVelocity = transform.forward * currentSpeed;
        rb.linearVelocity = new Vector3(moveVelocity.x, rb.linearVelocity.y, moveVelocity.z);
    }

    public void OnDrive(InputValue value) 
    {
        if (!isOccupied) return;
        driveInput = value.Get<Vector2>();
    }

    public void OnShiftUp(InputValue value) 
    {
        if (!isOccupied || isShifting || !value.isPressed) return;
        
        if (currentGearIndex < vehicleData.gears.Length - 1)
        {
            currentGearIndex++;
            isShifting = true;
            shifttimer = vehicleData.shiftDelay; // start timer
        }
    }

    public void OnShiftDown(InputValue value)
    {
        if (!isOccupied || isShifting || !value.isPressed) return;
        if (currentGearIndex > 0)
        {
            currentGearIndex--;
            isShifting = true;
            shifttimer = vehicleData.shiftDelay; // start timer
        }
    }

    public void OnInteract(InputValue value) 
    {
        if (isOccupied && value.isPressed) 
        {
            ExitVehicle();
        }
    }

    public void EnterVehicle(GameObject player, PlayerInput pInput) 
    {
        currentDriver = player;
        driverInput = pInput;
        isOccupied = true;

        //meter al player al carro
        player.transform.SetParent(transform);
        player.transform.localPosition = Vector3.zero;
        player.SetActive(false);

        //Action map cambio
        if (driverInput != null)
        {
            driverInput.SwitchCurrentActionMap("Vehicle");
        }
    }

    public void ExitVehicle() 
    {
        if (currentDriver != null) 
        {
            //Desemparentamos y posicionamos en el exit point
            currentDriver.transform.SetParent(null);
            Vector3 spawnPos = driverAccess != null ? driverAccess.position : transform.position + transform.right * 2f;
            currentDriver.transform.position = spawnPos;
            currentDriver.transform.rotation = transform.rotation;
            currentDriver.SetActive(true);

        }
    }
}
