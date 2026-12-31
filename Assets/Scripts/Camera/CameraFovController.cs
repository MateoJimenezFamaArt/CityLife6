using UnityEngine;
using Unity.Cinemachine; // Cinemachine 3.x (Unity 6). For Cinemachine 2.x see the note at the bottom.

/// <summary>
/// The ONLY script that changes the driving camera.
/// Vehicles ask it for a FOV and (optionally) a new target to orbit;
/// they never touch the camera themselves, so several cars can't fight over it.
///
/// Put it on your Cinemachine FreeLook camera (the object with CinemachineCamera +
/// Orbital Follow), NOT on the Main Camera: the CinemachineBrain overwrites the
/// Main Camera's FOV every frame.
/// </summary>
[RequireComponent(typeof(CinemachineCamera))]
public class CameraFovController : MonoBehaviour
{
    [SerializeField] private float lerpSpeed = 6f;

    private CinemachineCamera vcam;
    private float defaultFov;
    private float targetFov;
    private Transform defaultTarget;

    private void Awake()
    {
        vcam = GetComponent<CinemachineCamera>();
        defaultFov = targetFov = vcam.Lens.FieldOfView;
        defaultTarget = vcam.Target.TrackingTarget; // the player
    }

    private void Update()
    {
        vcam.Lens.FieldOfView = Mathf.Lerp(vcam.Lens.FieldOfView, targetFov, lerpSpeed * Time.deltaTime);
    }

    public void SetFov(float fov) => targetFov = fov;
    public void ResetFov() => targetFov = defaultFov;

    /// <summary>Make the FreeLook orbit something else (e.g. the car) while driving.</summary>
    public void SetFollowTarget(Transform target)
    {
        if (target != null) vcam.Target.TrackingTarget = target;
    }

    /// <summary>Go back to orbiting the player.</summary>
    public void ResetFollowTarget() => vcam.Target.TrackingTarget = defaultTarget;
}

/*  CINEMACHINE 2.x (CinemachineFreeLook component) — swap these lines:
 *    using Cinemachine;
 *    [RequireComponent(typeof(CinemachineFreeLook))]
 *    private CinemachineFreeLook vcam;  →  vcam = GetComponent<CinemachineFreeLook>();
 *    vcam.Lens.FieldOfView            →  vcam.m_Lens.FieldOfView
 *    vcam.Target.TrackingTarget       →  vcam.Follow  (and also set vcam.LookAt the same way)
 */
