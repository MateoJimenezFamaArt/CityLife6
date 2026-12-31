using UnityEngine;

/// <summary>Answer from the gearbox when you try to shift.</summary>
public enum ShiftResult
{
    Ok,
    Busy,          // still moving the lever from the last shift
    NoSuchGear,    // already in top gear / already in R
    NeedClutch,    // GRIND! You must hold the clutch to put it in gear
    MustStopFirst, // R (or 1st while rolling back) only when nearly stopped
    WouldOverRev   // only when "Over Rev Protection" is ticked in VehicleData
}

/// <summary>
/// Which gear you're in and its ratio. Gear numbers: -1 = R, 0 = N, 1..N = forward.
/// It does NOT stop you from a bad downshift (unless protection is on):
/// the consequences happen when you release the clutch. See Drivetrain.
/// Plain C# class.
/// </summary>
public class Gearbox
{
    public const int Reverse = -1;
    public const int Neutral = 0;
    private const float RadPerSecToRpm = 60f / (2f * Mathf.PI);

    private readonly VehicleData data;
    private float shiftTimer;

    public int Gear { get; private set; }
    public bool IsShifting => shiftTimer > 0f;
    public bool InNeutral => Gear == Neutral;

    /// <summary>A gear is selected and the lever has finished moving.</summary>
    public bool InGear => Gear != Neutral && !IsShifting;
    public int TopGear => data.forwardRatios.Length;

    public string GearName => Gear == Reverse ? "R" : Gear == Neutral ? "N" : Gear.ToString();

    public Gearbox(VehicleData data)
    {
        this.data = data;
        Reset();
    }

    public void Reset()
    {
        Gear = Neutral;
        shiftTimer = 0f;
    }

    public void Tick(float deltaTime)
    {
        if (shiftTimer > 0f) shiftTimer -= deltaTime;
    }

    /// <summary>Gear ratio × final drive. 0 in N, NEGATIVE in R (wheels spin backwards).</summary>
    public float TotalRatio(int gear)
    {
        if (gear == Neutral) return 0f;
        float ratio = gear == Reverse ? -data.reverseRatio : data.forwardRatios[gear - 1];
        return ratio * data.finalDrive;
    }

    public float TotalRatio() => TotalRatio(Gear);

    /// <summary>The rpm the wheels would force on the engine at this speed (m/s) in this gear.</summary>
    public float RpmAtSpeed(float forwardSpeed, int gear)
    {
        return forwardSpeed / data.wheelRadius * TotalRatio(gear) * RadPerSecToRpm;
    }

    public ShiftResult ShiftUp(float forwardSpeed, bool clutchIn) => TryShift(Gear + 1, forwardSpeed, clutchIn);
    public ShiftResult ShiftDown(float forwardSpeed, bool clutchIn) => TryShift(Gear - 1, forwardSpeed, clutchIn);

    private ShiftResult TryShift(int newGear, float forwardSpeed, bool clutchIn)
    {
        if (IsShifting) return ShiftResult.Busy;
        if (newGear < Reverse || newGear > TopGear) return ShiftResult.NoSuchGear;

        // Popping it OUT into Neutral works without the clutch; putting it IN a gear doesn't.
        if (newGear != Neutral && !clutchIn) return ShiftResult.NeedClutch;

        float speedKmh = forwardSpeed * 3.6f;
        if (newGear == Reverse && speedKmh > data.maxSpeedToEngageReverse) return ShiftResult.MustStopFirst;
        if (newGear >= 1 && speedKmh < -data.maxSpeedToEngageReverse) return ShiftResult.MustStopFirst;

        if (data.overRevProtection && newGear != Neutral && RpmAtSpeed(forwardSpeed, newGear) > data.redlineRpm)
            return ShiftResult.WouldOverRev;

        Gear = newGear;
        shiftTimer = data.shiftDuration;
        return ShiftResult.Ok;
    }
}
