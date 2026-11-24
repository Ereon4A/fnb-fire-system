using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Tools → Fire → Clad House With Bricks
/// Обкладає зовнішні боки стін будинку плитками Brick_wall з паку HEXXX.
/// Самі стіни не чіпає: зсередини лишається штукатурка кухні, колайдери й логіка дверей — ті самі.
/// Можна запускати повторно — старе облицювання видаляється і будується наново.
public static class BrickCladding
{
    const float Thickness = 0.03f; // товщина облицювання, м

    [MenuItem("Tools/Fire/Clad House With Bricks")]
    static void Run()
    {
        var prefab = FindPrefab("Brick_wall");
        if (!prefab) { EditorUtility.DisplayDialog("Bricks", "Не знайшов префаб Brick_wall.", "OK"); return; }

        var walls = new List<Renderer>();
        Transform room = null;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.name.StartsWith("Wall_") && r.transform.parent && r.transform.parent.name == "Room")
            { walls.Add(r); room = r.transform.parent; }
        if (walls.Count == 0) { EditorUtility.DisplayDialog("Bricks", "Не знайшов стіни Wall_* у Kitchen/Room.", "OK"); return; }

        var old = room.Find("BrickCladding");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);
        var root = new GameObject("BrickCladding").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Clad House");
        root.SetParent(room, false);

        // Габарити будинку: щоб облицювання закрило кути
        Bounds house = walls[0].bounds;
        foreach (var w in walls) house.Encapsulate(w.bounds);
        Vector3 center = house.center;

        // Розміри плитки (без повороту)
        var probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        probe.transform.localScale = Vector3.one;
        Bounds pb = Combined(probe);
        Vector3 size = pb.size, offset = pb.center;
        Object.DestroyImmediate(probe);
        bool thinZ = size.z <= size.x;
        float pw = thinZ ? size.x : size.z, ph = size.y, pt = thinZ ? size.z : size.x;

        int count = 0;
        float frontPlane = float.NaN; Vector3 frontN = Vector3.zero;
        foreach (var w in walls)
        {
            var b = w.bounds;
            bool alongX = b.size.z < b.size.x; // стіна тягнеться вздовж X, нормаль — по Z
            Vector3 n = alongX ? new Vector3(0, 0, Mathf.Sign(b.center.z - center.z)) : new Vector3(Mathf.Sign(b.center.x - center.x), 0, 0);
            Vector3 u = alongX ? Vector3.right : Vector3.forward;
            float plane = alongX ? (n.z > 0 ? b.max.z : b.min.z) : (n.x > 0 ? b.max.x : b.min.x);
            float a0 = alongX ? b.min.x : b.min.z, a1 = alongX ? b.max.x : b.max.z;
            float h0 = Ground(b.min.y), h1 = b.max.y;
            // Кінець стіни біля кута будинку — подовжуємо, щоб закрити ріг
            float hMin = alongX ? house.min.x : house.min.z, hMax = alongX ? house.max.x : house.max.z;
            if (a0 - hMin < 0.25f) a0 = hMin - Thickness;
            if (hMax - a1 < 0.25f) a1 = hMax + Thickness;
            if (w.name.StartsWith("Wall_Front")) { frontPlane = plane; frontN = n; }

            float W = a1 - a0, H = h1 - h0;
            int nw = Mathf.Max(1, Mathf.RoundToInt(W / pw)), nh = Mathf.Max(1, Mathf.RoundToInt(H / ph));
            float tw = W / nw, th = H / nh;
            Quaternion rot = Quaternion.LookRotation(n) * (thinZ ? Quaternion.identity : Quaternion.Euler(0, -90, 0));
            Vector3 scale = thinZ ? new Vector3(tw / pw, th / ph, Thickness / pt) : new Vector3(Thickness / pt, th / ph, tw / pw);

            for (int i = 0; i < nw; i++)
                for (int j = 0; j < nh; j++)
                {
                    float a = a0 + (i + 0.5f) * tw;
                    Vector3 c = (alongX ? new Vector3(a, 0, 0) : new Vector3(0, 0, a))
                              + Vector3.up * (h0 + (j + 0.5f) * th)
                              + (alongX ? new Vector3(0, 0, plane) : new Vector3(plane, 0, 0))
                              + n * (Thickness * 0.5f + 0.001f);
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                    go.name = $"Brick_{w.name}_{i}_{j}";
                    go.transform.rotation = rot;
                    go.transform.localScale = scale;
                    go.transform.position = c - rot * Vector3.Scale(scale, offset);
                    foreach (var col in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
                    foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off; // тінь і так дає стіна
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                    count++;
                }
        }

        // Зовнішня рамка дверей — на поверхню цегли, а не всередину неї
        if (!float.IsNaN(frontPlane))
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("Frame_") || !t.name.EndsWith("_Out") || !t.TryGetComponent(out Renderer fr)) continue;
                var fb = fr.bounds;
                float inner = frontN.z != 0 ? (frontN.z > 0 ? fb.min.z : -fb.max.z) : (frontN.x > 0 ? fb.min.x : -fb.max.x);
                float target = (frontN.z != 0 ? frontN.z : frontN.x) * frontPlane + Thickness;
                Undo.RecordObject(t, "Clad House");
                t.position += frontN * (target - inner);
            }

        EditorSceneManager.MarkSceneDirty(room.gameObject.scene);
        Debug.Log($"Цегляне облицювання: {count} плиток.");
    }

    static float Ground(float y) => Mathf.Max(0f, y); // не опускати цеглу під землю

    static GameObject FindPrefab(string name)
    {
        foreach (var g in AssetDatabase.FindAssets(name + " t:Prefab"))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (System.IO.Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<GameObject>(p);
        }
        return null;
    }

    static Bounds Combined(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
