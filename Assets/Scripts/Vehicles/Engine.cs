using UnityEngine;

/// <summary>
/// The engine as a spinning flywheel (it has inertia, like a real one):
///   net torque ÷ inertia = how fast the rpm changes.
/// Torque comes from burning fuel (torque curve × throttle), the idle controller,
/// and friction (engine braking). The clutch adds or removes torque from outside.
/// Plain C# class.
/// </summary>
public class Engine
{
    private const float RadPerSecToRpm = 60f / (2f * Mathf.PI);

    private readonly VehicleData data;

    /// <summary>Crankshaft speed in radians per second (what the physics uses).</summary>
    public float AngularVelocity { get; private set; }
    public float Rpm => AngularVelocity * RadPerSecToRpm;
    public bool IsRunning { get; private set; }
    public bool OnLimiter => IsRunning && Rpm >= data.redlineRpm - 50f;

    /// <summary>True if the last stall happened because the engine was spun past its limit.</summary>
    public bool WasOverRevved { get; private set; }

    public Engine(VehicleData data)
    {
        this.data = data;
        Start();
    }

    public void Start()
    {
        IsRunning = true;
        WasOverRevved = false;
        AngularVelocity = data.idleRpm / RadPerSecToRpm;
    }

    public void Stall()
    {
        IsRunning = false;
    }

    /// <summary>Torque the engine produces by itself right now (Nm).</summary>
    public float GetTorque(float throttle)
    {
        if (!IsRunning) return 0f;

        float rpm = Rpm;
        float friction = data.engineBrakeTorque * (rpm / data.redlineRpm);

        // Rev limiter: above redline the fuel is cut, only friction is left.
        if (rpm >= data.redlineRpm) return -friction;

        float combustion = data.torqueCurve.Evaluate(rpm) * throttle;

        // Idle controller: a real ECU adds a little fuel to stop the engine dying at idle.
        float idleHelp = data.idleGovernorTorque * Mathf.Clamp01((data.idleRpm - rpm) / 200f);

        return combustion + idleHelp - friction * (1f - throttle);
    }

    /// <summary>Clutch slipping or open: spin the flywheel with this net torque.</summary>
    public void Integrate(float netTorque, float deltaTime)
    {
        AngularVelocity = Mathf.Max(0f, AngularVelocity + netTorque / data.engineInertia * deltaTime);
        CheckLimits();
    }

    /// <summary>Clutch fully locked: the engine turns exactly with the wheels.</summary>
    public void LockTo(float angularVelocity)
    {
        AngularVelocity = Mathf.Max(0f, angularVelocity);
        CheckLimits();
    }

    private void CheckLimits()
    {
        if (!IsRunning) return;

        if (Rpm < data.stallRpm)
        {
            Stall();
        }
        else if (Rpm > data.overRevDamageRpm)
        {
            // Money shift: the wheels spun the engine faster than it can survive.
            WasOverRevved = true;
            Stall();
        }
    }
}
