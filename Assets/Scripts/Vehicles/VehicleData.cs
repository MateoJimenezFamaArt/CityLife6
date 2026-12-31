using UnityEngine;

/// <summary>
/// The numbers that make a car feel the way it does. DATA only, no logic.
/// Units are real-world units (Nm, rpm, kg, meters, Newtons), so you can copy
/// values from a real car's spec sheet. Defaults ≈ a small 1.2L hatchback (Renault Twingo).
/// </summary>
[CreateAssetMenu(fileName = "NewVehicleData", menuName = "Vehicles/Vehicle Data")]
public class VehicleData : ScriptableObject
{
    [Header("Identity")]
    public string vehicleName = "Twingo";

    [Header("Engine")]
    [Tooltip("X = engine rpm, Y = torque in Nm. Low torque at low rpm is what makes the engine 'lug'.")]
    public AnimationCurve torqueCurve = DefaultTorqueCurve();
    public float idleRpm = 850f;
    [Tooltip("Rev limiter: above this the engine cuts fuel.")]
    public float redlineRpm = 6500f;
    [Tooltip("If the wheels drag the engine below this, it stalls.")]
    public float stallRpm = 500f;
    [Tooltip("Below this (with gas pressed) the HUD tells you to shift down.")]
    public float lugRpm = 1500f;
    [Tooltip("Braking torque (Nm) when you lift off the gas, at redline. Lower gears brake harder.")]
    public float engineBrakeTorque = 35f;
    [Tooltip("Flywheel + crank inertia (kg·m²). Lower = revs rise and fall faster.")]
    public float engineInertia = 0.15f;
    [Tooltip("Extra torque the idle controller adds to stop the engine dying at idle.")]
    public float idleGovernorTorque = 40f;
    [Tooltip("If the WHEELS spin the engine above this (a bad downshift), it's wrecked and stalls.")]
    public float overRevDamageRpm = 7800f;

    [Header("Gearbox")]
    [Tooltip("Gear ratios for 1st, 2nd, 3rd... Bigger ratio = more force at the wheels, less top speed.")]
    public float[] forwardRatios = { 3.73f, 2.05f, 1.32f, 0.97f, 0.76f };
    public float reverseRatio = 3.55f;
    [Tooltip("Differential ratio: multiplies every gear.")]
    public float finalDrive = 4.21f;
    [Tooltip("Seconds the gear lever takes to move between gears.")]
    public float shiftDuration = 0.15f;
    [Tooltip("You can only engage R (or 1st while rolling back) below this speed, in km/h.")]
    public float maxSpeedToEngageReverse = 2f;
    [Tooltip("ON: the gearbox refuses downshifts that would over-rev. OFF = realistic: you can wreck the engine.")]
    public bool overRevProtection = false;

    [Header("Clutch")]
    [Tooltip("Max torque (Nm) the clutch can pass when fully engaged. Must be above peak engine torque.")]
    public float clutchMaxTorque = 250f;
    [Tooltip("Pedal position (1 = floor) where the clutch STARTS to grab while you lift your foot.")]
    [Range(0f, 1f)] public float clutchBiteStart = 0.75f;
    [Tooltip("Pedal position where it's fully engaged.")]
    [Range(0f, 1f)] public float clutchBiteEnd = 0.25f;
    [Tooltip("How fast the pedal goes DOWN while the clutch key is held (per second).")]
    public float clutchPressSpeed = 8f;
    [Tooltip("How fast the pedal comes UP after letting go of the key. Lower = gentler launches.")]
    public float clutchReleaseSpeed = 0.5f;
    [Tooltip("Pedal must be at least this far down to put the car in gear.")]
    [Range(0f, 1f)] public float clutchShiftThreshold = 0.8f;

    [Header("Chassis")]
    public float mass = 950f;
    public float wheelRadius = 0.29f;
    [Tooltip("Share of engine power that reaches the wheels (the rest is lost in the gearbox).")]
    [Range(0.5f, 1f)] public float drivetrainEfficiency = 0.85f;
    [Tooltip("Air drag = this × speed². (= 0.5 × air density × Cd × frontal area)")]
    public float dragCoefficient = 0.38f;
    [Tooltip("Tyre rolling resistance (0.01–0.02 for normal tyres).")]
    public float rollingResistance = 0.015f;
    [Tooltip("Tyre friction (1.0 = good road). Limits how hard the wheels can push before spinning.")]
    public float tyreGrip = 1f;
    [Tooltip("Share of the car's weight on the driven wheels (front-wheel drive ≈ 0.6).")]
    [Range(0.3f, 1f)] public float drivenWheelLoad = 0.6f;
    [Tooltip("Brake force in Newtons.")]
    public float brakeForce = 9000f;
    [Tooltip("Brake force applied when nobody is driving.")]
    public float handbrakeForce = 6000f;

    [Header("Suspension (4 raycast springs)")]
    [Tooltip("Gap between the bottom of the car's Box Collider and the road (m). The body never touches the ground.")]
    public float rideHeight = 0.12f;
    [Tooltip("How far the springs squash under the car's weight (m). Smaller = stiffer.")]
    public float suspensionSag = 0.06f;
    [Tooltip("1 = no bounce, 0.3 = bouncy.")]
    [Range(0.1f, 1.5f)] public float suspensionDamping = 0.6f;

    [Header("Steering & grip")]
    [Tooltip("Distance between front and rear axles (m). Longer = wider turns.")]
    public float wheelbase = 2.35f;
    [Tooltip("Max front-wheel angle when slow.")]
    public float maxSteerAngle = 35f;
    [Tooltip("Max front-wheel angle at high speed (keeps the car stable).")]
    public float highSpeedSteerAngle = 8f;
    [Tooltip("Speed (km/h) where the steering reaches its high-speed angle.")]
    public float highSpeedSteerAt = 120f;
    [Tooltip("How fast the steering wheel turns (full lock per second).")]
    public float steerSpeed = 3f;
    [Tooltip("How strongly the tyres stop sideways sliding. Lower = drifty.")]
    public float lateralGrip = 8f;

    private static AnimationCurve DefaultTorqueCurve()
    {
        var curve = new AnimationCurve(
            new Keyframe(500f, 15f),
            new Keyframe(1000f, 55f),
            new Keyframe(2000f, 90f),
            new Keyframe(3500f, 105f), // peak torque
            new Keyframe(5000f, 95f),
            new Keyframe(6500f, 75f));
        for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
        return curve;
    }
}
