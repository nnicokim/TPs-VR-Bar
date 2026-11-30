#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Personas realistas (Microsoft Rocketbox Avatar Library, MIT) para el bar:
// Tools > Bar VR > Configurar Personas Realistas
//  - Texturas a 1024: color (sRGB), normal (NormalMap), opacidad (alfa para pelo y pestañas).
//  - FBX: rig Humanoid desde el Biped de 3ds Max, sin animaciones.
//  - Materiales URP Lit propios (cuerpo, cabeza, opacidad con Alpha Clipping) remapeados en el FBX.
//  - Prefab con LODGroup usando los 4 niveles que trae cada avatar (hipoly, midpoly, lowpoly, ultralowpoly).
// Escribe un resumen (materiales, triángulos por nivel, avatar válido) en Logs/people_realistic.txt.
public static class RealisticPeopleSetup
{
    const string Root = "Assets/Models/PeopleRealistic";
    static readonly string[] Levels = { "hipoly", "midpoly", "lowpoly", "ultralowpoly" };
    // Altura de pantalla (0..1) a partir de la cual se usa cada nivel.
    static readonly float[] LodHeights = { 0.42f, 0.22f, 0.09f, 0.0f };

    [MenuItem("Tools/Bar VR/Configurar Personas Realistas")]
    public static void Run()
    {
        var log = new StringBuilder();
        // Restos de una corrida anterior interrumpida (instancias temporales en la escena).
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name.StartsWith("Persona_") && PrefabUtility.IsPartOfModelPrefab(go)) Object.DestroyImmediate(go);
        var dirs = Directory.GetDirectories(Root).Select(d => d.Replace('\\', '/'))
            .Where(d => File.Exists($"{d}/{Path.GetFileName(d)}.fbx")).OrderBy(d => d).ToList();

