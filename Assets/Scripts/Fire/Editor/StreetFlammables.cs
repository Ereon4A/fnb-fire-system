using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools → Fire → Make Street Props Flammable
/// Робить вуличні коробки, лавки, піддони, клумби й дерева горючими (підпал — F, як і в будинку),
/// а урни, автомати, сміттєві баки — "металевими": не горять, але кіптявіють від сусіднього вогню.
/// Виділив об'єкти — обробляє виділене; нічого не виділено — шукає за назвою серед вуличних об'єктів.
/// Повторний запуск безпечний.
public static class StreetFlammables
{
    // префікс назви → матеріал, рухома (Rigidbody), маса
    static readonly (string prefix, string fm, bool dynamic, float mass)[] Rules =
    {
        ("Cardboard", "FM_Cloth", true, 2f),   // картон: спалахує швидко і згорає швидко
        ("Box",       "FM_Wood",  true, 6f),   // дерев'яний ящик
        ("Pallet",    "FM_Wood",  false, 0f),
        ("Bench",     "FM_Wood",  false, 0f),
        ("Garden_bed","FM_Wood",  false, 0f),
        ("Tree",      "FM_Wood",  false, 0f),
        // Метал: не горить, але від жару сусіднього вогню кіптявіє (FlammableVisuals темнить за піковою температурою)
        ("Trash_can", "FM_Metal", false, 0f),
        ("Vending",   "FM_Metal", false, 0f),
        ("Garbage",   "FM_Metal", false, 0f),
        ("Newspaper", "FM_Metal", false, 0f),
        ("Barrel",    "FM_Metal", false, 0f),
        ("Parking",   "FM_Metal", false, 0f),
    };

    [MenuItem("Tools/Fire/Make Street Props Flammable")]
    static void Run()
    {
        var targets = new List<GameObject>();
        if (Selection.gameObjects.Length > 0) targets.AddRange(Selection.gameObjects);
        else
        {
            var scene = EditorSceneManager.GetActiveScene();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "Kitchen") continue; // кухня вже налаштована KitchenBuilder-ом
                targets.Add(root);
                if (root.name == "Street") foreach (Transform c in root.transform) targets.Add(c.gameObject);
            }
        }

        int n = 0;
        var meshPaths = new HashSet<string>();
        foreach (var go in targets)
        {
            var rule = Match(go.name);
            if (rule.fm == null) continue;
            var fm = AssetDatabase.LoadAssetAtPath<FireMaterial>($"Assets/Data/Fire/{rule.fm}.asset");
            if (!fm) { Debug.LogError($"Немає Assets/Data/Fire/{rule.fm}.asset"); return; }
            Undo.RegisterFullObjectHierarchyUndo(go, "Street Flammables");

            // Статичні об'єкти не рухаються й погано дружать зі зміною кольору при обвуглюванні
            foreach (var t in go.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);

            EnsureCollider(go);
            var rb = go.GetComponent<Rigidbody>();
            if (rule.dynamic)
            {
                if (!rb) rb = Undo.AddComponent<Rigidbody>(go);
                rb.isKinematic = false;
                rb.mass = rule.mass;
            }

            var f = go.GetComponent<Flammable>();
            if (!f) f = Undo.AddComponent<Flammable>(go); // не "??": у редакторі відсутній компонент — це "фальшивий null"
            f.material = fm;
            if (!go.GetComponent<FlammableVisuals>()) Undo.AddComponent<FlammableVisuals>(go);
            if (!go.GetComponent<OutdoorProp>()) Undo.AddComponent<OutdoorProp>(go);

            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh) meshPaths.Add(AssetDatabase.GetAssetPath(mf.sharedMesh));
            n++;
        }

        // Read/Write — щоб полум'я сідало на поверхню моделі, а не "коробкою"
        foreach (var path in meshPaths)
            if (AssetImporter.GetAtPath(path) is ModelImporter mi && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"Горючих вуличних об'єктів: {n}. Підпал — F (дивлячись на об'єкт).");
    }

    static (string prefix, string fm, bool dynamic, float mass) Match(string name)
    {
        foreach (var r in Rules) if (name.StartsWith(r.prefix)) return r;
        return default;
    }

    /// Вогонь і вода "бачать" об'єкт через колайдери. Нема колайдера, або він закриває лише
    /// частину моделі (у дерева — лише стовбур) — додаємо коробку на всю модель
    static void EnsureCollider(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds rb = rs[0].bounds;
        foreach (var r in rs) rb.Encapsulate(r.bounds);

        var cols = go.GetComponentsInChildren<Collider>();
        if (cols.Length > 0)
        {
            Bounds cb = cols[0].bounds;
            foreach (var c in cols) cb.Encapsulate(c.bounds);
            if (cb.size.y >= rb.size.y * 0.6f) return; // і так покриває модель
        }

        var t = go.transform;
        var box = Undo.AddComponent<BoxCollider>(go);
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? rb.min.x : rb.max.x, (i & 2) == 0 ? rb.min.y : rb.max.y, (i & 4) == 0 ? rb.min.z : rb.max.z);
            var p = t.InverseTransformPoint(corner);
            min = Vector3.Min(min, p); max = Vector3.Max(max, p);
        }
        box.center = (min + max) / 2f;
        box.size = max - min;
    }
}
