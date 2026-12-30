using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteraction : MonoBehaviour
{
    [Header("Interaction Settings")]
    [SerializeField] private float interactionRange = 3f;
    [SerializeField] private LayerMask interactableLayer;
    [SerializeField] private bool debugMode = true;

    private PlayerInput playerInput;
    private bool isInVehicle;

    private void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        if (playerInput == null)
        {
            playerInput = GetComponentInParent<PlayerInput>();
        }
    }

    public void SetInVehicle(bool inVehicle)
    {
        isInVehicle = inVehicle;
    }

    public void OnInteract(InputValue value)
    {
        Debug.Log("Interact pressed");
        if (!value.isPressed || isInVehicle || !gameObject.activeInHierarchy) return;

        Collider[] hitColliders = Physics.OverlapSphere(
            transform.position,
            interactionRange,
            interactableLayer
        );

        foreach (var hitCollider in hitColliders)
        {
            VehicleController vehicle = hitCollider.GetComponentInParent<VehicleController>();
            if (vehicle != null && !vehicle.IsOccupied)
            {
                vehicle.EnterVehicle(gameObject, playerInput);
                Debug.Log("Entered vehicle: " + vehicle.name);
                return;
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (!debugMode) return;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, interactionRange);
    }
}