        try
        {
            AssetDatabase.StartAssetEditing();
            foreach (var d in dirs) ConfigureTextures(d);
        }
        finally { AssetDatabase.StopAssetEditing(); }

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!AssetDatabase.IsValidFolder($"{Root}/Prefabs")) AssetDatabase.CreateFolder(Root, "Prefabs");

        foreach (var d in dirs)
        {
            string name = Path.GetFileName(d);
            string fbx = $"{d}/{name}.fbx";
            if (!AssetDatabase.IsValidFolder($"{d}/Materials")) AssetDatabase.CreateFolder(d, "Materials");

            // 1) Rig Humanoid, sin animaciones; materiales desde la descripción (para poder remapear).
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            // Mesh LOD (Unity 6.2+): niveles de detalle generados al importar, dentro de la misma malla.
            // Estos FBX traen un solo nivel (hipoly), así que de lejos se dibujan versiones simplificadas.
            var lodProp = typeof(ModelImporter).GetProperty("generateMeshLods");
            if (lodProp != null && lodProp.CanWrite) lodProp.SetValue(mi, true);
            mi.SaveAndReimport();

            // 2) Un material URP por cada material del FBX, según su nombre.
            var embedded = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().Select(m => m.name)
                .Union(mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name))
                .Distinct().ToList();
            var texDir = $"{d}/Textures";
            Texture2D Tex(string part) => AssetDatabase.FindAssets("t:Texture2D", new[] { texDir })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => Path.GetFileNameWithoutExtension(p).ToLower().Contains(part))
                .Select(AssetDatabase.LoadAssetAtPath<Texture2D>).FirstOrDefault();
            log.AppendLine($"## {name}: materiales {string.Join(", ", embedded)}");
            foreach (var matName in embedded)
            {
                string n = matName.ToLower();
                bool opacity = n.Contains("opacity") || n.Contains("hair") || n.Contains("lash") || n.Contains("alpha");
                string part = opacity ? "opacity" : n.Contains("head") || n.Contains("face") ? "head" : "body";
                var path = $"{d}/Materials/{name}_{part}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
                mat.shader = shader;
                mat.SetTexture("_BaseMap", Tex(part == "opacity" ? "opacity" : part + "_color"));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Smoothness", part == "head" ? 0.35f : 0.2f);
                mat.SetFloat("_Metallic", 0f);
                var normal = part == "opacity" ? null : Tex(part + "_normal");
                if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); }
                else mat.DisableKeyword("_NORMALMAP");
                if (part == "opacity")
                {
                    mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", 0.45f); mat.EnableKeyword("_ALPHATEST_ON");
                    mat.SetFloat("_Cull", 0f); // pelo y pestañas de los dos lados
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), matName), mat);
                log.AppendLine($"   {matName} -> {part}");
            }
            mi.SaveAndReimport();

            var avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
            log.AppendLine($"   avatar humano válido: {avatar != null && avatar.isValid && avatar.isHuman}");

            // 3) Prefab con LODGroup.
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try {
            inst.name = "Persona_" + name;
            var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var lods = new System.Collections.Generic.List<LOD>();
            for (int i = 0; i < Levels.Length; i++)
            {
                string lv = Levels[i];
                var rs = smrs.Where(r => r.name.ToLower().Contains(lv) && (lv != "lowpoly" || !r.name.ToLower().Contains("ultralowpoly"))).Cast<Renderer>().ToArray();
                if (rs.Length == 0) continue;
                int tris = 0; string meshLods = "";
                foreach (SkinnedMeshRenderer r in rs)
                {
                    var mesh = r.sharedMesh; if (mesh == null) continue;
                    var lc = typeof(Mesh).GetProperty("lodCount");
                    int count = lc != null ? (int)lc.GetValue(mesh) : 1;
                    tris += mesh.triangles.Length / 3;
                    meshLods += $" Mesh LOD: {count} niveles";
                }
                log.AppendLine($"   {lv}: {rs.Length} mallas, {tris} triángulos{meshLods}");
                foreach (var r in rs) r.gameObject.SetActive(true);
                lods.Add(new LOD(LodHeights[i], rs));
            }
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                if (r is SkinnedMeshRenderer s) { s.updateWhenOffscreen = false; s.skinnedMotionVectors = false; }
            }
            if (lods.Count > 1) // con un solo nivel alcanza Mesh LOD (no se mezcla con LODGroup)
            {
                // El último nivel no desaparece nunca (siempre se ve alguien, aunque sea lejos).
                var last = lods[lods.Count - 1]; last.screenRelativeTransitionHeight = 0.005f; lods[lods.Count - 1] = last;
                var group = inst.GetComponent<LODGroup>();
                if (group == null) group = inst.AddComponent<LODGroup>();
                group.SetLODs(lods.ToArray());
                group.fadeMode = LODFadeMode.None;
                group.RecalculateBounds();
            }
            var anim = inst.GetComponent<Animator>();
            if (anim != null) anim.cullingMode = AnimatorCullingMode.CullCompletely;
            var b = new Bounds(inst.transform.position, Vector3.zero);
            foreach (var r in inst.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            log.AppendLine($"   altura: {b.size.y:F2} m");
            PrefabUtility.SaveAsPrefabAsset(inst, $"{Root}/Prefabs/Persona_{name}.prefab");
            } finally { Object.DestroyImmediate(inst); }
        }
        AssetDatabase.SaveAssets();
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), "Logs", "people_realistic.txt"), log.ToString());
        Debug.Log($"[RealisticPeopleSetup] {dirs.Count} personas listas en {Root}/Prefabs (detalle en Logs/people_realistic.txt)");
    }

    static void ConfigureTextures(string dir)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { $"{dir}/Textures" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            string n = Path.GetFileNameWithoutExtension(path).ToLower();
            ti.maxTextureSize = 1024;
            ti.mipmapEnabled = true;
            ti.textureCompression = TextureImporterCompression.Compressed;
            if (n.Contains("normal")) { ti.textureType = TextureImporterType.NormalMap; ti.sRGBTexture = false; }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = n.Contains("opacity") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.alphaIsTransparency = n.Contains("opacity");
            }
            ti.SaveAndReimport();
        }
    }
}
#endif
