using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools → Fire → Build Breakable Door
/// Ставить у дверний проріз кухні дощані двері (BreakableDoor), які виламують сокирою:
/// суцільні вертикальні дошки, дві суцільні поперечки зовні й лиштва навколо прорізу.
/// Дошки ріже вже BreakableDoor — у місці удару, під час гри. Лиштва не ламається.
/// Проріз знаходить сам — між стінами Wall_Front_L / Wall_Front_R і під Wall_Front_Top,
/// тож працює, навіть якщо кухню пересували. Повторний запуск перебудовує двері.
public static class DoorBuilder
{
    const int Planks = 6;
    const float Thickness = 0.05f, Gap = 0.006f;
    const float BattenH = 0.12f, BattenT = 0.03f;

    [MenuItem("Tools/Fire/Build Breakable Door")]
    static void Build()
    {
        var l = Find("Wall_Front_L");
        var r = Find("Wall_Front_R");
        var top = Find("Wall_Front_Top");
        if (!l || !r || !top)
        {
            EditorUtility.DisplayDialog("Door", "Не знайдено Wall_Front_L / Wall_Front_R / Wall_Front_Top кухні.", "OK");
            return;
        }
        var lb = l.GetComponent<Renderer>().bounds;
        var rb = r.GetComponent<Renderer>().bounds;
        var tb = top.GetComponent<Renderer>().bounds;

        // Уздовж якої осі йде стіна (X чи Z)
        bool alongX = Mathf.Abs(rb.center.x - lb.center.x) >= Mathf.Abs(rb.center.z - lb.center.z);
        float a0, a1;
        // Проріз — від внутрішнього краю однієї стіни до внутрішнього краю іншої
        if (alongX) { if (lb.center.x > rb.center.x) { a0 = rb.max.x; a1 = lb.min.x; } else { a0 = lb.max.x; a1 = rb.min.x; } }
        else { if (lb.center.z > rb.center.z) { a0 = rb.max.z; a1 = lb.min.z; } else { a0 = lb.max.z; a1 = rb.min.z; } }
        float width = a1 - a0;

        var floorGo = Find("Floor", "Room");
        float bottom = floorGo ? floorGo.GetComponent<Renderer>().bounds.max.y : lb.min.y;
        float topY = tb.min.y;
        float height = topY - bottom;
        if (width < 0.3f || height < 1f)
        {
            EditorUtility.DisplayDialog("Door", $"Дивний проріз: {width:0.00} × {height:0.00} м. Перевір стіни.", "OK");
            return;
        }
        float depth = alongX ? lb.center.z : lb.center.x;
        Vector3 center = alongX
            ? new Vector3((a0 + a1) / 2f, bottom + height / 2f, depth)
            : new Vector3(depth, bottom + height / 2f, (a0 + a1) / 2f);

        // Назовні — від центру кімнати до стіни
        Vector3 roomCenter = floorGo ? floorGo.GetComponent<Renderer>().bounds.center : center;
        Vector3 outward = alongX ? new Vector3(0f, 0f, Mathf.Sign(depth - roomCenter.z)) : new Vector3(Mathf.Sign(depth - roomCenter.x), 0f, 0f);
        Vector3 right = alongX ? Vector3.right : Vector3.forward;

        var parent = l.transform.parent;
        var old = parent.Find("BreakableDoor");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);

        var root = new GameObject("BreakableDoor").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build door");
        root.SetParent(parent, true);
        root.position = center;
        root.rotation = Quaternion.identity;
        root.localScale = Vector3.one;

        var woods = new[]
        {
            Mat("M_DoorWood", new Color(0.56f, 0.34f, 0.19f)),
            Mat("M_DoorWoodDark", new Color(0.47f, 0.28f, 0.15f)),
            Mat("M_DoorWoodLight", new Color(0.62f, 0.39f, 0.22f)),
        };
        var battenMat = Mat("M_DoorBatten", new Color(0.4f, 0.24f, 0.13f));
        var frameMat = Mat("M_DoorFrame", new Color(0.9f, 0.88f, 0.84f));
        var metal = Mat("M_DoorKnob", new Color(0.8f, 0.72f, 0.4f));

        float pw = width / Planks;
        int idx = 0;
        Vector3 Size(float w, float h, float t) => alongX ? new Vector3(w, h, t) : new Vector3(t, h, w);
        Vector3 Local(float x, float y, float o) => right * x + Vector3.up * y + outward * o;

        // Вертикальні дошки — суцільні, на всю висоту
        for (int p = 0; p < Planks; p++)
        {
            float x = -width / 2f + pw * (p + 0.5f);
            var go = Piece($"Chunk_Plank{p}", root, Local(x, 0f, 0f), Size(pw - Gap, height - Gap, Thickness), woods[p % woods.Length]);
            idx++;

            // Ручка — на крайній дошці, на висоті ~1 м
            if (p == Planks - 1)
                foreach (float side in new[] { 1f, -1f })
                {
                    var knob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    knob.name = "Knob";
                    Object.DestroyImmediate(knob.GetComponent<Collider>());
                    knob.transform.SetParent(go.transform, true);
                    knob.transform.position = root.position + Local(x - pw * 0.15f, -height / 2f + 1.0f, side * (Thickness / 2f + 0.03f));
                    var gs = go.transform.localScale;
                    knob.transform.localScale = new Vector3(0.07f / gs.x, 0.07f / gs.y, 0.07f / gs.z);
                    knob.GetComponent<Renderer>().sharedMaterial = metal;
                }
        }

        // Дві суцільні поперечки зовні — тримають дошки разом
        int bi = 0;
        foreach (float fy in new[] { 0.22f, 0.78f })
            Piece($"Chunk_Batten{bi++}", root, Local(0f, -height / 2f + height * fy, Thickness / 2f + BattenT / 2f),
                Size(width - Gap * 2f, BattenH, BattenT), battenMat);

        // Лиштва навколо прорізу (не ламається): закриває щілини між дверима і стіною
        float wallT = alongX ? lb.size.z : lb.size.x;
        float fw = 0.08f, ft = 0.03f, fo = wallT / 2f + ft / 2f; // на зовнішній поверхні стіни
        Piece("Frame_L", root, Local(-width / 2f - fw / 2f + 0.02f, 0.02f, fo), Size(fw, height + 0.04f, ft), frameMat);
        Piece("Frame_R", root, Local(width / 2f + fw / 2f - 0.02f, 0.02f, fo), Size(fw, height + 0.04f, ft), frameMat);
        Piece("Frame_T", root, Local(0f, height / 2f + fw / 2f - 0.02f, fo), Size(width + fw * 2f - 0.04f, fw, ft), frameMat);

        root.gameObject.AddComponent<BreakableDoor>();
        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log($"Двері {width:0.00}×{height:0.00} м поставлено в проріз ({idx} дощок + 2 поперечки).");
    }

    static GameObject Piece(string name, Transform parent, Vector3 localPos, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    static GameObject Find(string name, string parentName = null)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.name == name && (parentName == null || (t.parent && t.parent.name == parentName)) && t.GetComponent<Renderer>())
                return t.gameObject;
        return null;
    }

    static Material Mat(string name, Color color)
    {
        const string folder = "Assets/Data/Kitchen";
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Data", "Kitchen");
        string path = $"{folder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(m);
        return m;
    }
}
