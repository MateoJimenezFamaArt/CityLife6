// Put this file in an "Editor" folder (e.g. Assets/Editor/MiamiSunsetSetup.cs).
// Needs the Universal Render Pipeline (URP), which the Unity 6 "Universal 3D" template uses.
//
// Tools → Miami Sunset → Apply To Open Scene
//   • skybox material from MiamiSunset_Sky.png (sun in the west, behind the skyline from the bay)
//   • sunset directional light, sky-based ambient light, pink fog
//   • a post-processing profile (bloom, tonemapping, colour grading, vignette, grain)
//   • turns on post-processing + HDR so it all shows up
// Everything it creates goes in Assets/MiamiSunset/. Change any value afterwards in the Inspector.

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class MiamiSunsetSetup
{
    private const string Folder = "Assets/MiamiSunset";

    // Light comes from the west (-X), low in the sky, like the sun in the skybox.
    private static readonly Vector3 SunRotation = new Vector3(14f, 90f, 0f);
    private static readonly Color SunColor = new Color(1f, 0.66f, 0.52f);
    private static readonly Color FogColor = new Color(0.86f, 0.50f, 0.60f);

    [MenuItem("Tools/Miami Sunset/Apply To Open Scene")]
    public static void Apply()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "MiamiSunset");

        Material sky = CreateSkybox();
        if (sky == null) return;

        SetupLighting(sky);
        SetupPostProcessing();
        EnableCameraPostProcessing();
        TuneWater();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("Miami Sunset applied. Save the scene to keep it (Ctrl+S).");
    }

    // ---------- Skybox ----------

    private static Material CreateSkybox()
    {
        string[] found = AssetDatabase.FindAssets("MiamiSunset_Sky t:Texture2D");
        if (found.Length == 0)
        {
            EditorUtility.DisplayDialog("Miami Sunset", "Import MiamiSunset_Sky.png into your project first.", "OK");
            return null;
        }
        string texPath = AssetDatabase.GUIDToAssetPath(found[0]);

        // Import settings for a 360° panorama: no mipmaps (they cause a visible seam), wrap around horizontally.
        var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
        importer.textureShape = TextureImporterShape.Texture2D;
        importer.mipmapEnabled = false;
        importer.wrapModeU = TextureWrapMode.Repeat;
        importer.wrapModeV = TextureWrapMode.Clamp;
        importer.maxTextureSize = 4096;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();

        string matPath = $"{Folder}/MiamiSunset_Skybox.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Skybox/Panoramic"));
            AssetDatabase.CreateAsset(mat, matPath);
        }
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        mat.SetFloat("_Mapping", 1f);     // Latitude-Longitude layout
        mat.SetFloat("_ImageType", 0f);   // full 360°
        mat.SetFloat("_Exposure", 1.15f);
        mat.SetFloat("_Rotation", 180f);  // sun in the west (-X): behind the skyline seen from the bay
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ---------- Lighting ----------

    private static void SetupLighting(Material sky)
    {
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Skybox;   // the pink sky tints every shadow
        RenderSettings.ambientIntensity = 1.1f;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;

        RenderSettings.fog = true;                          // haze makes the city feel huge
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogStartDistance = 150f;
        RenderSettings.fogEndDistance = 1400f;

        Light sun = RenderSettings.sun;
        if (sun == null)
        {
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) { sun = l; break; }
            }
        }
        if (sun == null)
        {
            sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
        }
        Undo.RecordObject(sun, "Miami Sunset light");
        Undo.RecordObject(sun.transform, "Miami Sunset light");
        sun.transform.rotation = Quaternion.Euler(SunRotation);
        sun.color = SunColor;
        sun.intensity = 1.6f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        RenderSettings.sun = sun;

        DynamicGI.UpdateEnvironment(); // recompute ambient light from the new sky
    }

    // ---------- Post-processing ----------

    private static void SetupPostProcessing()
    {
        Volume volume = null;
        foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (v.isGlobal) { volume = v; break; }
        }
        if (volume == null)
        {
            volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
        }

        // A NEW profile, so your original one stays untouched.
        string profilePath = $"{Folder}/MiamiSunset_PostFX.asset";
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);
        }

        var tonemap = Get<Tonemapping>(profile);
        tonemap.mode.Override(TonemappingMode.ACES);                // filmic highlights

        var bloom = Get<Bloom>(profile);
        bloom.threshold.Override(0.9f);
        bloom.intensity.Override(0.8f);
        bloom.scatter.Override(0.7f);
        bloom.tint.Override(new Color(1f, 0.78f, 0.86f));           // pink glow around bright things

        var color = Get<ColorAdjustments>(profile);
        color.postExposure.Override(0.25f);
        color.contrast.Override(12f);
        color.saturation.Override(15f);
        color.colorFilter.Override(new Color(1f, 0.95f, 0.97f));

        var white = Get<WhiteBalance>(profile);
        white.temperature.Override(12f);                             // warmer
        white.tint.Override(8f);                                     // a touch magenta

        var split = Get<SplitToning>(profile);
        split.shadows.Override(new Color(0.42f, 0.30f, 0.70f));      // purple shadows
        split.highlights.Override(new Color(1f, 0.68f, 0.50f));      // orange highlights
        split.balance.Override(-10f);

        var vignette = Get<Vignette>(profile);
        vignette.intensity.Override(0.28f);
        vignette.smoothness.Override(0.45f);
        vignette.color.Override(new Color(0.12f, 0.04f, 0.16f));

        var grain = Get<FilmGrain>(profile);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.12f);

        var aberration = Get<ChromaticAberration>(profile);
        aberration.intensity.Override(0.08f);

        EditorUtility.SetDirty(profile);
        Undo.RecordObject(volume, "Miami Sunset volume");
        volume.sharedProfile = profile;
    }

    /// <summary>Get an override from the profile, adding it if it isn't there yet.</summary>
    private static T Get<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (!profile.TryGet(out T component))
        {
            component = profile.Add<T>(true);
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; // like Unity's own editor
            AssetDatabase.AddObjectToAsset(component, profile); // save it inside the profile asset
        }
        component.active = true;
        return component;
    }

    private static void EnableCameraPostProcessing()
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            Undo.RecordObject(data, "Miami Sunset camera");
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.allowHDR = true;
        }
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            urp.supportsHDR = true; // bloom needs HDR to glow properly
            EditorUtility.SetDirty(urp);
        }
    }

    // Shiny water reflects the pink sky.
    private static void TuneWater()
    {
        foreach (string guid in AssetDatabase.FindAssets("Water t:Material"))
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (mat == null || mat.name != "Water") continue;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.16f, 0.22f, 0.42f));
            EditorUtility.SetDirty(mat);
        }
    }
}
