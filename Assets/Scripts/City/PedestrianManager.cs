using UnityEngine;

/// <summary>
/// Fills the sidewalks around the player with pedestrians.
/// Drop in any Humanoid character prefabs (Mixamo characters work great). If a character has
/// no Animator Controller, the one you set here (e.g. Alex.controller) is given to it.
/// </summary>
public class PedestrianManager : PopulationSpawner
{
    [Header("Animation")]
    [Tooltip("Given to characters that have no controller. Alex.controller works (needs the MoveY parameter).")]
    [SerializeField] private RuntimeAnimatorController defaultController;

    private void Reset()
    {
        maxCount = 30; spawnMinDistance = 25f; spawnMaxDistance = 120f; despawnDistance = 150f; hiddenSpawnDistance = 60f;
    }

    protected override int PickSpawnNode(Vector3 aroundPosition) =>
        Nav.RandomWalkNode(aroundPosition, spawnMinDistance, spawnMaxDistance);

    protected override Vector3 NodePosition(int node) => Nav.WalkPoint(node);

    protected override float ClearRadius => 1.2f;

    protected override PopulationAgent AddAgentComponent(GameObject instance)
    {
        Animator animator = instance.GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController == null && defaultController != null)
            animator.runtimeAnimatorController = defaultController;

        if (instance.GetComponentInChildren<Collider>() == null)
        {
            var capsule = instance.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f; capsule.radius = 0.3f; capsule.center = new Vector3(0f, 0.9f, 0f);
        }
        if (instance.GetComponent<Rigidbody>() == null) instance.AddComponent<Rigidbody>();
        return instance.AddComponent<AIPedestrian>();
    }

    protected override void Place(PopulationAgent agent, int node) => ((AIPedestrian)agent).Begin(Nav, node);
}
