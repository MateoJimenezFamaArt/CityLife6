using UnityEngine;

/// <summary>
/// An empty plot in the city, ready for a custom building.
/// Drag your building model in as a CHILD of the plot, then right-click this component →
/// "Fit Building To Plot": it's centred, sat on the ground, and scaled down to fit if it's too big.
/// The yellow box (select the plot) shows the space you have.
/// </summary>
public class BuildingPlot : MonoBehaviour
{
    [Tooltip("Usable footprint (x = width, z = depth) in meters.")]
    public Vector3 size = new Vector3(82f, 0f, 62f);
    [Tooltip("Keep the building this far from the plot edges (m).")]
    public float margin = 2f;
    [Tooltip("Only scale DOWN to fit (never enlarge a small building).")]
    public bool onlyShrink = true;

    [ContextMenu("Fit Building To Plot")]
    public void FitBuilding()
    {
        if (transform.childCount == 0)
        {
            Debug.LogWarning($"{name}: drag a building model in as a child of this plot first.", this);
            return;
        }
        Transform building = transform.GetChild(0);
        building.localPosition = Vector3.zero;
        building.localRotation = Quaternion.identity;

        Bounds b = WorldBounds(building);
        if (b.size == Vector3.zero) return;

        float sx = (size.x - margin * 2f) / b.size.x;
        float sz = (size.z - margin * 2f) / b.size.z;
        float scale = Mathf.Min(sx, sz);
        if (onlyShrink) scale = Mathf.Min(scale, 1f);
        building.localScale *= scale;

        // Centre it and put its bottom on the plot.
        b = WorldBounds(building);
        Vector3 offset = transform.position - new Vector3(b.center.x, b.min.y, b.center.z);
        building.position += offset;
        Debug.Log($"{name}: fitted '{building.name}' (scale ×{scale:0.##}).", this);
    }

    private static Bounds WorldBounds(Transform t)
    {
        Renderer[] renderers = t.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(t.position, Vector3.zero);
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.75f, 0.1f, 0.9f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(new Vector3(0f, 0.5f, 0f), new Vector3(size.x, 1f, size.z));
        Gizmos.color = new Color(1f, 0.75f, 0.1f, 0.15f);
        Gizmos.DrawCube(new Vector3(0f, 0.05f, 0f), new Vector3(size.x - margin * 2f, 0.1f, size.z - margin * 2f));
    }
}
