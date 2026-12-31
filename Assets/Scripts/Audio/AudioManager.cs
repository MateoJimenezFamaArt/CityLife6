using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// One place for all game sound.
///   AudioManager.Play(clip);                       // 2D sound (UI, stingers)
///   AudioManager.Play(clip, transform.position);   // 3D sound at a position
///   AudioManager.Instance.PlayMusic(song);         // looping music with a fade (seamless loop, see below)
///   AudioManager.Instance.SetMusicVolume(0.5f);    // e.g. from an options slider
///
/// VOLUME: if you assign an Audio Mixer with exposed parameters (MasterVolume, MusicVolume,
/// SfxVolume), the sliders below drive the mixer. Without a mixer, they scale each sound directly.
///
/// It keeps a pool of AudioSources and reuses them. If there's no AudioManager in the scene,
/// the first Play() call creates one automatically.
/// </summary>
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Volume (0..1). Change them in Play mode to hear the difference.")]
    [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.5f;

    [Header("Audio Mixer (optional but recommended)")]
    [SerializeField] private AudioMixer mixer;
    [SerializeField] private AudioMixerGroup musicGroup;
    [SerializeField] private AudioMixerGroup sfxGroup;
    [Tooltip("Exposed parameter names in the mixer (must match exactly).")]
    [SerializeField] private string masterParameter = "MasterVolume";
    [SerializeField] private string musicParameter = "MusicVolume";
    [SerializeField] private string sfxParameter = "SfxVolume";

    [Header("Background music")]
    [Tooltip("Starts automatically and loops forever.")]
    [SerializeField] private AudioClip startingMusic;
    [SerializeField] private float musicFadeSeconds = 2f;

    [Header("Seamless music loop")]
    [Tooltip("Where each repeat starts (seconds). Put it on a bar line. At 100 BPM one bar = 2.4 s.")]
    [SerializeField] private float loopStart = 2.4f;
    [Tooltip("Where each repeat ends (seconds). Put it on a bar line. 0 = the end of the clip.")]
    [SerializeField] private float loopEnd = 93.6f;
    [Tooltip("How long the end and the restart overlap (seconds). One bar works well. 0 = plain loop, for files that already loop perfectly.")]
    [SerializeField] private float loopCrossfade = 2.4f;

    [Header("Pool")]
    [Tooltip("How many sound effects can play at the same time.")]
    [SerializeField] private int poolSize = 24;

    [Header("3D sound defaults")]
    [SerializeField] private float minDistance = 2f;
    [SerializeField] private float maxDistance = 60f;

    private readonly List<AudioSource> pool = new List<AudioSource>();
    private readonly AudioSource[] music = new AudioSource[2]; // two sources take turns for the seamless loop
    private int activeMusic;          // which of the two is playing the "current" repeat
    private AudioClip currentMusic;
    private double nextRepeatDsp;     // audio-clock time when the next repeat starts
    private double crossfadeStartDsp = double.MinValue;
    private Coroutine musicFade;
    private float musicFadeLevel;     // 0..1, the fade in/out when changing songs

    private bool UsesMixer => mixer != null;

    /// <summary>
    /// Volume multiplier for looping sounds that aren't played through the pool (like the engine).
    /// With a mixer it's 1, because the mixer's SFX group already applies the volume.
    /// </summary>
    public static float SfxVolume => Instance == null || Instance.UsesMixer ? 1f : Instance.masterVolume * Instance.sfxVolume;
    public static AudioMixerGroup SfxGroup => Instance != null ? Instance.sfxGroup : null;

    // ---------- Setup ----------

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject); // survives scene changes

        for (int i = 0; i < poolSize; i++) pool.Add(CreateSource($"SFX_{i}", sfxGroup));
        for (int i = 0; i < music.Length; i++)
        {
            music[i] = CreateSource($"Music_{i}", musicGroup);
            music[i].spatialBlend = 0f;   // music is 2D: same volume everywhere
            music[i].priority = 0;        // never cut the music for sound effects
        }
    }

    private void Start()
    {
        ApplyVolumes();
        if (startingMusic != null) PlayMusic(startingMusic, musicFadeSeconds);
    }

    // Lets you drag the sliders in the Inspector during Play mode and hear it immediately.
    private void OnValidate()
    {
        if (Application.isPlaying && Instance == this) ApplyVolumes();
    }

    private AudioSource CreateSource(string sourceName, AudioMixerGroup group)
    {
        var go = new GameObject(sourceName);
        go.transform.SetParent(transform);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.outputAudioMixerGroup = group;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        return source;
    }

    private static AudioManager GetOrCreate()
    {
        if (Instance == null) new GameObject("AudioManager").AddComponent<AudioManager>();
        return Instance;
    }

    // ---------- Sound effects ----------

    /// <summary>Play a 2D sound effect.</summary>
    public static AudioSource Play(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        return GetOrCreate().PlayInternal(clip, null, volume, pitch);
    }

    /// <summary>Play a 3D sound effect at a world position.</summary>
    public static AudioSource Play(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f)
    {
        return GetOrCreate().PlayInternal(clip, position, volume, pitch);
    }

    private AudioSource PlayInternal(AudioClip clip, Vector3? position, float volume, float pitch)
    {
        if (clip == null) return null;
        AudioSource source = GetFreeSource();

        source.clip = clip;
        source.volume = volume * SfxVolume;
        source.pitch = pitch;
        source.loop = false;
        source.spatialBlend = position.HasValue ? 1f : 0f; // 1 = 3D, 0 = 2D
        if (position.HasValue) source.transform.position = position.Value;
        source.Play();
        return source;
    }

    private AudioSource GetFreeSource()
    {
        foreach (AudioSource s in pool)
        {
            if (!s.isPlaying) return s;
        }
        // All busy: reuse the one closest to finishing.
        AudioSource best = pool[0];
        float bestLeft = float.MaxValue;
        foreach (AudioSource s in pool)
        {
            float left = s.clip != null ? s.clip.length - s.time : 0f;
            if (left < bestLeft) { bestLeft = left; best = s; }
        }
        return best;
    }

    // ---------- Music ----------

    /// <summary>Fade out whatever is playing, then fade in the new song (it loops seamlessly).</summary>
    public void PlayMusic(AudioClip clip, float fadeSeconds = 2f)
    {
        if (musicFade != null) StopCoroutine(musicFade);
        musicFade = StartCoroutine(CrossfadeMusic(clip, fadeSeconds));
    }

    public void StopMusic(float fadeSeconds = 2f) => PlayMusic(null, fadeSeconds);

    private IEnumerator CrossfadeMusic(AudioClip clip, float seconds)
    {
        float speed = 1f / Mathf.Max(seconds, 0.01f);

        if (currentMusic != null) // fade out the old song
        {
            while (musicFadeLevel > 0f)
            {
                musicFadeLevel = Mathf.MoveTowards(musicFadeLevel, 0f, speed * Time.unscaledDeltaTime);
                yield return null;
            }
            foreach (AudioSource m in music) m.Stop();
            currentMusic = null;
        }

        if (clip != null) // start the new one and fade it in
        {
            StartMusicClip(clip);
            while (musicFadeLevel < 1f)
            {
                musicFadeLevel = Mathf.MoveTowards(musicFadeLevel, 1f, speed * Time.unscaledDeltaTime);
                yield return null;
            }
        }
        musicFade = null;
    }

    private float LoopEnd(AudioClip clip) => loopEnd > 0f && loopEnd <= clip.length ? loopEnd : clip.length;

    /// <summary>Crossfade looping only makes sense if the loop is longer than two crossfades.</summary>
    private bool UseCrossfadeLoop(AudioClip clip) =>
        loopCrossfade > 0f && LoopEnd(clip) - loopStart > loopCrossfade * 2f;

    private void StartMusicClip(AudioClip clip)
    {
        currentMusic = clip;
        activeMusic = 0;
        crossfadeStartDsp = double.MinValue;

        AudioSource first = music[0];
        first.clip = clip;
        first.timeSamples = 0;
        first.loop = !UseCrossfadeLoop(clip); // plain loop for files that already loop perfectly
        double now = AudioSettings.dspTime + 0.05;
        first.PlayScheduled(now);

        // The first repeat starts when the first play-through reaches (loop end - crossfade).
        nextRepeatDsp = now + (LoopEnd(clip) - loopCrossfade);
    }

    private void Update()
    {
        if (currentMusic == null) return;

        if (UseCrossfadeLoop(currentMusic))
        {
            double now = AudioSettings.dspTime;

            // Schedule the next repeat a moment ahead, on the audio clock (sample-accurate).
            if (now >= nextRepeatDsp - 0.2 && crossfadeStartDsp < nextRepeatDsp)
            {
                AudioSource outgoing = music[activeMusic];
                AudioSource incoming = music[1 - activeMusic];

                incoming.clip = currentMusic;
                incoming.loop = false;
                incoming.timeSamples = Mathf.Clamp((int)(loopStart * currentMusic.frequency), 0, currentMusic.samples - 1);
                incoming.PlayScheduled(nextRepeatDsp);
                outgoing.SetScheduledEndTime(nextRepeatDsp + loopCrossfade);

                crossfadeStartDsp = nextRepeatDsp;
                activeMusic = 1 - activeMusic;
                // Each repeat lasts from loopStart to (loopEnd - crossfade).
                nextRepeatDsp += LoopEnd(currentMusic) - loopCrossfade - loopStart;
            }
        }

        ApplyMusicVolume();
    }

    // ---------- Volume ----------

    public float MasterVolume => masterVolume;
    public float MusicVolume => musicVolume;
    public float EffectsVolume => sfxVolume;

    public void SetMasterVolume(float value) { masterVolume = Mathf.Clamp01(value); ApplyVolumes(); }
    public void SetMusicVolume(float value) { musicVolume = Mathf.Clamp01(value); ApplyVolumes(); }
    public void SetSfxVolume(float value) { sfxVolume = Mathf.Clamp01(value); ApplyVolumes(); }

    private void ApplyVolumes()
    {
        if (UsesMixer)
        {
            // Mixers work in decibels: 1 → 0 dB (full), 0.5 → -6 dB, 0 → -80 dB (silent).
            mixer.SetFloat(masterParameter, ToDecibels(masterVolume));
            mixer.SetFloat(musicParameter, ToDecibels(musicVolume));
            mixer.SetFloat(sfxParameter, ToDecibels(sfxVolume));
        }
        ApplyMusicVolume();
    }

    private void ApplyMusicVolume()
    {
        if (music[0] == null) return;
        float setting = UsesMixer ? 1f : masterVolume * musicVolume; // with a mixer, the MusicVolume parameter does it
        float level = setting * musicFadeLevel;

        // Equal-power crossfade between the repeat that's ending and the one starting.
        float t = loopCrossfade > 0f
            ? Mathf.Clamp01((float)((AudioSettings.dspTime - crossfadeStartDsp) / loopCrossfade))
            : 1f;
        music[activeMusic].volume = level * Mathf.Sin(t * Mathf.PI * 0.5f);
        music[1 - activeMusic].volume = level * Mathf.Cos(t * Mathf.PI * 0.5f);
    }

    private static float ToDecibels(float linear) => linear > 0.0001f ? Mathf.Log10(linear) * 20f : -80f;
}
