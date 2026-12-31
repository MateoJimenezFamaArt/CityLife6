using UnityEngine;

/// <summary>
/// The city has ~580 lamps. Real lights for all of them would be far too slow, so this keeps a
/// small set of real lights (e.g. 16) and moves them to the lamps nearest the camera.
/// Far away, the glowing lamp heads (emissive material + bloom) do the job by themselves.
/// </summary>
public class StreetLights : MonoBehaviour
{
    [SerializeField] private bool lightsOn = true;
    [SerializeField] private int realLights = 16;
    [SerializeField] private Color color = new Color(1f, 0.78f, 0.52f);
    [SerializeField] private float intensity = 6f;
    [SerializeField] private float range = 16f;
    [SerializeField] private float updateInterval = 0.4f;

    private Light[] pool;
    private float timer;
    private readonly System.Collections.Generic.List<int> nearest = new System.Collections.Generic.List<int>();

    public bool LightsOn { get => lightsOn; set { lightsOn = value; timer = 0f; } }

    private void Start()
    {
        pool = new Light[realLights];
        for (int i = 0; i < realLights; i++)
        {
            var go = new GameObject($"StreetLight_{i}");
            go.transform.SetParent(transform);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;   // shadows from many lights are expensive
            l.enabled = false;
            pool[i] = l;
        }
    }

    private void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = updateInterval;

        CityNavigation nav = CityNavigation.Instance;
        Camera cam = Camera.main;
        if (nav == null || nav.Data?.lamps == null || cam == null || pool == null) return;

        if (!lightsOn)
        {
            foreach (Light l in pool) l.enabled = false;
            return;
        }

        // Find the N lamps closest to the camera (simple partial sort, fine for a few hundred lamps).
        Vector3 c = cam.transform.position;
        Vector3[] lamps = nav.Data.lamps;
        nearest.Clear();
        for (int i = 0; i < lamps.Length; i++)
        {
            float d = (nav.ToWorld(lamps[i]) - c).sqrMagnitude;
            int insertAt = nearest.Count;
            while (insertAt > 0 && (nav.ToWorld(lamps[nearest[insertAt - 1]]) - c).sqrMagnitude > d) insertAt--;
            if (insertAt < realLights)
            {
                nearest.Insert(insertAt, i);
                if (nearest.Count > realLights) nearest.RemoveAt(nearest.Count - 1);
            }
        }

        for (int i = 0; i < pool.Length; i++)
        {
            bool use = i < nearest.Count;
            pool[i].enabled = use;
            if (use) pool[i].transform.position = nav.ToWorld(lamps[nearest[i]]);
        }
    }
}
