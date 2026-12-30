using System;
using UnityEngine;
using UnityEngine.InputSystem; // Event-driven New Input System

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(PlayerInput))]
public class PlayerController : MonoBehaviour 
{
    [Header("Configuración de Movimiento Físico")]
    [SerializeField] private float moveSpeed = 6.0f; 
    [SerializeField] private float rotationSpeed = 720.0f; 
    [SerializeField] private float jumpForce = 6.0f;

    [Header("Detección de Suelo")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private float groundDistance = 0.3f;
    [SerializeField] private LayerMask groundMask;

    [Header("Referencia de Camara")]
    [SerializeField] private Transform cameraTransform;

    private Rigidbody rb; 
    private Animator animator; 
    private Vector2 inputDirection; 
    private bool isGrounded;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        animator = GetComponent<Animator>();

        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;

        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        CursorLockMode cursorLockMode = CursorLockMode.Locked;
        Cursor.lockState = cursorLockMode;

        if (cameraTransform == null)
        {
            cameraTransform = Camera.main.transform;
        }
    }

    //EVENT -DRIVEN INPUT SYSTEM
    public void OnMove(InputValue value)
    {
        //Save the input direction recieved from the player
        inputDirection = value.Get<Vector2>();
    }

    public void OnJump(InputValue value)
    {
        if (value.isPressed && isGrounded)
        {
            //Add vertical force to the rb to jump
            rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);

            //Animatinos
            animator.SetTrigger("Jump");
        }
    }

    private void Update()
    {
        if (groundCheck != null)
        {
            isGrounded = Physics.CheckSphere(groundCheck.position, groundDistance, groundMask);
        }
        else 
        {
            isGrounded = Physics.Raycast(transform.position, Vector3.down, 1.1f);
        }

        //Animations
        animator.SetFloat("Speed", inputDirection.magnitude);
        animator.SetBool("IsGrounded", isGrounded);
    }

    private void FixedUpdate()
    {
        HandlePhysicsMovement();
    }

    private void HandlePhysicsMovement()
    {
            if (inputDirection.magnitude <= 0.1f)
            {
                rb.linearVelocity = new Vector3(0, rb.linearVelocity.y, 0);
            }

        //Movement realtive to camera

        Vector3 camForward = cameraTransform.forward;
        Vector3 camRight = cameraTransform.right;

        //Aplanamos el eje Y para que la camara no afecte la altura del movimiento
        camForward.y = 0f;
        camRight.y = 0f;

        //Normalizamos los vectores para que tengan una magnitud de 1 (direccionales)
        camForward.Normalize();
        camRight.Normalize();

        //Direccion basada en donde el jugador esta mirando (normalizado por que solo es la direccion)
        Vector3 moveDirection = (camForward * inputDirection.y + camRight * inputDirection.x).normalized;    

        if (moveDirection.magnitude >= 0.1f) 
        {
            //Rotar hacia la direccion de movimiento
            float targetAngle = Mathf.Atan2(moveDirection.x, moveDirection.z) * Mathf.Rad2Deg;
            Quaternion targetRotation = Quaternion.Euler(0f, targetAngle, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime);

            //Aplicamos la velocidad 
            Vector3 targetVelocity = moveDirection * moveSpeed;
            rb.linearVelocity = new Vector3(targetVelocity.x, rb.linearVelocity.y, targetVelocity.z);

        }
    }
}