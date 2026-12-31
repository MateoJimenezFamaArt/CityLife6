using UnityEngine;

/// <summary>
/// Random street races from A to B.
///
///   Idle ──(random wait, while you're driving)──► Offer: pink beacon at a nearby crossing
///   Offer ──(drive into it and stop)──► Countdown 3-2-1-GO
///   Countdown ──► Racing: gold beacon far away, timer running
///   Racing ──(reach it in time)──► Won  /  (too slow or got out of the car) ──► Failed
///
/// Uses the race points (intersections) from CityNavigation. Best times are saved per route.
/// </summary>
public class RaceManager : MonoBehaviour
{
    private enum RaceState { Idle, Offered, Countdown, Racing, Result }

    [Header("When races appear")]
    [SerializeField] private Vector2 secondsBetweenOffers = new Vector2(45f, 120f);
    [SerializeField] private float offerLasts = 60f;
    [SerializeField] private Vector2 startDistance = new Vector2(60f, 250f);
    [SerializeField] private Vector2 raceDistance = new Vector2(400f, 900f);
    [Tooltip("For testing: offer a race as soon as you get in a car.")]
    [SerializeField] private bool offerImmediately = false;

    [Header("Rules")]
    [SerializeField] private float startRadius = 9f;
    [SerializeField] private float finishRadius = 12f;
    [Tooltip("Must be slower than this (km/h) in the start zone to begin the countdown.")]
    [SerializeField] private float maxStartSpeed = 10f;
    [Tooltip("Par time = route length ÷ this speed (km/h). The time limit is par × Time Limit Factor.")]
    [SerializeField] private float parSpeedKmh = 55f;
    [SerializeField] private float timeLimitFactor = 1.6f;

    [Header("Beacons")]
    [SerializeField] private Color startColor = new Color(1f, 0.25f, 0.65f);
    [SerializeField] private Color finishColor = new Color(1f, 0.8f, 0.2f);
    [SerializeField] private float beaconHeight = 60f;

    [Header("Sounds (optional)")]
    [SerializeField] private AudioClip offerClip;
    [SerializeField] private AudioClip beepClip;
    [SerializeField] private AudioClip goClip;
    [SerializeField] private AudioClip winClip;
    [SerializeField] private AudioClip failClip;

    private RaceState state = RaceState.Idle;
    private float timer, raceTime, timeLimit, parTime;
    private int startPoint, finishPoint;
    private int lastBeep;
    private string resultText;
    private Vehicle playerVehicle;
    private GameObject startBeacon, finishBeacon;
    private GUIStyle big, normal;

    private CityNavigation Nav => CityNavigation.Instance;
    private string RouteKey => $"Race_{startPoint}_{finishPoint}";
    private float BestTime => PlayerPrefs.GetFloat(RouteKey, 0f);

    private void Start()
    {
        timer = Random.Range(secondsBetweenOffers.x, secondsBetweenOffers.y);
        startBeacon = CreateBeacon("Race Start", startColor);
        finishBeacon = CreateBeacon("Race Finish", finishColor);
    }

    private void Update()
    {
        if (Nav == null || Nav.Data?.racePoints == null || Nav.Data.racePoints.Length < 2) return;
        playerVehicle = FindDrivenVehicle();

        switch (state)
        {
            case RaceState.Idle:      UpdateIdle(); break;
            case RaceState.Offered:   UpdateOffer(); break;
            case RaceState.Countdown: UpdateCountdown(); break;
            case RaceState.Racing:    UpdateRacing(); break;
            case RaceState.Result:
                timer -= Time.deltaTime;
                if (timer <= 0f) GoIdle();
                break;
        }
    }

    // ---------- States ----------

    private void UpdateIdle()
    {
        if (playerVehicle == null) return;       // races only while driving
        timer -= offerImmediately ? 999f : Time.deltaTime;
        if (timer <= 0f) OfferRace();
    }

