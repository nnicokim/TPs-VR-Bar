// Configura los modelos "Low Poly People" (David Jalbert, CC BY 4.0) para el bar VR.
// Menu: Tools > Bar VR > Configurar Personas Low Poly
// - Texturas de paleta: filtro Point, sin mipmaps, sin compresion (64x64).
// - 9 materiales URP Simple Lit (uno por paleta), con GPU Instancing.
// - FBX: rig Humanoid (si el avatar sale invalido, queda Generic), sin animaciones,
//   material "palette" remapeado a Palette1.
// - Prefabs (variantes) en Prefabs/, cada uno con una paleta distinta para variar colores.
#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class PeopleSetup
{
    const string Root = "Assets/Models/People";
    const string TexDir = Root + "/Textures";
    const string MatDir = Root + "/Materials";
    const string PrefabDir = Root + "/Prefabs";
    static readonly string[] BodyDirs = { "Fat", "Normal", "Strong" };

    [MenuItem("Tools/Bar VR/Configurar Personas Low Poly")]
    public static void Run()
    {
        try
        {
            AssetDatabase.StartAssetEditing();
            ConfigureTextures();
        }
        finally { AssetDatabase.StopAssetEditing(); }
        AssetDatabase.Refresh();

        var mats = CreateMaterials();
        int human = 0, generic = 0;
        var models = BodyDirs
            .SelectMany(d => AssetDatabase.FindAssets("t:Model", new[] { Root + "/" + d }))
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".fbx"))
            .OrderBy(p => p)
            .ToList();

        foreach (var path in models)
        {
            if (ConfigureModel(path, mats[0])) human++; else generic++;
        }

        if (!AssetDatabase.IsValidFolder(PrefabDir))
            AssetDatabase.CreateFolder(Root, "Prefabs");

        for (int i = 0; i < models.Count; i++)
            CreatePrefab(models[i], mats[i % mats.Length]);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[PeopleSetup] Listo: {models.Count} modelos ({human} Humanoid, {generic} Generic), " +
                  $"{mats.Length} materiales, prefabs en {PrefabDir}");
    }

    static void ConfigureTextures()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default;
            ti.filterMode = FilterMode.Point;      // colores planos sin mezclar
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 64;
            ti.sRGBTexture = true;
            ti.SaveAndReimport();
        }
    }

    static Material[] CreateMaterials()
    {
        var shader = Shader.Find("Universal Render Pipeline/Simple Lit")
                     ?? Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Standard");
        var texPaths = AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(p => int.Parse(new string(Path.GetFileNameWithoutExtension(p).Where(char.IsDigit).ToArray())))
            .ToList();

        return texPaths.Select(tp =>
        {
            var n = Path.GetFileNameWithoutExtension(tp); // palette1
            var matPath = $"{MatDir}/People_{char.ToUpper(n[0])}{n.Substring(1)}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.shader = shader;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
            mat.DisableKeyword("_SPECULAR_COLOR");
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }).ToArray();
    }

    // Devuelve true si quedo como Humanoid
    static bool ConfigureModel(string path, Material defaultMat)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.globalScale = 1f;
        mi.importAnimation = false;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importBlendShapes = false;
        mi.isReadable = false;
        mi.meshCompression = ModelImporterMeshCompression.Medium;
        mi.optimizeGameObjects = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "palette"), defaultMat);
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.SaveAndReimport();

        var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
        if (avatar != null && avatar.isValid && avatar.isHuman) return true;

        Debug.LogWarning($"[PeopleSetup] {Path.GetFileName(path)}: avatar Humanoid invalido, se usa Generic.");
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.SaveAndReimport();
        return false;
    }

    static void CreatePrefab(string modelPath, Material mat)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        var name = "Persona_" + Path.GetFileNameWithoutExtension(modelPath);
        var prefabPath = $"{PrefabDir}/{name}.prefab";

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = name;
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
            r.sharedMaterial = mat;
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.updateWhenOffscreen = false;
            smr.skinnedMotionVectors = false;
        }
        var anim = inst.GetComponent<Animator>();
        if (anim != null) anim.cullingMode = AnimatorCullingMode.CullCompletely;

        PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
        Object.DestroyImmediate(inst);
    }
}
#endif
