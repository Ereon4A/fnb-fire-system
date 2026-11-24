using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Tools → Fire → Dress House (Roof + Windows)
/// Робить з цегляної коробки будиночок: двоскатний дах зі звисами і вікна на зовнішніх стінах.
/// Кухню, стіни, колайдери й логіку не чіпає — лише декор зовні (група Room/HouseDress).
/// Повторний запуск перебудовує декор наново.
public static class HouseDresser
{
    const float Overhang = 0.35f;      // звис даху за стіни
    const float Pitch = 30f;           // нахил схилів, градуси
    const float RoofThick = 0.1f;
    const float Cladding = 0.03f;      // товщина цегляного облицювання (BrickCladding)
    const int RoofSegments = 3;        // секцій на схил

    [MenuItem("Tools/Fire/Dress House (Roof + Windows)")]
    static void Run()
    {
        var walls = new List<Renderer>();
        Transform room = null;
        foreach (var r in Object.FindObjectsByType<Renderer>())
            if (r.name.StartsWith("Wall_") && r.transform.parent && r.transform.parent.name == "Room")
            { walls.Add(r); room = r.transform.parent; }
        if (walls.Count == 0) { EditorUtility.DisplayDialog("House", "Не знайшов стіни Wall_* у Kitchen/Room.", "OK"); return; }

        var old = room.Find("HouseDress");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);
        var root = new GameObject("HouseDress").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Dress House");
        root.SetParent(room, false);

        bool clad = room.Find("BrickCladding");
        float pad = clad ? Cladding : 0f;
        Bounds house = walls[0].bounds;
        foreach (var w in walls) house.Encapsulate(w.bounds);
        house.Expand(new Vector3(pad * 2f, 0f, pad * 2f));
        float top = house.max.y;
        var flat = room.Find("Roof");
        if (flat && flat.TryGetComponent(out Renderer fr)) top = Mathf.Max(top, fr.bounds.max.y);

        var roofMat = Mat("M_RoofTiles", new Color(0.78f, 0.36f, 0.22f), 0.1f);
        var gableMat = Mat("M_Gable", new Color(0.93f, 0.87f, 0.75f), 0.05f);
        var frameMat = Mat("M_WindowFrame", new Color(0.96f, 0.96f, 0.94f), 0.2f);
        var glassMat = Mat("M_WindowGlass", new Color(0.55f, 0.76f, 0.92f), 0.85f);

        BuildRoof(root, house, top, roofMat, gableMat);

