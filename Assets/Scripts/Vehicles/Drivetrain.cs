using UnityEngine;

/// <summary>What the drivetrain is doing right now (shown on the HUD).</summary>
public enum DriveState
{
    Stalled,     // engine off → shift to N to restart
    Neutral,     // no gear (or lever moving): engine revs, car doesn't move
    ClutchIn,    // in gear but the clutch pedal is down: nothing connected
    ClutchSlip,  // clutch partly engaged: engine and wheels at different speeds
    Driving,     // clutch locked: engine and wheels turn together
    Wheelspin,   // more torque than the tyres can hold
    Lugging,     // rpm too low for this gear → shift down
    RevLimiter   // rpm at redline, fuel cut → shift up
}

/// <summary>One-off moments worth telling the player about.</summary>
public enum DriveEvent { None, Stalled, ClutchDumped, MoneyShift }

/// <summary>
/// Engine → clutch → gearbox → wheels.
///
/// The clutch is two friction plates. How hard they're pressed together (the
/// "engagement", from the pedal) sets the MAX torque they can pass:
///   • Small mismatch, enough grip → they LOCK: engine and wheels turn as one.
///   • Big mismatch → they SLIP and pass their max torque, pulling the slower side up
///     and the faster side down.
/// That single rule creates every real clutch moment:
///   rev high + dump the clutch → huge lurch, wheelspin
///   release with no gas in 1st → the engine is dragged down and stalls
///   downshift too low at speed → the wheels spin the engine past its limit (money shift)
///
/// Force at the wheels = clutch torque × gear ratio × final drive × efficiency ÷ wheel radius
/// </summary>
public class Drivetrain
{
    private const float Gravity = 9.81f;

    private readonly VehicleData data;
    private float clock;
    private float lastDisengagedTime = -10f;

    public Engine Engine { get; }
    public Gearbox Gearbox { get; }
    public DriveState State { get; private set; }

    /// <summary>0 = plates apart, 1 = fully clamped.</summary>
    public float ClutchEngagement { get; private set; }

    /// <summary>Force at the wheels in Newtons. Positive = forwards.</summary>
    public float WheelForce { get; private set; }

    public DriveEvent LastEvent { get; private set; }
    public float TimeSinceLastEvent => clock - lastEventTime;
    private float lastEventTime = -10f;

    public Drivetrain(VehicleData data)
    {
        this.data = data;
        Engine = new Engine(data);
        Gearbox = new Gearbox(data);
        Reset();
    }

    public void Reset()
    {
        Engine.Start();
        Gearbox.Reset();
        State = DriveState.Neutral;
        WheelForce = 0f;
        LastEvent = DriveEvent.None;
    }

    public void TurnOff()
    {
        Engine.Stall();
        WheelForce = 0f;
    }

    public ShiftResult ShiftUp(float forwardSpeed, bool clutchIn) => AfterShift(Gearbox.ShiftUp(forwardSpeed, clutchIn));
    public ShiftResult ShiftDown(float forwardSpeed, bool clutchIn) => AfterShift(Gearbox.ShiftDown(forwardSpeed, clutchIn));

    private ShiftResult AfterShift(ShiftResult result)
    {
        // Restart rule: a stalled car in Neutral starts again.
        if (result == ShiftResult.Ok && Gearbox.InNeutral && !Engine.IsRunning) Engine.Start();
        return result;
    }

    /// <param name="forwardSpeed">m/s along the car's forward axis (negative = rolling back)</param>
    /// <param name="throttle">0..1</param>
    /// <param name="clutchPedal">0 = foot off (engaged), 1 = pedal to the floor (disengaged)</param>
    public void Tick(float deltaTime, float forwardSpeed, float throttle, float clutchPedal)
    {
        clock += deltaTime;
        Gearbox.Tick(deltaTime);
        WheelForce = 0f;

        bool wasRunning = Engine.IsRunning;
        float engineTorque = Engine.GetTorque(throttle);

        // Pedal → engagement, through the bite zone (where the clutch starts to grab).
        ClutchEngagement = Mathf.InverseLerp(data.clutchBiteStart, data.clutchBiteEnd, clutchPedal);
        if (ClutchEngagement < 0.3f) lastDisengagedTime = clock;

        // ---- Nothing connected: no gear, or the pedal is down. The engine spins freely. ----
        if (!Gearbox.InGear || ClutchEngagement <= 0f)
        {
            Engine.Integrate(engineTorque, deltaTime);
            SetState(Gearbox.InGear ? DriveState.ClutchIn : DriveState.Neutral);
            CheckEvents(wasRunning);
            return;
        }

        float ratio = Gearbox.TotalRatio();
        float gearboxSide = forwardSpeed / data.wheelRadius * ratio; // what the wheels want the engine to spin at (rad/s)
        float slip = Engine.AngularVelocity - gearboxSide;
        float capacity = ClutchEngagement * data.clutchMaxTorque;

        // Torque needed to make both sides match THIS step (= lock the clutch).
        float lockTorque = engineTorque + slip * data.engineInertia / deltaTime;
        bool locked = Mathf.Abs(lockTorque) <= capacity;
        float clutchTorque = locked ? lockTorque : Mathf.Sign(slip) * capacity;

        // Tyres can only push so hard before they spin (or lock up).
        float force = clutchTorque * ratio * data.drivetrainEfficiency / data.wheelRadius;
        float maxTraction = data.tyreGrip * data.mass * Gravity * data.drivenWheelLoad;
        bool wheelspin = Mathf.Abs(force) > maxTraction;
        if (wheelspin)
        {
            force = Mathf.Sign(force) * maxTraction;
            clutchTorque = force * data.wheelRadius / (ratio * data.drivetrainEfficiency);
            locked = false; // the wheels aren't following the road any more
        }

        if (locked) Engine.LockTo(gearboxSide);
        else Engine.Integrate(engineTorque - clutchTorque, deltaTime);

        WheelForce = force;

        // Dumped: went from (almost) pedal down to fully engaged in a blink with a big rpm mismatch.
        bool justDumped = ClutchEngagement > 0.95f && clock - lastDisengagedTime < 0.2f
                          && Mathf.Abs(slip) * 60f / (2f * Mathf.PI) > 2000f;
        if (justDumped) Raise(DriveEvent.ClutchDumped);

        if (wheelspin) SetState(DriveState.Wheelspin);
        else if (!locked) SetState(DriveState.ClutchSlip);
        else if (Engine.OnLimiter) SetState(DriveState.RevLimiter);
        else if (throttle > 0.01f && Engine.Rpm < data.lugRpm) SetState(DriveState.Lugging);
        else SetState(DriveState.Driving);

        CheckEvents(wasRunning);
    }

    private void SetState(DriveState state) => State = Engine.IsRunning ? state : DriveState.Stalled;

    private void CheckEvents(bool wasRunning)
    {
        if (wasRunning && !Engine.IsRunning)
            Raise(Engine.WasOverRevved ? DriveEvent.MoneyShift : DriveEvent.Stalled);
    }

    private void Raise(DriveEvent driveEvent)
    {
        // Don't let "dumped" overwrite the more important stall / money shift message.
        if (driveEvent == DriveEvent.ClutchDumped && TimeSinceLastEvent < 1f && LastEvent != DriveEvent.ClutchDumped) return;
        LastEvent = driveEvent;
        lastEventTime = clock;
    }
}
