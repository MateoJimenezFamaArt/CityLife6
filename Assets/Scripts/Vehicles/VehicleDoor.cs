using UnityEngine;

/// <summary>
/// Swings a car door open and closed around its hinge.
/// Put it on an empty "DoorHinge" object placed exactly on the hinge line,
/// with the door mesh as its child.
/// Animation Events on the Entering / Exiting Car clips call Open() and Close() at the
/// right frame (through CarDoorAnimationEvents), so the door follows the character's hand.
/// </summary>
public class VehicleDoor : MonoBehaviour
{
    [Tooltip("The object that rotates. Empty = this object.")]
    [SerializeField] private Transform hinge;
    [Tooltip("Rotation when fully open, added on top of the closed rotation (local). Driver door on the left: usually Y = -65.")]
    [SerializeField] private Vector3 openRotation = new Vector3(0f, -65f, 0f);
    [SerializeField] private float openSeconds = 0.6f;
    [Tooltip("Shorter than opening: doors are usually swung shut.")]
    [SerializeField] private float closeSeconds = 0.35f;
    [Tooltip("Shape of the movement. Default = slow start, slow end.")]
    [SerializeField] private AnimationCurve easing = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    public bool IsOpen => target > 0.5f;

    private Quaternion closedRotation;
    private float amount; // 0 = closed, 1 = open
    private float target;

    private void Awake()
    {
        if (hinge == null) hinge = transform;
        closedRotation = hinge.localRotation;
    }

    private void Update()
    {
        if (Mathf.Approximately(amount, target)) return;

        float seconds = target > amount ? openSeconds : closeSeconds;
        amount = Mathf.MoveTowards(amount, target, Time.deltaTime / Mathf.Max(seconds, 0.01f));
        hinge.localRotation = closedRotation * Quaternion.Euler(openRotation * easing.Evaluate(amount));
    }

    public void Open() => target = 1f;
    public void Close() => target = 0f;

    [ContextMenu("Test Open")] private void TestOpen() => Open();
    [ContextMenu("Test Close")] private void TestClose() => Close();
}