        int windows = 0;
        Vector3 c = house.center;
        foreach (var w in walls)
        {
            if (w.name == "Wall_Front_Top") continue;
            var b = w.bounds;
            bool alongX = b.size.z < b.size.x;
            Vector3 n = alongX ? new Vector3(0, 0, Mathf.Sign(b.center.z - c.z)) : new Vector3(Mathf.Sign(b.center.x - c.x), 0, 0);
            Vector3 u = alongX ? Vector3.right : Vector3.forward;
            float plane = (alongX ? (n.z > 0 ? b.max.z : b.min.z) : (n.x > 0 ? b.max.x : b.min.x)) + (alongX ? n.z : n.x) * pad;
            float a0 = alongX ? b.min.x : b.min.z, a1 = alongX ? b.max.x : b.max.z;
            float len = a1 - a0;
            if (len < 1.6f) continue;
            int count = len >= 4.5f ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                float a = a0 + len * (i + 0.5f) / count;
                Vector3 p = (alongX ? new Vector3(a, 0, plane) : new Vector3(plane, 0, a)) + Vector3.up * (b.min.y + 1.55f);
                BuildWindow(root, p, n, u, frameMat, glassMat, $"Window_{w.name}_{i}");
                windows++;
            }
        }

        EditorSceneManager.MarkSceneDirty(room.gameObject.scene);
        Debug.Log($"Будиночок: дах + {windows} вікон.");
    }

    // ---------- Дах ----------

    static void BuildRoof(Transform root, Bounds house, float top, Material roofMat, Material gableMat)
    {
        bool ridgeX = house.size.x >= house.size.z; // гребінь уздовж довшої сторони
        float length = (ridgeX ? house.size.x : house.size.z) + Overhang * 2f;
        float halfWall = (ridgeX ? house.size.z : house.size.x) * 0.5f;
        float tan = Mathf.Tan(Pitch * Mathf.Deg2Rad);
        float rise = halfWall * tan;                 // від верху стіни до гребеня
        float halfSpan = halfWall + Overhang;
        float eaveDrop = Overhang * tan;             // звис опускається нижче верху стіни, як у справжніх будинків
        float slope = halfSpan / Mathf.Cos(Pitch * Mathf.Deg2Rad);

        var parent = new GameObject("RoofGable").transform;
        parent.SetParent(root, false);
        Vector3 cTop = new Vector3(house.center.x, top, house.center.z);

        // Дах — з кількох секцій уздовж гребеня. Кожна секція = обидва скати на цій ділянці і горить як одне ціле:
        // загасив зі свого боку будинку — загасив секцію, оббігати будинок не треба.
        // А частинами — щоб дах займався й прогорав поступово, а не одним шматком
        Vector3 across = ridgeX ? Vector3.forward : Vector3.right;
        Vector3 ridgeAxis = ridgeX ? Vector3.right : Vector3.forward;
        float segLen = length / RoofSegments;
        for (int i = 0; i < RoofSegments; i++)
        {
            float off = (i + 0.5f) * segLen - length * 0.5f;
            var section = new GameObject($"RoofSection{i}").transform;
            section.SetParent(parent, false);
            section.position = cTop + Vector3.up * rise + ridgeAxis * off;

            for (int side = -1; side <= 1; side += 2)
            {
                // Центр схилу — посередині між звисом і гребенем; нижня площина лежить точно на лінії схилу
                Vector3 mid = cTop + across * side * (halfSpan * 0.5f) + Vector3.up * ((rise - eaveDrop) * 0.5f);
                Quaternion rot = ridgeX
                    ? Quaternion.Euler(side * Pitch, 0f, 0f)
                    : Quaternion.Euler(0f, 0f, -side * Pitch);
                Vector3 normal = rot * Vector3.up;
                var panel = Cube(section, side < 0 ? "SlopeA" : "SlopeB", roofMat, true); // по даху можна ходити
                panel.transform.SetPositionAndRotation(mid + ridgeAxis * off + normal * RoofThick * 0.5f, rot);
                panel.transform.localScale = ridgeX ? new Vector3(segLen, RoofThick, slope) : new Vector3(slope, RoofThick, segLen);
                GameObjectUtility.SetStaticEditorFlags(panel, 0); // обвуглення міняє колір — статичне батчування заважає
                // Полум'я — на поверхні кожного скату, посередині: дах горить площею, а не "ірокезом" на гребені.
                // Масштаб якоря = розмір зони вогню
                var anchor = new GameObject("FireAnchor").transform;
                anchor.SetParent(section, false);
                anchor.position = panel.transform.position + normal * RoofThick * 0.5f;
                anchor.localScale = ridgeX ? new Vector3(segLen * 0.8f, 0.4f, halfSpan * 0.6f) : new Vector3(halfSpan * 0.6f, 0.4f, segLen * 0.8f);
            }
            MakeFlammable(section.gameObject);
        }

        // Коник на гребені — закриває стик двох схилів
        var ridge = Cube(parent, "Ridge", roofMat, true);
        ridge.transform.position = cTop + Vector3.up * (rise + RoofThick * 0.9f);
        ridge.transform.localScale = ridgeX ? new Vector3(length, 0.12f, 0.16f) : new Vector3(0.16f, 0.12f, length);

        // Фронтони — трикутники стіни під дахом з обох торців
        for (int end = -1; end <= 1; end += 2)
        {
            float along = (ridgeX ? house.extents.x : house.extents.z) * end;
            var go = new GameObject("Gable" + (end < 0 ? "A" : "B"));
            go.transform.SetParent(parent, false);
            go.transform.position = cTop + (ridgeX ? Vector3.right : Vector3.forward) * along;
            Vector3 a = (ridgeX ? Vector3.forward : Vector3.right) * -halfWall;
            Vector3 b = -a;
            Vector3 t = Vector3.up * rise;
            var mesh = MeshAsset($"Gable{(end < 0 ? "A" : "B")}.asset");
            // Двосторонній трикутник: видно і ззовні, і якщо хтось зазирне під звис
            mesh.vertices = new[] { a, b, t, a, b, t };
            mesh.triangles = new[] { 0, 2, 1, 3, 4, 5 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = gableMat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
    }

    /// Дерев'яна секція даху: горить, гасне, обвуглюється. Займається від жару пожежі під нею (EmberSpotter)
    static void MakeFlammable(GameObject section)
    {
        var fm = AssetDatabase.LoadAssetAtPath<FireMaterial>("Assets/Data/Fire/FM_Wood.asset");
        if (!fm) return;
        section.AddComponent<Flammable>().material = fm;
        section.AddComponent<FlammableVisuals>();
    }

    // ---------- Вікна ----------

    static void BuildWindow(Transform root, Vector3 center, Vector3 n, Vector3 u, Material frame, Material glass, string name)
    {
        var w = new GameObject(name).transform;
        w.SetParent(root, false);
        w.SetPositionAndRotation(center, Quaternion.LookRotation(n));
        // Локально: X — уздовж стіни, Y — угору, Z — назовні
        const float W = 0.9f, H = 1.0f, bar = 0.07f, depth = 0.06f;
        Part(w, "Glass", glass, new Vector3(0, 0, 0.015f), new Vector3(W, H, 0.03f));
        Part(w, "FrameL", frame, new Vector3(-W / 2f, 0, depth / 2f), new Vector3(bar, H + bar, depth));
        Part(w, "FrameR", frame, new Vector3(W / 2f, 0, depth / 2f), new Vector3(bar, H + bar, depth));
        Part(w, "FrameT", frame, new Vector3(0, H / 2f, depth / 2f), new Vector3(W + bar, bar, depth));
        Part(w, "FrameB", frame, new Vector3(0, -H / 2f, depth / 2f), new Vector3(W + bar, bar, depth));
        Part(w, "MullionV", frame, new Vector3(0, 0, depth / 2f), new Vector3(bar * 0.6f, H, depth * 0.8f));
        Part(w, "MullionH", frame, new Vector3(0, 0.08f, depth / 2f), new Vector3(W, bar * 0.6f, depth * 0.8f));
        Part(w, "Sill", frame, new Vector3(0, -H / 2f - bar * 0.7f, 0.07f), new Vector3(W + 0.2f, 0.06f, 0.14f));
    }

    static void Part(Transform parent, string name, Material m, Vector3 localPos, Vector3 size)
    {
        var go = Cube(parent, name, m);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = size;
    }

    static GameObject Cube(Transform parent, string name, Material m, bool solid = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>()); // дрібний декор (вікна) — без колайдера
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        return go;
    }

    // ---------- Асети ----------

    const string Folder = "Assets/Data/House";

    static Material Mat(string name, Color color, float smooth)
    {
        EnsureFolder();
        string path = $"{Folder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// Меш-асет перезаписується на місці, а не видаляється й створюється наново:
    /// інакше рендер (GPU Resident Drawer) ще тримає посилання на видалений меш і сипле помилки "invalid Mesh ID"
    static Mesh MeshAsset(string file)
    {
        EnsureFolder();
        string path = $"{Folder}/{file}";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh) { mesh.Clear(); return mesh; }
        mesh = new Mesh { name = System.IO.Path.GetFileNameWithoutExtension(file) };
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Data", "House");
    }
}
