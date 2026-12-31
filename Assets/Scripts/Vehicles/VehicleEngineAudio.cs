using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Engine sound driven by the REAL engine rpm from the Drivetrain.
///
/// How car games do it: a few looping recordings of the engine at different rpm
/// (idle, low, high). Each loop gets louder near the rpm it was recorded at and fades
/// out away from it, and its pitch is bent up or down to match the current rpm.
/// Blending them gives a smooth rev from idle to redline.
///
/// Also plays: starter when the engine starts, a stall sound, a gear clunk on every
/// shift, a grind when you shift without the clutch, and tyre squeal during wheelspin.
/// Put it on the car (next to VehicleMotor).
/// </summary>
[RequireComponent(typeof(VehicleMotor))]
public class VehicleEngineAudio : MonoBehaviour
{
    [System.Serializable]
    public class EngineLayer
    {
        public string name = "Layer";
        public AudioClip clip;
        [Tooltip("The rpm this recording was made at. At this rpm, pitch = 1.")]
        public float recordedRpm = 1000f;
        [Tooltip("Below this rpm the layer is silent.")]
        public float fadeInRpm = 0f;
        [Tooltip("Loudest at this rpm.")]
        public float fullRpm = 1000f;
        [Tooltip("Above this rpm the layer is silent again.")]
        public float fadeOutRpm = 2000f;

        [HideInInspector] public AudioSource source;

        public float VolumeAt(float rpm)
        {
            if (rpm <= fullRpm) return fadeInRpm >= fullRpm ? 1f : Mathf.InverseLerp(fadeInRpm, fullRpm, rpm);
            return 1f - Mathf.InverseLerp(fullRpm, fadeOutRpm, rpm);
        }
    }

    [Header("Engine loops (blended by rpm)")]
    [SerializeField] private EngineLayer[] layers =
    {
        new EngineLayer { name = "Idle", recordedRpm = 900f,  fadeInRpm = 0f,    fullRpm = 900f,  fadeOutRpm = 2200f },
        new EngineLayer { name = "Low",  recordedRpm = 2500f, fadeInRpm = 1200f, fullRpm = 2600f, fadeOutRpm = 4500f },
        new EngineLayer { name = "High", recordedRpm = 5000f, fadeInRpm = 3300f, fullRpm = 5200f, fadeOutRpm = 9000f },
    };
    [SerializeField, Range(0f, 1f)] private float engineVolume = 0.8f;
    [Tooltip("Engine volume with no gas (engine braking sounds quieter than accelerating).")]
    [SerializeField, Range(0f, 1f)] private float offThrottleVolume = 0.55f;
    [SerializeField] private float minPitch = 0.5f;
    [SerializeField] private float maxPitch = 2.2f;

    [Header("One-shot sounds")]
    [SerializeField] private AudioClip starterClip;
    [Tooltip("Seconds of cranking before the engine loops fade in (match your starter clip).")]
    [SerializeField] private float starterDelay = 0.8f;
    [SerializeField] private AudioClip stallClip;
    [SerializeField] private AudioClip shiftClip;
    [SerializeField] private AudioClip grindClip;

    [Header("Tyres")]
    [SerializeField] private AudioClip wheelspinLoop;
    [SerializeField, Range(0f, 1f)] private float wheelspinVolume = 0.7f;

    [Header("Mixer")]
    [Tooltip("Optional: route the engine to its own mixer group (e.g. SFX/Engine). Empty = the AudioManager's SFX group.")]
    [SerializeField] private AudioMixerGroup outputGroup;

    [Header("3D sound")]
    [SerializeField] private float minDistance = 4f;
    [SerializeField] private float maxDistance = 120f;
    [SerializeField, Range(0f, 1f)] private float dopplerLevel = 0.4f;

    private VehicleMotor motor;
    private AudioSource squealSource;
    private float engineGain;      // 0 = engine silent, 1 = full (fades on start / stop)
    private float throttle;        // smoothed
    private float squeal;          // smoothed
    private float startTimer;
    private bool wasRunning;
    private float lastShiftTime = -10f;
    private float lastEventAge = float.MaxValue;

    private void Awake()
    {
        motor = GetComponent<VehicleMotor>();
        foreach (EngineLayer layer in layers)
        {
            if (layer.clip != null) layer.source = CreateLoop("Engine_" + layer.name, layer.clip);
        }
        if (wheelspinLoop != null) squealSource = CreateLoop("TyreSqueal", wheelspinLoop);
    }

