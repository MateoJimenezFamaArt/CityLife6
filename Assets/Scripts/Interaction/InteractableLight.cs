using UnityEngine;

/// <summary>
/// Second example of an interactable, to show students that the system
/// isn't only for cars. Toggles a light on and off.
/// Needs a collider on a layer the PlayerInteractor is looking at.
/// </summary>
public class InteractableLight : MonoBehaviour, IInteractable
{
    [SerializeField] private Light targetLight;

    public string InteractionPrompt => targetLight.enabled ? "Turn light off" : "Turn light on";

    public bool CanInteract(PlayerInteractor interactor) => targetLight != null;

    public void Interact(PlayerInteractor interactor)
    {
        targetLight.enabled = !targetLight.enabled;
    }
}