    private void OfferRace()
    {
        Vector3 car = playerVehicle.transform.position;
        startPoint = RandomRacePoint(car, startDistance.x, startDistance.y);
        if (startPoint < 0) { timer = 5f; return; }
        finishPoint = RandomRacePoint(RacePoint(startPoint), raceDistance.x, raceDistance.y);
        if (finishPoint < 0) { timer = 5f; return; }

        float length = RouteLength();
        parTime = length / (parSpeedKmh / 3.6f);
        timeLimit = parTime * timeLimitFactor;

        PlaceBeacon(startBeacon, RacePoint(startPoint));
        state = RaceState.Offered;
        timer = offerLasts;
        offerImmediately = false;
        AudioManager.Play(offerClip, 0.8f);
    }

    private void UpdateOffer()
    {
        timer -= Time.deltaTime;
        if (timer <= 0f || playerVehicle == null) { GoIdle(); return; }

        Vector3 car = playerVehicle.transform.position;
        bool inZone = CityNavigation.FlatDistanceSqr(car, RacePoint(startPoint)) < startRadius * startRadius;
        if (inZone && Mathf.Abs(playerVehicle.Motor.SpeedKmh) < maxStartSpeed)
        {
            state = RaceState.Countdown;
            timer = 3.999f;
            lastBeep = 4;
        }
    }

    private void UpdateCountdown()
    {
        if (playerVehicle == null) { Fail("You left the car"); return; }
        timer -= Time.deltaTime;
        int number = Mathf.CeilToInt(timer);
        if (number < lastBeep && number > 0) { AudioManager.Play(beepClip, 0.8f); lastBeep = number; }
        if (timer <= 0f)
        {
            state = RaceState.Racing;
            raceTime = 0f;
            startBeacon.SetActive(false);
            PlaceBeacon(finishBeacon, RacePoint(finishPoint));
            AudioManager.Play(goClip, 0.9f);
        }
    }

    private void UpdateRacing()
    {
        if (playerVehicle == null) { Fail("You left the car"); return; }
        raceTime += Time.deltaTime;
        if (raceTime > timeLimit) { Fail("Out of time"); return; }

        if (CityNavigation.FlatDistanceSqr(playerVehicle.transform.position, RacePoint(finishPoint)) < finishRadius * finishRadius)
            Win();
    }

    private void Win()
    {
        float best = BestTime;
        bool newRecord = best <= 0f || raceTime < best;
        if (newRecord) { PlayerPrefs.SetFloat(RouteKey, raceTime); PlayerPrefs.Save(); }
        string medal = raceTime <= parTime ? "GOLD" : raceTime <= parTime * 1.25f ? "SILVER" : "BRONZE";
        resultText = $"FINISHED!  {FormatTime(raceTime)}  ({medal})" + (newRecord ? "\nNEW BEST TIME!" : $"\nBest: {FormatTime(best)}");
        EndRace(winClip);
    }

    private void Fail(string reason)
    {
        resultText = $"RACE FAILED: {reason}";
        EndRace(failClip);
    }

    private void EndRace(AudioClip clip)
    {
        AudioManager.Play(clip, 0.9f);
        startBeacon.SetActive(false);
        finishBeacon.SetActive(false);
        state = RaceState.Result;
        timer = 5f;
    }

    private void GoIdle()
    {
        startBeacon.SetActive(false);
        finishBeacon.SetActive(false);
        state = RaceState.Idle;
        timer = Random.Range(secondsBetweenOffers.x, secondsBetweenOffers.y);
    }

    [ContextMenu("Offer A Race Now")]
    private void OfferNow() { offerImmediately = true; if (state != RaceState.Idle) GoIdle(); }

    // ---------- Helpers ----------

    private Vector3 RacePoint(int i) => Nav.ToWorld(Nav.Data.racePoints[i]);

    private int RandomRacePoint(Vector3 center, float min, float max)
    {
        var points = Nav.Data.racePoints;
        for (int tries = 0; tries < 60; tries++)
        {
            int i = Random.Range(0, points.Length);
            float d = Mathf.Sqrt(CityNavigation.FlatDistanceSqr(center, RacePoint(i)));
            if (d >= min && d <= max) return i;
        }
        return -1;
    }

