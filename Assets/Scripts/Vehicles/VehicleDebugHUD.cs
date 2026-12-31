using UnityEngine;

/// <summary>
/// Shows gear, speed, rev counter, clutch pedal (with its bite zone), the drivetrain
/// state, what to do next, which keys to press, and big moments (stall, clutch dump,
/// money shift). Put it on the car.
/// </summary>
[RequireComponent(typeof(Vehicle))]
public class VehicleDebugHUD : MonoBehaviour
{
    private Vehicle vehicle;
    private GUIStyle bigStyle;
    private GUIStyle eventStyle;

    private void Awake() => vehicle = GetComponent<Vehicle>();

    private void OnGUI()
    {
        if (!vehicle.IsOccupied || vehicle.Motor.Drivetrain == null) return;

        if (bigStyle == null)
        {
            bigStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold };
            eventStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
        }

        VehicleMotor motor = vehicle.Motor;
        Drivetrain drivetrain = motor.Drivetrain;
        VehicleData data = motor.Data;
        string up = vehicle.ShiftUpKey, down = vehicle.ShiftDownKey, clutch = vehicle.ClutchKey;

        GUILayout.BeginArea(new Rect(20f, 20f, 380f, 320f), GUI.skin.box);

        GUILayout.Label($"{drivetrain.Gearbox.GearName}    {Mathf.Abs(motor.SpeedKmh):0} km/h", bigStyle);

        // Rev counter
        float rpm = drivetrain.Engine.Rpm;
        GUILayout.Label($"RPM: {rpm:0}");
        Rect revBar = GUILayoutUtility.GetRect(340f, 14f);
        DrawBar(revBar, rpm / data.redlineRpm, rpm > data.redlineRpm * 0.9f ? Color.red : Color.green);

        // Clutch pedal, with the bite zone drawn in yellow behind it
        GUILayout.Label($"Clutch pedal: {motor.ClutchPedal * 100f:0}%   (grip {drivetrain.ClutchEngagement * 100f:0}%)");
        Rect clutchBar = GUILayoutUtility.GetRect(340f, 14f);
        DrawBar(clutchBar, 1f, Color.gray);
        float biteFrom = Mathf.Min(data.clutchBiteStart, data.clutchBiteEnd);
        float biteTo = Mathf.Max(data.clutchBiteStart, data.clutchBiteEnd);
        GUI.color = new Color(1f, 0.85f, 0.2f, 0.6f);
        GUI.DrawTexture(new Rect(clutchBar.x + clutchBar.width * biteFrom, clutchBar.y, clutchBar.width * (biteTo - biteFrom), clutchBar.height), Texture2D.whiteTexture);
        GUI.color = Color.cyan;
        GUI.DrawTexture(new Rect(clutchBar.x, clutchBar.y + 4f, clutchBar.width * motor.ClutchPedal, clutchBar.height - 8f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.Label($"State: {drivetrain.State}");
        GUILayout.Label(GetHint(drivetrain.State, up, down, clutch));

        string refusal = GetShiftRefusal(motor, clutch);
        if (refusal != null) GUILayout.Label(refusal);

        GUILayout.Label($"Clutch: hold [{clutch}]   Shift up: [{up}]   Shift down: [{down}]");
        GUILayout.Label($"Gas / Brake / Steer: [{vehicle.DriveKeys}]   Exit: [{vehicle.ExitKey}]");

        GUILayout.EndArea();

        // Big moments, centred on screen
        string eventText = GetEventText(drivetrain);
        if (eventText != null)
        {
            GUI.color = Color.yellow;
            GUI.Label(new Rect(Screen.width / 2f - 260f, Screen.height * 0.25f, 520f, 40f), eventText, eventStyle);
            GUI.color = Color.white;
        }
    }

    private static void DrawBar(Rect rect, float fill, Color color)
    {
        GUI.color = Color.gray;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = color;
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fill), rect.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private static string GetHint(DriveState state, string up, string down, string clutch)
    {
        switch (state)
        {
            case DriveState.Stalled:    return $"Engine off. Shift to N [{down}/{up}] to restart";
            case DriveState.Neutral:    return $"Hold [{clutch}] + [{up}] = 1st, hold [{clutch}] + [{down}] = R";
            case DriveState.ClutchIn:   return $"Let go of [{clutch}] and add a little gas to pull away";
            case DriveState.ClutchSlip: return "Clutch slipping... (tap the clutch key to hold the bite point)";
            case DriveState.Wheelspin:  return "Wheelspin! Ease off the gas";
            case DriveState.Lugging:    return $"Engine lugging: clutch + shift DOWN [{down}]";
            case DriveState.RevLimiter: return $"Rev limiter! Clutch + shift UP [{up}]";
            default:                    return "";
        }
    }

    private static string GetShiftRefusal(VehicleMotor motor, string clutch)
    {
        if (Time.time - motor.LastShiftTime > 2f) return null;
        switch (motor.LastShiftResult)
        {
            case ShiftResult.NeedClutch:    return $"GRIIIND! Hold the clutch [{clutch}] to change gear";
            case ShiftResult.MustStopFirst: return "Stop the car before changing direction";
            case ShiftResult.WouldOverRev:  return "Too fast for that gear: it would over-rev";
            default:                        return null;
        }
    }

    private static string GetEventText(Drivetrain drivetrain)
    {
        if (drivetrain.TimeSinceLastEvent > 2.5f) return null;
        switch (drivetrain.LastEvent)
        {
            case DriveEvent.Stalled:      return "STALLED! Too little gas, or the clutch came up too fast";
            case DriveEvent.ClutchDumped: return "CLUTCH DUMPED! The car lurches forward";
            case DriveEvent.MoneyShift:   return "MONEY SHIFT! The wheels over-revved the engine";
            default:                      return null;
        }
    }
}
