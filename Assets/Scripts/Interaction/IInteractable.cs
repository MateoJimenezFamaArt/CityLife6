/// <summary>
/// Anything the player can interact with: a car, a door, a light switch, an NPC...
///
/// The PlayerInteractor only talks to this interface, so it never needs to know
/// WHAT it is interacting with. To add a new interactable thing you write a new
/// script that implements these three members — you never touch the player code.
/// </summary>
public interface IInteractable
{
    /// <summary>Text shown to the player, e.g. "Drive Twingo" or "Open door".</summary>
    string InteractionPrompt { get; }

    /// <summary>Can this player interact right now? (e.g. a car that already has a driver says no)</summary>
    bool CanInteract(PlayerInteractor interactor);

    /// <summary>Do the thing.</summary>
    void Interact(PlayerInteractor interactor);
}
