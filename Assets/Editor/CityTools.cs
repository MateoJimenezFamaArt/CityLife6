// Editor-only. Put in an "Editor" folder.
// Tools → Miami City → Set Up City In Scene   (run it once after dragging MiamiCity.obj into the scene)

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CityTools
{
    private static readonly string[] NoColliderObjects = { "Road_Markings", "Palms_Leaves" };

    [MenuItem("Tools/Miami City/Set Up City In Scene")]
    public static void SetUpCity()
    {
        GameObject city = FindOrPlaceCity();
        if (city == null) return;

        GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(city);
        string modelPath = source != null ? AssetDatabase.GetAssetPath(source) : null;
        if (string.IsNullOrEmpty(modelPath)) modelPath = FindAssetPath("MiamiCity t:Model");

        int colliders = FixColliders(city);
        MarkStatic(city);
        int materials = string.IsNullOrEmpty(modelPath) ? 0 : ExtractAndFixMaterials(modelPath);

        GameObject systems = CreateCitySystems(city);
        int plots = CreatePlots(city, systems.GetComponent<CityNavigation>());
        MoveToSpawn(city, systems.GetComponent<CityNavigation>());

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log($"Miami City set up: {colliders} colliders fixed, {materials} materials ready, {plots} plots, " +
                  "City Systems created. Add your car and character models to TrafficManager / PedestrianManager.");
    }

    // ---------- City model ----------

    private static GameObject FindOrPlaceCity()
    {
        GameObject city = GameObject.Find("MiamiCity");
        if (city != null) return city;

        string path = FindAssetPath("MiamiCity t:Model");
        if (path == null)
        {
            EditorUtility.DisplayDialog("Miami City", "Import the MiamiCity folder (MiamiCity.obj) into Assets first.", "OK");
            return null;
        }
        city = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        city.transform.position = Vector3.zero;
        Undo.RegisterCreatedObjectUndo(city, "Place Miami City");
        return city;
    }

    /// <summary>Every part gets a MeshCollider, except markings and palm leaves (you'd snag on them).</summary>
    private static int FixColliders(GameObject city)
    {
        int changed = 0;
        foreach (MeshFilter mf in city.GetComponentsInChildren<MeshFilter>())
        {
            bool wantCollider = !NoColliderObjects.Any(n => mf.name.StartsWith(n));
            MeshCollider mc = mf.GetComponent<MeshCollider>();
            if (wantCollider && mc == null) { Undo.AddComponent<MeshCollider>(mf.gameObject).sharedMesh = mf.sharedMesh; changed++; }
            if (!wantCollider && mc != null) { Undo.DestroyObjectImmediate(mc); changed++; }
        }
        return changed;
    }

    /// <summary>
    /// Only "Reflection Probe Static". Batching / Occluder / Occludee Static make Unity merge and
    /// cull the big city meshes when you press Play, which can make the whole city invisible.
    /// The city is a handful of large meshes already, so batching gains almost nothing here.
    /// </summary>
    private static void MarkStatic(GameObject city)
    {
        foreach (Transform t in city.GetComponentsInChildren<Transform>())
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic);
    }

    // ---------- Materials ----------

    /// <summary>
    /// Pull the materials out of the OBJ so they can be edited, link the textures listed in the .mtl,
    /// and make lamps + neon glow (emission), glass shiny, water reflective.
    /// </summary>
    private static int ExtractAndFixMaterials(string modelPath)
    {
        string folder = Path.GetDirectoryName(modelPath).Replace('\\', '/');
        string matFolder = folder + "/Materials";
        if (!AssetDatabase.IsValidFolder(matFolder)) AssetDatabase.CreateFolder(folder, "Materials");

        foreach (Material embedded in AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>())
        {
            string dest = $"{matFolder}/{embedded.name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(dest) == null) AssetDatabase.ExtractAsset(embedded, dest);
        }
        AssetDatabase.WriteImportSettingsIfDirty(modelPath);
        AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceUpdate);

        Dictionary<string, string> textures = ReadMtlTextures(Path.ChangeExtension(modelPath, ".mtl"));
        int count = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { matFolder }))
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (mat == null) continue;

            if (textures.TryGetValue(mat.name, out string texFile))
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{texFile}");
                if (tex != null && mat.mainTexture == null) mat.mainTexture = tex;
            }

            float smooth = mat.name.StartsWith("Glass") ? 0.85f : mat.name == "Water" ? 0.95f : 0.15f;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);

            if (mat.name == "LampGlow") MakeEmissive(mat, new Color(1f, 0.85f, 0.6f), 4f);
            if (mat.name == "NeonPink") MakeEmissive(mat, new Color(1f, 0.3f, 0.7f), 6f);
            if (mat.name == "FountainWater" && mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.95f);

            EditorUtility.SetDirty(mat);
            count++;
        }
        return count;
    }

    private static void MakeEmissive(Material mat, Color color, float intensity)
    {
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", color * intensity);
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
    }

    private static Dictionary<string, string> ReadMtlTextures(string mtlPath)
    {
        var map = new Dictionary<string, string>();
        if (!File.Exists(mtlPath)) return map;
        string current = null;
        foreach (string raw in File.ReadAllLines(mtlPath))
        {
            string line = raw.Trim();
            if (line.StartsWith("newmtl ")) current = line.Substring(7).Trim();
            else if (line.StartsWith("map_Kd ") && current != null) map[current] = line.Substring(7).Trim();
        }
        return map;
    }

    // ---------- Systems ----------

    private static GameObject CreateCitySystems(GameObject city)
    {
        GameObject systems = GameObject.Find("City Systems");
        if (systems == null)
        {
            systems = new GameObject("City Systems");
            Undo.RegisterCreatedObjectUndo(systems, "City Systems");
        }

        var nav = GetOrAdd<CityNavigation>(systems);
        var so = new SerializedObject(nav);
        string jsonPath = FindAssetPath("MiamiCity_Navigation");
        if (jsonPath != null) so.FindProperty("navigationFile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(jsonPath);
        so.FindProperty("cityRoot").objectReferenceValue = city.transform;
        so.ApplyModifiedPropertiesWithoutUndo();

        GetOrAdd<StreetLights>(systems);
        GetOrAdd<TrafficManager>(systems);
        GetOrAdd<PedestrianManager>(systems);

        var race = GetOrAdd<RaceManager>(systems);
        var rso = new SerializedObject(race);
        AssignClip(rso, "offerClip", "race_offer");
        AssignClip(rso, "beepClip", "race_beep");
        AssignClip(rso, "goClip", "race_go");
        AssignClip(rso, "winClip", "race_win");
        AssignClip(rso, "failClip", "race_fail");
        rso.ApplyModifiedPropertiesWithoutUndo();

        // Pedestrians reuse Alex's controller if it's in the project.
        var ped = systems.GetComponent<PedestrianManager>();
        var pso = new SerializedObject(ped);
        string controllerPath = FindAssetPath("Alex t:AnimatorController");
        if (controllerPath != null && pso.FindProperty("defaultController").objectReferenceValue == null)
            pso.FindProperty("defaultController").objectReferenceValue = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
        pso.ApplyModifiedPropertiesWithoutUndo();

        return systems;
    }

    private static void AssignClip(SerializedObject so, string field, string clipName)
    {
        string path = FindAssetPath(clipName + " t:AudioClip");
        if (path != null && so.FindProperty(field).objectReferenceValue == null)
            so.FindProperty(field).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    private static int CreatePlots(GameObject city, CityNavigation nav)
    {
        CityNavData data = LoadNav(nav);
        if (data?.plots == null) return 0;

        GameObject parent = GameObject.Find("Building Plots");
        if (parent == null)
        {
            parent = new GameObject("Building Plots");
            Undo.RegisterCreatedObjectUndo(parent, "Building Plots");
        }
        foreach (PlotData p in data.plots)
        {
            Transform existing = parent.transform.Find(p.name);
            GameObject plot = existing != null ? existing.gameObject : new GameObject(p.name);
            if (existing == null) Undo.RegisterCreatedObjectUndo(plot, "Plot");
            plot.transform.SetParent(parent.transform);
            plot.transform.position = city.transform.TransformPoint(p.center);
            plot.transform.rotation = city.transform.rotation;
            GetOrAdd<BuildingPlot>(plot).size = new Vector3(p.size.x, 0f, p.size.z);
        }
        return data.plots.Length;
    }

    private static void MoveToSpawn(GameObject city, CityNavigation nav)
    {
        CityNavData data = LoadNav(nav);
        if (data == null) return;

        PlayerController player = Object.FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            Undo.RecordObject(player.transform, "Move player to spawn");
            player.transform.position = city.transform.TransformPoint(data.playerSpawn);
        }
        Vehicle car = Object.FindFirstObjectByType<Vehicle>();
        if (car != null)
        {
            Undo.RecordObject(car.transform, "Move car to spawn");
            car.transform.SetPositionAndRotation(city.transform.TransformPoint(data.carSpawn),
                                                 city.transform.rotation * Quaternion.Euler(0f, data.carSpawnYaw, 0f));
        }
    }

    // ---------- Helpers ----------

    private static CityNavData LoadNav(CityNavigation nav)
    {
        var file = new SerializedObject(nav).FindProperty("navigationFile").objectReferenceValue as TextAsset;
        return file == null ? null : JsonUtility.FromJson<CityNavData>(file.text);
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }

    private static string FindAssetPath(string filter)
    {
        string[] guids = AssetDatabase.FindAssets(filter);
        return guids.Length == 0 ? null : AssetDatabase.GUIDToAssetPath(guids[0]);
    }
}