    private AudioSource CreateLoop(string sourceName, AudioClip clip)
    {
        var go = new GameObject(sourceName);
        go.transform.SetParent(transform, false);
        var source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.volume = 0f;
        source.spatialBlend = 1f; // 3D: louder when the camera is close
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.dopplerLevel = dopplerLevel;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        // Start each loop at a random point so the layers don't phase together.
        source.timeSamples = Random.Range(0, clip.samples);
        source.Play();
        return source;
    }

    // Start runs after every Awake, so the AudioManager is ready by now.
    private void Start()
    {
        AudioMixerGroup group = outputGroup != null ? outputGroup : AudioManager.SfxGroup;
        foreach (EngineLayer layer in layers)
        {
            if (layer.source != null) layer.source.outputAudioMixerGroup = group;
        }
        if (squealSource != null) squealSource.outputAudioMixerGroup = group;
    }

    private void Update()
    {
        Drivetrain drivetrain = motor.Drivetrain;
        if (drivetrain == null) return;

        Engine engine = drivetrain.Engine;
        bool running = motor.EngineOn && engine.IsRunning;

        HandleStartAndStop(running);
        HandleShiftSounds();
        HandleEvents(drivetrain);

        // Fade the whole engine in after the starter, out when it stops.
        if (running) startTimer += Time.deltaTime;
        float targetGain = running && startTimer >= starterDelay ? 1f : 0f;
        engineGain = Mathf.MoveTowards(engineGain, targetGain, Time.deltaTime * (running ? 3f : 2.5f));

        throttle = Mathf.MoveTowards(throttle, motor.Throttle, Time.deltaTime * 6f);
        float load = Mathf.Lerp(offThrottleVolume, 1f, throttle);

        float rpm = engine.Rpm;
        float limiterFlutter = engine.OnLimiter ? 0.85f + 0.15f * Mathf.Sin(Time.time * 70f) : 1f;
        float master = engineGain * load * engineVolume * limiterFlutter * AudioManager.SfxVolume;

        foreach (EngineLayer layer in layers)
        {
            if (layer.source == null) continue;
            layer.source.volume = layer.VolumeAt(rpm) * master;
            layer.source.pitch = Mathf.Clamp(rpm / layer.recordedRpm, minPitch, maxPitch);
        }

        if (squealSource != null)
        {
            float target = running && drivetrain.State == DriveState.Wheelspin ? wheelspinVolume : 0f;
            squeal = Mathf.MoveTowards(squeal, target, Time.deltaTime * 4f);
            squealSource.volume = squeal * AudioManager.SfxVolume;
            squealSource.pitch = 0.9f + Mathf.Clamp01(Mathf.Abs(motor.SpeedKmh) / 60f) * 0.3f;
        }
    }

    private void HandleStartAndStop(bool running)
    {
        if (running && !wasRunning)
        {
            startTimer = 0f;
            AudioManager.Play(starterClip, transform.position, 0.9f);
        }
        else if (!running && wasRunning && motor.EngineOn)
        {
            // Engine died while someone is driving = a stall (or a money shift).
            AudioManager.Play(stallClip, transform.position, 1f);
            engineGain = Mathf.Min(engineGain, 0.3f); // cut quickly under the stall sound
        }
        wasRunning = running;
    }

    private void HandleShiftSounds()
    {
        if (Mathf.Approximately(motor.LastShiftTime, lastShiftTime)) return;
        lastShiftTime = motor.LastShiftTime;

        if (motor.LastShiftResult == ShiftResult.Ok) AudioManager.Play(shiftClip, transform.position, 0.7f, Random.Range(0.95f, 1.05f));
        else if (motor.LastShiftResult == ShiftResult.NeedClutch) AudioManager.Play(grindClip, transform.position, 0.8f);
    }

    private void HandleEvents(Drivetrain drivetrain)
    {
        // A new event resets its age to 0, so the age suddenly going DOWN means "something just happened".
        float age = drivetrain.TimeSinceLastEvent;
        bool isNew = age < lastEventAge;
        lastEventAge = age;
        if (!isNew) return;

        if (drivetrain.LastEvent == DriveEvent.MoneyShift) AudioManager.Play(grindClip, transform.position, 1f, 0.8f);
    }
}
