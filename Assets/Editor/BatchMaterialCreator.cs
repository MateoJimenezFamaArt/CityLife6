// Put this file inside a folder called "Editor" (e.g. Assets/Editor/BatchMaterialCreator.cs).
// Editor scripts only run inside the Unity Editor and are never included in your game build.

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Select textures in the Project window → right-click → Create → Materials From Selected Textures.
/// Creates one material per texture, with the texture as its Base Color (Base Map / Albedo).
/// Works in URP, HDRP and the Built-in pipeline: it uses whatever shader your project uses by default.
///
/// For more control (prefix, output folder, shader, overwrite), use Tools → Batch Material Creator.
/// </summary>
public class BatchMaterialCreator : EditorWindow
{
    private const string MenuPath = "Assets/Create/Materials From Selected Textures";

    // Settings for the window (the quick menu uses the defaults)
    private string prefix = "M_";
    private DefaultAsset outputFolder;        // empty = next to each texture
    private Shader shader;                    // empty = the project's default shader
    private bool overwriteExisting = false;
    private Color tint = Color.white;

    // ---------- Quick right-click menu ----------

    [MenuItem(MenuPath, priority = 301)]
    private static void CreateFromMenu()
    {
        List<Material> created = CreateMaterials(GetSelectedTextures(), "M_", null, null, false, Color.white);
        ReportAndSelect(created);
    }

    // Greys out the menu item when no texture is selected.
    [MenuItem(MenuPath, validate = true)]
    private static bool ValidateMenu() => GetSelectedTextures().Count > 0;

    // ---------- Window with options ----------

    [MenuItem("Tools/Batch Material Creator")]
    private static void OpenWindow() => GetWindow<BatchMaterialCreator>("Batch Materials");

    private void OnSelectionChange() => Repaint(); // keep the texture count up to date

    private void OnGUI()
    {
        List<Texture2D> textures = GetSelectedTextures();

        EditorGUILayout.LabelField("Select textures in the Project window", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox($"{textures.Count} texture(s) selected", textures.Count > 0 ? MessageType.Info : MessageType.Warning);

        prefix = EditorGUILayout.TextField(new GUIContent("Name Prefix", "Material name = prefix + texture name"), prefix);
        outputFolder = (DefaultAsset)EditorGUILayout.ObjectField(
            new GUIContent("Output Folder", "Empty = save each material next to its texture"), outputFolder, typeof(DefaultAsset), false);
        shader = (Shader)EditorGUILayout.ObjectField(
            new GUIContent("Shader", "Empty = your project's default (URP Lit, HDRP Lit or Standard)"), shader, typeof(Shader), false);
        tint = EditorGUILayout.ColorField(new GUIContent("Base Color Tint", "Multiplied with the texture. White = no change"), tint);
        overwriteExisting = EditorGUILayout.Toggle(new GUIContent("Overwrite Existing", "Off = skip textures that already have a material"), overwriteExisting);

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(textures.Count == 0))
        {
            if (GUILayout.Button($"Create {textures.Count} Material(s)", GUILayout.Height(32)))
            {
                string folder = outputFolder != null ? AssetDatabase.GetAssetPath(outputFolder) : null;
                if (folder != null && !AssetDatabase.IsValidFolder(folder))
                {
                    EditorUtility.DisplayDialog("Batch Materials", "Output Folder must be a folder.", "OK");
                    return;
                }
                ReportAndSelect(CreateMaterials(textures, prefix, folder, shader, overwriteExisting, tint));
            }
        }
    }

    // ---------- The actual work ----------

    private static List<Texture2D> GetSelectedTextures()
    {
        var list = new List<Texture2D>();
        // DeepAssets: selecting a FOLDER also picks up every texture inside it.
        foreach (Object obj in Selection.GetFiltered(typeof(Texture2D), SelectionMode.Assets | SelectionMode.DeepAssets))
        {
            if (obj is Texture2D tex) list.Add(tex);
        }
        return list;
    }

    private static List<Material> CreateMaterials(List<Texture2D> textures, string prefix, string outputFolder,
                                                  Shader shader, bool overwrite, Color tint)
    {
        var created = new List<Material>();
        Shader useShader = shader != null ? shader : GetDefaultShader();
        if (useShader == null)
        {
            Debug.LogError("Batch Materials: couldn't find a shader to use. Pick one in Tools → Batch Material Creator.");
            return created;
        }

        try
        {
            AssetDatabase.StartAssetEditing(); // batch all the file writes: much faster for many textures
            for (int i = 0; i < textures.Count; i++)
            {
                Texture2D tex = textures[i];
                EditorUtility.DisplayProgressBar("Batch Materials", tex.name, (float)i / textures.Count);

                string texPath = AssetDatabase.GetAssetPath(tex);
                string folder = outputFolder ?? Path.GetDirectoryName(texPath).Replace('\\', '/');
                string matPath = $"{folder}/{prefix}{tex.name}.mat";

                if (!overwrite && AssetDatabase.LoadAssetAtPath<Material>(matPath) != null)
                {
                    Debug.Log($"Batch Materials: skipped '{tex.name}', {matPath} already exists.");
                    continue;
                }

                var material = new Material(useShader) { name = prefix + tex.name };

                // mainTexture is the shader's "main" texture: _BaseMap in URP, _BaseColorMap in HDRP,
                // _MainTex in Built-in. Setting it this way works in every pipeline.
                material.mainTexture = tex;
                SetBaseColor(material, tint);

                if (overwrite && AssetDatabase.LoadAssetAtPath<Material>(matPath) != null)
                    AssetDatabase.DeleteAsset(matPath);

                AssetDatabase.CreateAsset(material, matPath);
                created.Add(material);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
        }
        return created;
    }

    /// <summary>The shader new materials get in this project (URP Lit, HDRP Lit or Standard).</summary>
    private static Shader GetDefaultShader()
    {
        RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
        if (pipeline != null && pipeline.defaultMaterial != null) return pipeline.defaultMaterial.shader;
        return Shader.Find("Standard");
    }

    private static void SetBaseColor(Material material, Color color)
    {
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color); // URP / HDRP
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);         // Built-in
    }

    private static void ReportAndSelect(List<Material> created)
    {
        if (created.Count == 0) return;
        Selection.objects = created.ToArray();           // select the new materials
        EditorGUIUtility.PingObject(created[0]);         // flash the first one in the Project window
        Debug.Log($"Batch Materials: created {created.Count} material(s).");
    }
}
