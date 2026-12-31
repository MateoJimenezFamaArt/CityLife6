using UnityEngine;

/// <summary>
/// Footstep, jump and landing sounds for a humanoid character.
///
/// WHEN a step plays (choose one):
///   • Auto Detect (default): watches the foot bones. When a foot comes down to its lowest
///     point after being lifted, that's a step. Works with any walk, strafe or turn clip, no setup.
///   • Animation Events: add an event named "Footstep" on the frames where a foot lands.
///     Most exact, but you place them by hand on every clip.
///
/// WHICH sound plays: a raycast under the feet reads the ground's material name
/// (e.g. "Grass", "Asphalt", "Wood") and picks that surface's sounds.
///
/// Put this on the character MODEL (the object with the Animator, e.g. Alex).
/// </summary>
[RequireComponent(typeof(Animator))]
public class Footsteps : MonoBehaviour
{
    public enum DetectionMode { AutoDetect, AnimationEvents }

    [System.Serializable]
    public class Surface
    {
        public string name = "Concrete";
        [Tooltip("If the ground's material name contains any of these words, use this surface.")]
        public string[] materialKeywords = { "Concrete" };
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 0.6f;
    }

    [Header("Detection")]
    [SerializeField] private DetectionMode mode = DetectionMode.AutoDetect;
    [Tooltip("Below this speed (m/s) no steps play, unless turning in place.")]
    [SerializeField] private float minSpeed = 0.3f;
    [Tooltip("Auto Detect: how far (m) a foot must rise before the next touchdown counts.")]
    [SerializeField] private float liftHeight = 0.07f;
    [Tooltip("Auto Detect: a foot within this height (m) of its lowest point counts as planted.")]
    [SerializeField] private float plantTolerance = 0.03f;
    [SerializeField] private float minTimeBetweenSteps = 0.18f;

    [Header("Surfaces (first one = default)")]
    [SerializeField] private Surface[] surfaces =
    {
        new Surface { name = "Concrete", materialKeywords = new[] { "Sidewalk", "Concrete", "Podium", "Stone", "Tile" }, volume = 0.6f },
        new Surface { name = "Asphalt",  materialKeywords = new[] { "Asphalt", "Road", "Lane" }, volume = 0.6f },
        new Surface { name = "Grass",    materialKeywords = new[] { "Grass", "Dirt", "Sand" }, volume = 0.5f },
        new Surface { name = "Wood",     materialKeywords = new[] { "Wood", "Pier", "Plank" }, volume = 0.7f },
    };
    [SerializeField] private LayerMask groundMask = 1; // Default layer

    [Header("Jump & land")]
    [SerializeField] private AudioClip jumpClip;
    [SerializeField] private AudioClip landClip;
    [Tooltip("Must be in the air at least this long for a landing sound.")]
    [SerializeField] private float minAirTime = 0.25f;

    [Header("Variation")]
    [SerializeField] private float pitchVariation = 0.08f;
    [Tooltip("Steps get quieter when walking slowly.")]
    [SerializeField] private float fullVolumeSpeed = 1.8f;

    private Animator animator;
    private Rigidbody body;
    private PlayerController controller;
    private Transform leftFoot, rightFoot;
    private readonly FootState left = new FootState(), right = new FootState();
    private float lastStepTime;
    private int lastClipIndex = -1;
    private bool wasGrounded = true;
    private float airTime;
    private bool hasTurningParam;

    private class FootState
    {
        public float lowest = float.MaxValue; // lowest height seen recently = "on the ground"
        public bool lifted;
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        body = GetComponentInParent<Rigidbody>();
        controller = GetComponentInParent<PlayerController>();

