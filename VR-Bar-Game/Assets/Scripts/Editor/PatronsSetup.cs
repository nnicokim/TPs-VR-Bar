#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using BarPersonas;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Agrega (o actualiza) el objeto "Clientes" en la escena abierta: prefabs de Low Poly People
// y las mallas de la jarra / el vaso que los clientes llevan en la mano (copiadas de Bar/Drinks).
public static class PatronsSetup
{
    [MenuItem("Tools/Bar VR/Agregar clientes a la escena")]
    public static void Run()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var bp = Object.FindFirstObjectByType<BarPatrons>(FindObjectsInactive.Include);
        if (bp == null)
        {
            var go = new GameObject("Clientes (Low Poly People)");
            Undo.RegisterCreatedObjectUndo(go, "Agregar clientes");
            bp = go.AddComponent<BarPatrons>();
        }
        Undo.RecordObject(bp, "Configurar clientes");

        // Personas realistas (Rocketbox) si están; si no, las Low Poly People.
        bool realistic = AssetDatabase.IsValidFolder("Assets/Models/PeopleRealistic/Prefabs");
        string prefabDir = realistic ? "Assets/Models/PeopleRealistic/Prefabs" : "Assets/Models/People/Prefabs";
        bp.regularPrefab = realistic ? "Persona_Male_Adult_03" : "Persona_fat-man-c";
        // Presupuesto: el bar ya dibuja ~500k triángulos; un casco medio (Quest 2) aguanta 750k–1M por cuadro.
        // 12 personas realistas (~8k c/u de cerca, menos de lejos con Mesh LOD) suman como mucho ~100k.
        bp.maxPatrons = realistic ? 12 : 16;
        bp.womanHeight = new Vector2(1.62f, 1.76f);
        bp.manHeight = new Vector2(1.72f, 1.90f);
        bp.prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { prefabDir })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(p => p)
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
            .Where(g => g != null)
            .ToArray();
        bp.palettes = realistic ? new Material[0] : AssetDatabase.FindAssets("t:Material", new[] { "Assets/Models/People/Materials" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(p => p)
            .Select(AssetDatabase.LoadAssetAtPath<Material>)
            .Where(m => m != null)
            .ToArray();
        bp.mugParts = Parts(FindDrink("Beer Mug"), out bp.mugReach, out bp.mugHeight);
        bp.glassParts = Parts(FindDrink("Beer Glass"), out bp.glassReach, out bp.glassHeight);

        EditorUtility.SetDirty(bp);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[PatronsSetup] Clientes listos: {bp.prefabs.Length} prefabs, {bp.palettes.Length} paletas, jarra {bp.mugParts.Length} partes, vaso {bp.glassParts.Length} partes. Escena guardada.");
    }

    static GameObject FindDrink(string name)
    {
        var drinks = GameObject.Find("Bar/Drinks");
        if (drinks == null) return null;
        foreach (Transform t in drinks.transform)
            if (t.name == name) return t.gameObject;
        return null;
    }

    // Partes de la bebida tal como está apoyada en la mesa (derecha), con el origen en el eje del vaso, a la altura
    // de la base, y el asa hacia +X (así la mano la agarra del asa). reach: del eje al punto donde se agarra el asa.
    static BarPatrons.PropPart[] Parts(GameObject root, out float reach, out float height)
    {
        reach = 0.06f; height = 0.16f;
        if (root == null) return new BarPatrons.PropPart[0];
        var filters = root.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null && f.GetComponent<MeshRenderer>() != null).ToArray();
        if (filters.Length == 0) return new BarPatrons.PropPart[0];

        var yaw = Quaternion.Inverse(Quaternion.Euler(0f, root.transform.eulerAngles.y, 0f));
        var pts = new List<Vector3>();
        foreach (var f in filters)
            foreach (var v in f.sharedMesh.vertices) pts.Add(yaw * f.transform.TransformPoint(v));
        float minY = pts.Min(p => p.y), maxY = pts.Max(p => p.y);
        height = maxY - minY;
        var flat = pts.Select(p => new Vector2(p.x, p.z)).ToList();
        Vector2 mean = new Vector2(flat.Average(p => p.x), flat.Average(p => p.y));
        Vector2 boxC = new Vector2((flat.Min(p => p.x) + flat.Max(p => p.x)) * 0.5f, (flat.Min(p => p.y) + flat.Max(p => p.y)) * 0.5f);
        Vector2 dir = boxC - mean;
        dir = dir.magnitude < 0.003f ? Vector2.right : dir.normalized;   // hacia el asa
        Vector2 perp = new Vector2(-dir.y, dir.x);
        float pMin = flat.Min(p => Vector2.Dot(p, dir)), pMax = flat.Max(p => Vector2.Dot(p, dir));
        float qMin = flat.Min(p => Vector2.Dot(p, perp)), qMax = flat.Max(p => Vector2.Dot(p, perp));
        float radius = (qMax - qMin) * 0.5f;
        Vector2 axis = dir * (pMin + radius) + perp * ((qMin + qMax) * 0.5f);
        float handle = pMax - (pMin + radius);
        reach = handle > radius + 0.012f ? (radius + handle) * 0.5f : radius + 0.01f; // mitad del asa (o el borde, sin asa)

        var basePoint = new Vector3(axis.x, minY, axis.y);
        var turn = Quaternion.Euler(0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, 0f); // lleva dir a +X
        return filters.Select(mf => new BarPatrons.PropPart
        {
            mesh = mf.sharedMesh,
            materials = mf.GetComponent<MeshRenderer>().sharedMaterials,
            position = turn * (yaw * mf.transform.position - basePoint),
            rotation = turn * yaw * mf.transform.rotation,
            scale = mf.transform.lossyScale,
        }).ToArray();
    }
}
#endif
