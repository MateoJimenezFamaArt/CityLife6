using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteraction : MonoBehaviour
{
    [Header("Interaction Settings")]
    [SerializeField] private float interactionRange = 3f;
    [SerializeField] private LayerMask interactableLayer;

    [SerializeField] private bool debugMode = true;

    public void OnInteract(InputValue value) 
    {
        if (!value.isPressed) return;

        //Check for interactable objects within range
        Collider[] hitColliders = Physics.OverlapSphere(transform.position, interactionRange, interactableLayer);

        foreach (var hitCollider in hitColliders)
        {
            VehicleController vehicle = hitCollider.GetComponent<VehicleController>();
            if (vehicle != null)
            {
                //vehicle.EnterVehicle(gameObject);
                return;
            }
            /*
            InteractableObject interactable = hitCollider.GetComponent<InteractableObject>();
            if (interactable != null)
            {
                interactable.Interact(gameObject);
                return;
            }*/
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (debugMode) 
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, interactionRange);
        }

    }


}