    /// <summary>City streets are a grid, so the real driving distance ≈ |dx| + |dz|.</summary>
    private float RouteLength()
    {
        Vector3 a = RacePoint(startPoint), b = RacePoint(finishPoint);
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.z - b.z);
    }

    private static Vehicle FindDrivenVehicle()
    {
        foreach (Vehicle v in FindObjectsByType<Vehicle>(FindObjectsSortMode.None))
            if (v.IsOccupied) return v;
        return null;
    }

    private GameObject CreateBeacon(string beaconName, Color color)
    {
        var root = new GameObject(beaconName);
        root.transform.SetParent(transform);

        var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beam.name = "Beam";
        Destroy(beam.GetComponent<Collider>());
        beam.transform.SetParent(root.transform);
        beam.transform.localPosition = new Vector3(0f, beaconHeight / 2f, 0f);
        beam.transform.localScale = new Vector3(2.5f, beaconHeight / 2f, 2.5f);

        var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "Ring";
        Destroy(ring.GetComponent<Collider>());
        ring.transform.SetParent(root.transform);
        ring.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        ring.transform.localScale = new Vector3(startRadius * 2f, 0.02f, startRadius * 2f);

        Material glow = CreateGlowMaterial(color);
        beam.GetComponent<Renderer>().sharedMaterial = glow;
        ring.GetComponent<Renderer>().sharedMaterial = glow;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        root.SetActive(false);
        return root;
    }

    /// <summary>Unlit, see-through, HDR-bright, so bloom makes it glow.</summary>
    private static Material CreateGlowMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        var m = new Material(shader);
        Color c = color * 2.5f; c.a = 0.45f;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);   // transparent (URP)
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        return m;
    }

    private void PlaceBeacon(GameObject beacon, Vector3 position)
    {
        beacon.transform.position = position;
        beacon.SetActive(true);
    }

    private static string FormatTime(float t) => $"{(int)(t / 60f)}:{t % 60f:00.00}";

    // ---------- HUD ----------

    private void OnGUI()
    {
        if (state == RaceState.Idle) return;
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            normal = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }
        float w = Screen.width;
        Rect top = new Rect(0f, 20f, w, 44f), sub = new Rect(0f, 64f, w, 28f), sub2 = new Rect(0f, 90f, w, 28f);

        switch (state)
        {
            case RaceState.Offered:
                Shadowed(top, "STREET RACE AVAILABLE", normal, startColor);
                Shadowed(sub, $"Drive into the pink beacon and stop   {Compass(RacePoint(startPoint))}   ({timer:0}s left)", normal, Color.white);
                break;
            case RaceState.Countdown:
                Shadowed(new Rect(0f, Screen.height * 0.3f, w, 60f), Mathf.CeilToInt(timer).ToString(), big, Color.white);
                break;
            case RaceState.Racing:
                Shadowed(top, FormatTime(raceTime), big, raceTime > parTime ? new Color(1f, 0.6f, 0.4f) : Color.white);
                Shadowed(sub, $"Finish {Compass(RacePoint(finishPoint))}   Par {FormatTime(parTime)}   Limit {FormatTime(timeLimit)}", normal, finishColor);
                if (BestTime > 0f) Shadowed(sub2, $"Best {FormatTime(BestTime)}", normal, Color.white);
                break;
            case RaceState.Result:
                Shadowed(new Rect(0f, Screen.height * 0.3f, w, 90f), resultText, big, Color.white);
                break;
        }
    }

    /// <summary>"AHEAD-RIGHT 340 m": direction relative to where the camera is looking, plus the distance.</summary>
    private string Compass(Vector3 target)
    {
        Transform view = Camera.main != null ? Camera.main.transform : transform;
        Vector3 to = target - view.position; to.y = 0f;
        Vector3 fwd = view.forward; fwd.y = 0f;
        float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
        string[] arrows = { "AHEAD", "AHEAD-RIGHT", "RIGHT", "BEHIND-RIGHT", "BEHIND", "BEHIND-LEFT", "LEFT", "AHEAD-LEFT" };
        int index = Mathf.RoundToInt(((angle + 360f) % 360f) / 45f) % 8;
        return $"{arrows[index]} {to.magnitude:0} m";
    }

    private static void Shadowed(Rect rect, string text, GUIStyle style, Color color)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
        GUI.color = color;
        GUI.Label(rect, text, style);
        GUI.color = Color.white;
    }
}
