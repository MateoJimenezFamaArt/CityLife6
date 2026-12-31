using UnityEngine;

/// <summary>
/// Fills the streets around the player with AI cars.
/// Drop in any car models (prefabs of just the 3D model: no VehicleMotor or Vehicle on them).
/// Each spawned car gets a collider, a kinematic Rigidbody, AITrafficCar, and a random paint colour.
/// </summary>
public class TrafficManager : PopulationSpawner
{
    [Header("Paint")]
    [Tooltip("Only materials whose name contains one of these words get repainted (e.g. Body, Paint). Empty = don't repaint.")]
    [SerializeField] private string[] paintMaterialKeywords = { "Body", "Paint", "Car" };
    [SerializeField] private Color[] paintColors =
    {
        new Color(0.95f, 0.95f, 0.95f), new Color(0.08f, 0.08f, 0.1f), new Color(0.75f, 0.1f, 0.12f),
        new Color(0.1f, 0.3f, 0.75f), new Color(0.95f, 0.55f, 0.7f), new Color(0.2f, 0.75f, 0.7f),
        new Color(0.95f, 0.8f, 0.2f), new Color(0.55f, 0.57f, 0.6f),
    };

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColor = Shader.PropertyToID("_Color");

    private void Reset()
    {
        maxCount = 25; spawnMinDistance = 70f; spawnMaxDistance = 240f; despawnDistance = 300f;
    }

    protected override int PickSpawnNode(Vector3 aroundPosition) =>
        Nav.RandomRoadNode(aroundPosition, spawnMinDistance, spawnMaxDistance);

    protected override Vector3 NodePosition(int node) => Nav.RoadPoint(node);

    protected override float ClearRadius => 6f;

    protected override PopulationAgent AddAgentComponent(GameObject instance)
    {
        // A collider so your car, other cars and pedestrians can bump into it.
        if (instance.GetComponentInChildren<Collider>() == null)
        {
            var box = instance.AddComponent<BoxCollider>();
            Bounds b = LocalBounds(instance);
            box.center = b.center; box.size = b.size;
        }
        if (instance.GetComponent<Rigidbody>() == null) instance.AddComponent<Rigidbody>();
        return instance.AddComponent<AITrafficCar>();
    }

    protected override void Place(PopulationAgent agent, int node)
    {
        ((AITrafficCar)agent).Begin(Nav, node);
        Repaint(agent.gameObject);
    }

    /// <summary>Random paint without creating new materials (MaterialPropertyBlock = cheap per-object colour).</summary>
    private void Repaint(GameObject car)
    {
        if (paintColors == null || paintColors.Length == 0 || paintMaterialKeywords == null || paintMaterialKeywords.Length == 0) return;
        Color color = paintColors[Random.Range(0, paintColors.Length)];
        foreach (Renderer r in car.GetComponentsInChildren<Renderer>())
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !NameMatches(mats[i].name)) continue;
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block, i);
                block.SetColor(BaseColor, color);
                block.SetColor(LegacyColor, color);
                r.SetPropertyBlock(block, i);
            }
        }
    }

    private bool NameMatches(string materialName)
    {
        foreach (string k in paintMaterialKeywords)
            if (!string.IsNullOrEmpty(k) && materialName.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static Bounds LocalBounds(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(new Vector3(0, 0.7f, 0), new Vector3(1.8f, 1.4f, 4.2f));
        Bounds world = renderers[0].bounds;
        foreach (Renderer r in renderers) world.Encapsulate(r.bounds);
        Vector3 center = go.transform.InverseTransformPoint(world.center);
        Vector3 size = go.transform.InverseTransformVector(world.size);
        return new Bounds(center, new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
    }
}
