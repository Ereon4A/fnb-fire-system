using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Сусідні будинки й пивзавод — теж можуть загорітися (від іскор з даху, коли той довго горить).
///  • Tools → Fire → Make Selected Buildings Flammable — виділені будинки
///  • Tools → Fire → Make Selected Brewery Explosive — виділений завод: горить, а потім вибухає
public static class BuildingFire
{
    const float HouseEmberDelay = 40f;   // секунд від загоряння даху, перш ніж можуть зайнятися сусіди
    const float BreweryEmberDelay = 65f; // завод — фінал, коли вулиця вже догоряє

    [MenuItem("Tools/Fire/Make Selected Buildings Flammable")]
    static void Houses()
    {
        int n = 0;
        foreach (var go in Selection.gameObjects) if (Setup(go, HouseEmberDelay)) n++;
        Done($"Горючих будинків: {n}");
    }

    [MenuItem("Tools/Fire/Make Selected Brewery Explosive")]
    static void Brewery()
    {
        if (Selection.gameObjects.Length != 1) { EditorUtility.DisplayDialog("Brewery", "Виділи один об'єкт — корінь пивзаводу.", "OK"); return; }
        var go = Selection.activeGameObject;
        if (!Setup(go, BreweryEmberDelay)) return;
        var be = go.GetComponent<BreweryExplosion>();
        if (!be) be = Undo.AddComponent<BreweryExplosion>(go);
        be.flingParts = PickFlingParts(go.transform);
        if (be.flingParts.Length == 0)
            Debug.LogWarning("Завод — одна суцільна модель: злітати нічому, вибух буде без уламків. Можна вказати частини вручну в BreweryExplosion → Fling Parts.");
        else
            Debug.Log("Злетять у повітря: " + string.Join(", ", be.flingParts.Select(t => t.name)) + " (поправ у BreweryExplosion → Fling Parts, якщо треба)");
        Done("Пивзавод готовий до вибуху");
    }

    static bool Setup(GameObject go, float emberDelay)
    {
        var fm = AssetDatabase.LoadAssetAtPath<FireMaterial>("Assets/Data/Fire/FM_Wood.asset");
        if (!fm) { Debug.LogError("Немає Assets/Data/Fire/FM_Wood.asset"); return false; }
        if (!go.GetComponentInChildren<Renderer>()) return false;
        Undo.RegisterFullObjectHierarchyUndo(go, "Building Fire");

        // Статичне батчування не дає ні трусити чани, ні відкидати уламки, ні змінювати колір при обвуглюванні
        foreach (var t in go.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);

        // Вогонь і вода "бачать" будинок через колайдери
        if (go.GetComponentsInChildren<Collider>().Length == 0)
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh) Undo.AddComponent<MeshCollider>(mf.gameObject).sharedMesh = mf.sharedMesh;

        // Read/Write — полум'я сідає на поверхню моделі, і колайдери гарантовано збираються в білді
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            if (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mf.sharedMesh)) is ModelImporter mi && !mi.isReadable)
            { mi.isReadable = true; mi.SaveAndReimport(); }
        }

        var f = go.GetComponent<Flammable>();
        if (!f) f = Undo.AddComponent<Flammable>(go);
        f.material = fm;
        if (!go.GetComponent<FlammableVisuals>()) Undo.AddComponent<FlammableVisuals>(go);
        var op = go.GetComponent<OutdoorProp>();
        if (!op) op = Undo.AddComponent<OutdoorProp>(go);
        op.emberDelay = emberDelay;
        return true;
    }

    /// Що злітає: частини у верхній половині заводу (чани, вивіска), крім найбільшої — корпусу
    static Transform[] PickFlingParts(Transform root)
    {
        var rs = root.GetComponentsInChildren<Renderer>().Where(r => r.transform != root).ToList();
        if (rs.Count < 2) return new Transform[0];
        Bounds all = rs[0].bounds;
        foreach (var r in rs) all.Encapsulate(r.bounds);
        var body = rs.OrderByDescending(r => r.bounds.size.x * r.bounds.size.y * r.bounds.size.z).First();
        float cut = all.center.y;

        var picked = new List<Transform>();
        foreach (var r in rs.OrderByDescending(r => r.bounds.center.y))
        {
            if (r == body || r.bounds.center.y < cut) continue;
            // Беремо найвищого предка під коренем, щоб чан летів разом зі своїми трубами/ногами
            var t = r.transform;
            while (t.parent && t.parent != root && !t.parent.GetComponent<Renderer>() && t.parent != body.transform) t = t.parent;
            if (t == body.transform || body.transform.IsChildOf(t)) continue;
            if (picked.Any(p => t.IsChildOf(p) || p.IsChildOf(t))) continue;
            picked.Add(t);
            if (picked.Count >= 8) break;
        }
        return picked.ToArray();
    }

    static void Done(string msg)
    {
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log(msg);
    }
}
