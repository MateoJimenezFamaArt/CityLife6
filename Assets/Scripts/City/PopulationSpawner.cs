using System.Collections.Generic;
using UnityEngine;

/// <summary>Base for anything the spawners create (AI cars, pedestrians).</summary>
public abstract class PopulationAgent : MonoBehaviour
{
    [HideInInspector] public int prefabIndex;
}

/// <summary>
/// Keeps a crowd of agents alive AROUND THE PLAYER only, so a big city stays fast:
///   • spawns new ones between Spawn Min and Spawn Max distance, out of the camera's view
///   • despawns the ones that get too far away
///   • reuses old objects (pooling) instead of Instantiate/Destroy every time
/// TrafficManager and PedestrianManager inherit this and only say WHERE and HOW to place agents.
/// </summary>
public abstract class PopulationSpawner : MonoBehaviour
{
    [Header("Models (any number, picked at random)")]
    [SerializeField] protected GameObject[] prefabs;

    [Header("Population")]
    [SerializeField] protected int maxCount = 20;
    [SerializeField] protected float spawnMinDistance = 50f;
    [SerializeField] protected float spawnMaxDistance = 200f;
    [SerializeField] protected float despawnDistance = 260f;
    [Tooltip("Never pop into view closer than this (m).")]
    [SerializeField] protected float hiddenSpawnDistance = 120f;
    [SerializeField] protected float checkInterval = 0.5f;
    [Tooltip("Who the crowd follows. Empty = the main camera.")]
    [SerializeField] protected Transform center;

    protected readonly List<PopulationAgent> active = new List<PopulationAgent>();
    private readonly List<PopulationAgent> pool = new List<PopulationAgent>();
    private float timer;

    public int ActiveCount => active.Count;

    protected CityNavigation Nav => CityNavigation.Instance;

    protected virtual void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = checkInterval;

        if (Nav == null || prefabs == null || prefabs.Length == 0) return;
        Transform follow = center != null ? center : (Camera.main != null ? Camera.main.transform : null);
        if (follow == null) return;
        Vector3 c = follow.position;

        // 1) Despawn the far ones
        for (int i = active.Count - 1; i >= 0; i--)
        {
            if (active[i] == null) { active.RemoveAt(i); continue; }
            if (CityNavigation.FlatDistanceSqr(active[i].transform.position, c) > despawnDistance * despawnDistance)
                Release(active[i]);
        }

        // 2) Spawn a few new ones per check (not all at once)
        for (int tries = 0; tries < 3 && active.Count < maxCount; tries++)
        {
            int node = PickSpawnNode(c);
            if (node < 0) break;
            Vector3 position = NodePosition(node);
            if (IsVisibleAndClose(position, c)) continue;
            if (!IsClear(position)) continue;

            int prefabIndex = Random.Range(0, prefabs.Length);
            if (prefabs[prefabIndex] == null) continue;
            PopulationAgent agent = Get(prefabIndex);
            Place(agent, node);
            agent.gameObject.SetActive(true);
            active.Add(agent);
        }
    }

    // ---------- What each spawner decides ----------

    protected abstract int PickSpawnNode(Vector3 aroundPosition);
    protected abstract Vector3 NodePosition(int node);
    protected abstract PopulationAgent AddAgentComponent(GameObject instance);
    protected abstract void Place(PopulationAgent agent, int node);
    protected virtual float ClearRadius => 3f;

    // ---------- Pooling ----------

    private PopulationAgent Get(int prefabIndex)
    {
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] != null && pool[i].prefabIndex == prefabIndex)
            {
                PopulationAgent reused = pool[i];
                pool.RemoveAt(i);
                return reused;
            }
        }
        // Set it up while ACTIVE (bounds and Awake need that), then hide it until it's placed.
        GameObject instance = Instantiate(prefabs[prefabIndex], transform);
        PopulationAgent agent = AddAgentComponent(instance);
        agent.prefabIndex = prefabIndex;
        instance.SetActive(false);
        return agent;
    }

    protected void Release(PopulationAgent agent)
    {
        active.Remove(agent);
        agent.gameObject.SetActive(false);
        pool.Add(agent);
    }

    private bool IsVisibleAndClose(Vector3 position, Vector3 c)
    {
        if (CityNavigation.FlatDistanceSqr(position, c) > hiddenSpawnDistance * hiddenSpawnDistance) return false;
        Camera cam = Camera.main;
        if (cam == null) return false;
        Vector3 v = cam.WorldToViewportPoint(position + Vector3.up);
        return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
    }

    private bool IsClear(Vector3 position)
    {
        foreach (PopulationAgent a in active)
        {
            if ((a.transform.position - position).sqrMagnitude < ClearRadius * ClearRadius * 4f) return false;
        }
        return true;
    }

    /// <summary>Height of the ground under a point, ignoring the agent itself. Returns fallback if nothing is hit.</summary>
    public static float GroundHeight(Vector3 position, Transform self, float fallback)
    {
        var hits = Physics.RaycastAll(position + Vector3.up * 3f, Vector3.down, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.MinValue;
        foreach (RaycastHit hit in hits)
        {
            if (self != null && hit.collider.transform.IsChildOf(self)) continue;
            if (hit.collider.attachedRigidbody != null) continue; // only the city counts as ground, not cars or people
            if (hit.point.y > best && hit.point.y < position.y + 1.5f) best = hit.point.y;
        }
        return best == float.MinValue ? fallback : best;
    }
}
