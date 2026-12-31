using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Finds the closest IInteractable around the player and triggers it when
/// the Interact button is pressed.
///
/// Put this on the player (same GameObject as PlayerInput and PlayerDriver,
/// or a child of it).
/// </summary>
public class PlayerInteractor : MonoBehaviour
{
    [Header("Detection")]
    [SerializeField] private float interactionRange = 3f;
    [Tooltip("Layers that contain interactable objects (cars, doors...).")]
    [SerializeField] private LayerMask interactableLayers = ~0;

    [Header("Input")]
    [Tooltip("Format: MapName/ActionName")]
    [SerializeField] private string interactActionPath = "Player/Interact";

    [Header("Debug")]
    [SerializeField] private bool drawGizmo = true;

    /// <summary>The thing we would interact with if the button were pressed now (null = nothing).</summary>
    public IInteractable CurrentTarget { get; private set; }

    /// <summary>Lets interactables such as cars take control of the player.</summary>
    public PlayerDriver Driver { get; private set; }

    private InputAction interactAction;
    private readonly Collider[] hits = new Collider[16]; // reused every frame: no garbage

    private void Awake()
    {
        Driver = GetComponentInParent<PlayerDriver>();

        PlayerInput playerInput = GetComponentInParent<PlayerInput>();
        if (playerInput == null || playerInput.actions == null)
        {
            Debug.LogError($"{name}: PlayerInteractor needs a PlayerInput with an Input Actions asset assigned " +
                           "(Player Input → Actions).", this);
            enabled = false;
            return;
        }

        interactAction = playerInput.actions.FindAction(interactActionPath);
        if (interactAction == null)
        {
            Debug.LogError($"{name}: no action called '{interactActionPath}' in {playerInput.actions.name}.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        // While driving, the vehicle handles input. We don't look for targets.
        if (Driver != null && Driver.IsDriving)
        {
            CurrentTarget = null;
            return;
        }

        CurrentTarget = FindClosestTarget();

        if (CurrentTarget != null && interactAction.WasPressedThisFrame())
        {
            CurrentTarget.Interact(this);
        }
    }

    private IInteractable FindClosestTarget()
    {
        Vector3 origin = transform.position;
        int count = Physics.OverlapSphereNonAlloc(
            origin, interactionRange, hits, interactableLayers, QueryTriggerInteraction.Collide);

        IInteractable best = null;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            // GetComponentInParent works with interfaces, so the collider can be
            // on a child of the object that holds the script (typical for cars).
            IInteractable candidate = hits[i].GetComponentInParent<IInteractable>();
            if (candidate == null || !candidate.CanInteract(this)) continue;

            // Distance to the collider's surface, not its center: big objects like
            // cars feel right even when you stand next to the trunk.
            float distance = (hits[i].bounds.ClosestPoint(origin) - origin).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }
        return best;
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmo) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, interactionRange);
    }
}
