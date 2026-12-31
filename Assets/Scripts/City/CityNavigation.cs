using System;
using System.Collections.Generic;
using UnityEngine;

// ---------- The data inside MiamiCity_Navigation.json (field names must match the file) ----------

[Serializable] public class RoadNode { public Vector3 p; public int[] next; }   // lane point → where cars may go next
[Serializable] public class WalkNode { public Vector3 p; public int[] links; }  // sidewalk point → its neighbours
[Serializable] public class PlotData { public string name; public Vector3 center; public Vector3 size; }
[Serializable] public class LandmarkData { public string name; public float x, z, height; }

[Serializable]
public class CityNavData
{
    public RoadNode[] roadNodes;
    public WalkNode[] walkNodes;
    public Vector3[] racePoints;
    public Vector3[] lamps;
    public PlotData[] plots;
    public LandmarkData[] landmarks;
    public Vector3 playerSpawn;
    public Vector3 carSpawn;
    public float carSpawnYaw;
}

/// <summary>
/// Loads the city's navigation file once and answers questions about it:
/// "where can a car go from here?", "give me a sidewalk point 100 m away", "where are the lamps?".
/// Traffic, pedestrians, races and streetlights all ask this one object.
/// </summary>
public class CityNavigation : MonoBehaviour
{
    public static CityNavigation Instance { get; private set; }

    [Tooltip("MiamiCity_Navigation.json from the city folder.")]
    [SerializeField] private TextAsset navigationFile;
    [Tooltip("Optional: the city model. If you move, rotate or scale the city, every point follows it.")]
    [SerializeField] private Transform cityRoot;
    [SerializeField] private bool drawRoadsGizmo = true;
    [SerializeField] private bool drawSidewalksGizmo = false;

    public CityNavData Data { get; private set; }
    public int RoadCount => Data?.roadNodes?.Length ?? 0;
    public int WalkCount => Data?.walkNodes?.Length ?? 0;

    private void Awake()
    {
        Instance = this;
        Load();
    }

    private void Load()
    {
        if (Data != null || navigationFile == null) return;
        Data = JsonUtility.FromJson<CityNavData>(navigationFile.text);
    }

    public Vector3 ToWorld(Vector3 cityPoint) => cityRoot != null ? cityRoot.TransformPoint(cityPoint) : cityPoint;

    public Vector3 RoadPoint(int index) => ToWorld(Data.roadNodes[index].p);
    public Vector3 WalkPoint(int index) => ToWorld(Data.walkNodes[index].p);
    public int[] RoadNext(int index) => Data.roadNodes[index].next;
    public int[] WalkLinks(int index) => Data.walkNodes[index].links;

    public int NearestRoadNode(Vector3 position) => Nearest(position, RoadCount, RoadPoint);
    public int NearestWalkNode(Vector3 position) => Nearest(position, WalkCount, WalkPoint);

    /// <summary>A random lane point between minDistance and maxDistance from 'center' (flat distance). -1 if none.</summary>
    public int RandomRoadNode(Vector3 center, float minDistance, float maxDistance) =>
        RandomBetween(center, minDistance, maxDistance, RoadCount, RoadPoint);

    public int RandomWalkNode(Vector3 center, float minDistance, float maxDistance) =>
        RandomBetween(center, minDistance, maxDistance, WalkCount, WalkPoint);

    private static int Nearest(Vector3 position, int count, Func<int, Vector3> point)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            float d = FlatDistanceSqr(position, point(i));
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return best;
    }

    private static readonly List<int> candidates = new List<int>();

    private static int RandomBetween(Vector3 center, float min, float max, int count, Func<int, Vector3> point)
    {
        candidates.Clear();
        float min2 = min * min, max2 = max * max;
        for (int i = 0; i < count; i++)
        {
            float d = FlatDistanceSqr(center, point(i));
            if (d >= min2 && d <= max2) candidates.Add(i);
        }
        return candidates.Count == 0 ? -1 : candidates[UnityEngine.Random.Range(0, candidates.Count)];
    }

    public static float FlatDistanceSqr(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return dx * dx + dz * dz;
    }

    // ---------- Debug drawing (select the object to see the network) ----------

    private void OnDrawGizmosSelected()
    {
        if (Data == null && navigationFile != null) Data = JsonUtility.FromJson<CityNavData>(navigationFile.text);
        if (Data == null) return;

        if (drawRoadsGizmo && Data.roadNodes != null)
        {
            Gizmos.color = new Color(0.3f, 0.6f, 1f);
            for (int i = 0; i < Data.roadNodes.Length; i++)
            {
                Vector3 a = RoadPoint(i) + Vector3.up * 0.3f;
                foreach (int n in Data.roadNodes[i].next) Gizmos.DrawLine(a, RoadPoint(n) + Vector3.up * 0.3f);
            }
        }
        if (drawSidewalksGizmo && Data.walkNodes != null)
        {
            Gizmos.color = new Color(0.3f, 1f, 0.5f);
            for (int i = 0; i < Data.walkNodes.Length; i++)
            {
                Vector3 a = WalkPoint(i) + Vector3.up * 0.3f;
                foreach (int n in Data.walkNodes[i].links)
                    if (n > i) Gizmos.DrawLine(a, WalkPoint(n) + Vector3.up * 0.3f);
            }
        }
    }
}
