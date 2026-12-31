using UnityEngine;

/// <summary>
/// Receives Animation Events from the Entering / Exiting Car clips.
/// Animation Events can only call functions on the GameObject that has the Animator,
/// so this goes on the character MODEL (Alex). It passes the call on to PlayerDriver,
/// which knows which car door we're using.
///
/// In the clip's Events, add events with Function = OpenCarDoor or CloseCarDoor.
/// </summary>
public class CarDoorAnimationEvents : MonoBehaviour
{
    private PlayerDriver driver;

    private void Awake() => driver = GetComponentInParent<PlayerDriver>();

    public void OpenCarDoor()
    {
        if (driver != null) driver.OpenCarDoor();
    }

    public void CloseCarDoor()
    {
        if (driver != null) driver.CloseCarDoor();
    }
}