        if (animator.isHuman)
        {
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        else if (mode == DetectionMode.AutoDetect)
        {
            Debug.LogWarning("Footsteps: Auto Detect needs a Humanoid rig. Switching to Animation Events.", this);
            mode = DetectionMode.AnimationEvents;
        }

        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == "IsTurning" && p.type == AnimatorControllerParameterType.Bool) hasTurningParam = true;
        }
    }

    /// <summary>True when Alex is walking around on foot (not driving, not in the air).</summary>
    private bool OnFoot => controller == null || (controller.enabled && controller.IsGrounded);

    private float HorizontalSpeed
    {
        get
        {
            if (body == null) return 0f;
            Vector3 v = body.linearVelocity;
            return new Vector2(v.x, v.z).magnitude;
        }
    }

    private void Update()
    {
        HandleJumpAndLand();

        if (mode != DetectionMode.AutoDetect || leftFoot == null || rightFoot == null) return;

        bool turning = hasTurningParam && animator.GetBool("IsTurning");
        bool moving = HorizontalSpeed > minSpeed || turning;
        if (!OnFoot || !moving)
        {
            left.lifted = right.lifted = false;
            return;
        }

        CheckFoot(leftFoot, left);
        CheckFoot(rightFoot, right);
    }

    /// <summary>
    /// Foot height relative to the character. We remember the lowest point the foot reaches
    /// (that's when it's on the ground). A step = the foot was lifted, and now it's back down.
    /// </summary>
    private void CheckFoot(Transform foot, FootState state)
    {
        float height = foot.position.y - transform.position.y;

        // The "lowest" slowly drifts up, so it adapts if the character's pose changes.
        state.lowest = Mathf.Min(state.lowest + 0.02f * Time.deltaTime, height);

        if (height > state.lowest + liftHeight)
        {
            state.lifted = true;
        }
        else if (state.lifted && height < state.lowest + plantTolerance)
        {
            state.lifted = false;
            PlayStep(foot.position);
        }
    }

    // ---------- Animation Events mode ----------

    /// <summary>
    /// Called by an Animation Event named "Footstep". In a blend tree several clips play at once,
    /// so we only listen to the clip that's mostly playing (weight above 0.5).
    /// </summary>
    public void Footstep(AnimationEvent animationEvent)
    {
        if (mode != DetectionMode.AnimationEvents) return;
        if (animationEvent.animatorClipInfo.weight < 0.5f) return;
        if (!OnFoot || HorizontalSpeed < minSpeed * 0.5f) return;
        PlayStep(transform.position);
    }

    // ---------- Sounds ----------

    private void PlayStep(Vector3 position)
    {
        if (Time.time - lastStepTime < minTimeBetweenSteps) return;
        lastStepTime = Time.time;

        Surface surface = DetectSurface();
        if (surface == null || surface.clips == null || surface.clips.Length == 0) return;

        AudioClip clip = PickClip(surface.clips);
        float speedFactor = Mathf.Lerp(0.5f, 1f, HorizontalSpeed / Mathf.Max(fullVolumeSpeed, 0.01f));
        float pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        AudioManager.Play(clip, position, surface.volume * speedFactor, pitch);
    }

    /// <summary>Random clip, but never the same one twice in a row (sounds robotic otherwise).</summary>
    private AudioClip PickClip(AudioClip[] clips)
    {
        if (clips.Length == 1) return clips[0];
        int index;
        do { index = Random.Range(0, clips.Length); } while (index == lastClipIndex);
        lastClipIndex = index;
        return clips[index];
    }

    private void HandleJumpAndLand()
    {
        if (controller == null || !controller.enabled) { wasGrounded = true; airTime = 0f; return; }

        bool grounded = controller.IsGrounded;
        if (!grounded) airTime += Time.deltaTime;

        if (wasGrounded && !grounded && body != null && body.linearVelocity.y > 1.5f)
        {
            AudioManager.Play(jumpClip, transform.position, 0.6f, 1f + Random.Range(-0.05f, 0.05f));
        }
        else if (!wasGrounded && grounded)
        {
            if (airTime >= minAirTime)
            {
                float hardness = Mathf.Clamp01(airTime / 1.0f); // longer fall = louder landing
                AudioManager.Play(landClip, transform.position, Mathf.Lerp(0.5f, 1f, hardness), 1f + Random.Range(-0.05f, 0.05f));
                lastStepTime = Time.time; // no extra footstep right on top of the landing
            }
            airTime = 0f;
        }
        wasGrounded = grounded;
    }

    // ---------- What are we standing on? ----------

    private Surface DetectSurface()
    {
        if (surfaces == null || surfaces.Length == 0) return null;

        Vector3 origin = transform.position + Vector3.up * 0.5f;
        if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.5f, groundMask, QueryTriggerInteraction.Ignore))
            return surfaces[0];

        string materialName = GetMaterialName(hit);
        if (!string.IsNullOrEmpty(materialName))
        {
            foreach (Surface s in surfaces)
            {
                foreach (string keyword in s.materialKeywords)
                {
                    if (!string.IsNullOrEmpty(keyword) &&
                        materialName.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return s;
                }
            }
        }
        return surfaces[0];
    }

    /// <summary>
    /// The name of the material we hit. A city mesh uses many materials (one per sub-mesh),
    /// so for mesh colliders we find which sub-mesh the hit triangle belongs to.
    /// </summary>
    private static string GetMaterialName(RaycastHit hit)
    {
        Renderer renderer = hit.collider.GetComponent<Renderer>();
        if (renderer == null || renderer.sharedMaterials.Length == 0) return hit.collider.name;

        Material[] materials = renderer.sharedMaterials;
        if (hit.collider is MeshCollider meshCollider && meshCollider.sharedMesh != null && hit.triangleIndex >= 0)
        {
            Mesh mesh = meshCollider.sharedMesh;
            int index = hit.triangleIndex * 3;
            for (int i = 0; i < mesh.subMeshCount && i < materials.Length; i++)
            {
                var sub = mesh.GetSubMesh(i);
                if (index >= sub.indexStart && index < sub.indexStart + sub.indexCount)
                    return materials[i] != null ? materials[i].name : null;
            }
        }
        return materials[0] != null ? materials[0].name : null;
    }
}
