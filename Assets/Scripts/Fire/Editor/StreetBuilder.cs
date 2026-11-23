using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Tools → Fire → Build Street Scenario
/// Вулиця перед кухнею: тротуар, дорога з розміткою, газон, пожежна машина й дерева з Firefighter Pack,
/// гідрант (з примітивів, як у трейлері) і рукав шланга від гідранта до гравця.
/// Плиту на кухні вмикає (StoveBurner) — сковорідка з олією спалахне сама.
/// Гравець стартує біля машини. Повторний запуск перебудовує вулицю (кухню не чіпає).
public static class StreetBuilder
{
    const string MatFolder = "Assets/Data/Street";
    const float FrontZ = -2.5f;          // зовнішня грань передньої стіни кухні
    const float SidewalkW = 2.2f, RoadW = 7f, Curb = 0.1f;

    [MenuItem("Tools/Fire/Build Street Scenario")]
    static void Build()
    {
        var player = Object.FindAnyObjectByType<SimpleFPSController>();
        if (!player) { EditorUtility.DisplayDialog("Street", "Не знайдено гравця.", "OK"); return; }

        var old = GameObject.Find("Street");
        if (old) Undo.DestroyObjectImmediate(old);
        var root = new GameObject("Street").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Street");

        float sw0 = FrontZ - 0.1f, sw1 = sw0 - SidewalkW;      // ближній тротуар
        float r0 = sw1, r1 = r0 - RoadW;                         // дорога
        float far0 = r1, far1 = far0 - SidewalkW;                // дальній тротуар

        var grass = Mat("M_Grass", new Color(0.42f, 0.62f, 0.3f));
        var walk = Mat("M_Sidewalk", new Color(0.7f, 0.7f, 0.68f));
        var asphalt = Mat("M_Asphalt", new Color(0.22f, 0.22f, 0.24f));
        var paint = Mat("M_RoadPaint", new Color(0.95f, 0.92f, 0.8f));

        // Газон — під усім, кухня стоїть зверху
        Box("Grass", root, new Vector3(0, -0.02f, -4f), new Vector3(70f, 0.02f, 50f), grass, true);
        Box("Sidewalk_Near", root, new Vector3(0, Curb / 2f, (sw0 + sw1) / 2f), new Vector3(40f, Curb, SidewalkW), walk, true);
        Box("Road", root, new Vector3(0, 0.002f, (r0 + r1) / 2f), new Vector3(40f, 0.02f, RoadW), asphalt, true);
        Box("Sidewalk_Far", root, new Vector3(0, Curb / 2f, (far0 + far1) / 2f), new Vector3(40f, Curb, SidewalkW), walk, true);
        float mid = (r0 + r1) / 2f;
        for (float x = -18f; x <= 18f; x += 3.5f)
            Box("Dash", root, new Vector3(x, 0.014f, mid), new Vector3(1.6f, 0.005f, 0.14f), paint, false);
        // Доріжка від дверей до тротуару
        Box("Doorstep", root, new Vector3(1.8f, Curb / 2f, FrontZ - 0.05f), new Vector3(1.4f, Curb, 0.12f), walk, true);

        // Пожежна машина — припаркована біля бордюру
        var truck = Spawn("FireTruck1", root);
        if (truck)
        {
            var b = GetBounds(truck);
            if (b.size.z > b.size.x) { truck.transform.rotation = Quaternion.Euler(0, 90, 0); b = GetBounds(truck); }
            float len = b.size.x;
            if (len < 5f || len > 12f) { truck.transform.localScale *= 8f / len; }
            b = GetBounds(truck);
            Place(truck, new Vector3(-3.2f, 0.01f, r0 - 0.3f - b.extents.z));
            if (truck.GetComponentsInChildren<Collider>().Length == 0) FitBox(truck);
        }

        // Дерева на дальньому боці
        string[] trees = { "Tree1", "Tree2", "Tree3", "Tree1", "Tree2" };
        for (int i = 0; i < trees.Length; i++)
        {
            var t = Spawn(trees[i], root);
            if (!t) continue;
            t.transform.rotation = Quaternion.Euler(0, i * 67f, 0);
            Place(t, new Vector3(-10f + i * 5.5f, 0f, far1 - 2.5f));
        }

        // Гідрант на ближньому тротуарі
        var hydrantOutlet = BuildHydrant(root, new Vector3(3.8f, Curb, sw1 + 0.5f));

        // Рукав від гідранта до гравця
        BuildRope(root, hydrantOutlet, player);

        // Плита на кухні — увімкнена
        SetupStove();

        // Старт: біля машини, обличчям до дверей
        Undo.RecordObject(player.transform, "Player start");
        player.transform.position = new Vector3(0.3f, 1.05f + Curb, r0 - 1.0f);
        player.transform.rotation = Quaternion.Euler(0f, 15f, 0f);

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Вулицю зібрано. Плита увімкнена — сковорідка спалахне сама.");
    }

    // ---------------- Гідрант ----------------

    static Transform BuildHydrant(Transform parent, Vector3 basePos)
    {
        var red = Mat("M_HydrantRed", new Color(0.85f, 0.1f, 0.08f));
        var brass = Mat("M_Brass", new Color(0.78f, 0.6f, 0.25f));
        var h = new GameObject("Hydrant").transform;
        h.SetParent(parent, false);
        h.position = basePos;

        Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0.04f, 0), new Vector3(0.34f, 0.04f, 0.34f), Quaternion.identity, red);
        Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0.36f, 0), new Vector3(0.24f, 0.3f, 0.24f), Quaternion.identity, red);
        Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0.62f, 0), new Vector3(0.3f, 0.03f, 0.3f), Quaternion.identity, red);
        Prim(PrimitiveType.Sphere, h, new Vector3(0, 0.68f, 0), new Vector3(0.26f, 0.16f, 0.26f), Quaternion.identity, red);
        Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0.77f, 0), new Vector3(0.07f, 0.03f, 0.07f), Quaternion.identity, brass);
        // Бічні патрубки
        Prim(PrimitiveType.Cylinder, h, new Vector3(0.15f, 0.42f, 0), new Vector3(0.09f, 0.04f, 0.09f), Quaternion.Euler(0, 0, 90), red);
        Prim(PrimitiveType.Cylinder, h, new Vector3(-0.15f, 0.42f, 0), new Vector3(0.09f, 0.04f, 0.09f), Quaternion.Euler(0, 0, 90), red);
        // Передній патрубок (до будинку) з латунною муфтою — тут під'єднано рукав
        Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0.42f, 0.15f), new Vector3(0.12f, 0.05f, 0.12f), Quaternion.Euler(90, 0, 0), red);
        Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0.42f, 0.22f), new Vector3(0.1f, 0.03f, 0.1f), Quaternion.Euler(90, 0, 0), brass);

        foreach (var c in h.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        var cap = h.gameObject.AddComponent<CapsuleCollider>();
        cap.center = new Vector3(0, 0.4f, 0);
        cap.height = 0.8f;
        cap.radius = 0.17f;

        var outlet = new GameObject("Outlet").transform;
        outlet.SetParent(h, false);
        outlet.localPosition = new Vector3(0, 0.42f, 0.25f);
        return outlet;
    }

    // ---------------- Рукав ----------------

    static void BuildRope(Transform parent, Transform outlet, SimpleFPSController player)
    {
        var go = new GameObject("HoseRope");
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.widthMultiplier = 0.07f;
        lr.numCornerVertices = 3;
        lr.numCapVertices = 2;
        lr.alignment = LineAlignment.View;
        lr.generateLightingData = true;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.sharedMaterial = Mat("M_HoseRope", new Color(0.9f, 0.85f, 0.7f));

        var rope = go.AddComponent<HoseRope>();
        rope.anchor = outlet;
        var cam = player.GetComponentInChildren<Camera>();
        rope.follow = cam ? cam.transform : player.transform;
        int mask = ~0;
        foreach (var n in new[] { "Player", "PlayerBody", "Water", "Ignore Raycast" })
        {
            int l = LayerMask.NameToLayer(n);
            if (l >= 0) mask &= ~(1 << l);
        }
        rope.collisionMask = mask;
    }

    // ---------------- Плита ----------------

    static void SetupStove()
    {
        GameObject stove = null;
        foreach (var f in Object.FindObjectsByType<Flammable>(FindObjectsInactive.Exclude))
            if (f.name.Contains("InductionStove")) { stove = f.gameObject; break; }
        if (!stove) { Debug.LogWarning("Плиту (InductionStove) не знайдено — StoveBurner не додано"); return; }

        var burner = stove.GetComponent<StoveBurner>();
        if (!burner) burner = Undo.AddComponent<StoveBurner>(stove);
        var b = GetBounds(stove);
        var center = new Vector3(b.center.x, b.max.y + 0.025f, b.center.z);
        burner.hobCenterLocal = stove.transform.InverseTransformPoint(center);
        burner.isOn = true;

        var oldGlow = stove.transform.Find("BurnerGlow");
        if (oldGlow) Object.DestroyImmediate(oldGlow.gameObject);
        var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
        glow.name = "BurnerGlow";
        Object.DestroyImmediate(glow.GetComponent<Collider>());
        glow.transform.SetParent(stove.transform, true);
        glow.transform.position = new Vector3(b.center.x, b.max.y + 0.004f, b.center.z);
        glow.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        glow.transform.localScale = Vector3.one;
        var s = glow.transform.lossyScale;
        glow.transform.localScale = new Vector3(0.5f / s.x, 0.5f / s.y, 1f / s.z);
        var gr = glow.GetComponent<MeshRenderer>();
        gr.sharedMaterial = GlowMat();
        gr.shadowCastingMode = ShadowCastingMode.Off;
        burner.glow = gr;

        var lightGo = new GameObject("BurnerLight");
        lightGo.transform.SetParent(glow.transform, false);
        lightGo.transform.position = center + Vector3.up * 0.15f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.25f, 0.1f);
        l.range = 1.2f;
        l.intensity = 1.2f;
        l.shadows = LightShadows.None;
        burner.glowLight = l;
        EditorUtility.SetDirty(burner);
    }

    static Material GlowMat()
    {
        string path = MatFolder + "/M_BurnerGlow.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        var tex = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
        if (tex) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", new Color(1f, 0.15f, 0.05f, 0.6f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 2f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------------- Допоміжне ----------------

    static Material Mat(string name, Color c)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/Data", "Street");
        string path = $"{MatFolder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", 0.1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material m, bool collider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static void Prim(PrimitiveType t, Transform parent, Vector3 lp, Vector3 ls, Quaternion lr, Material m)
    {
        var go = GameObject.CreatePrimitive(t);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = lp;
        go.transform.localRotation = lr;
        go.transform.localScale = ls;
        go.GetComponent<Renderer>().sharedMaterial = m;
    }

    static GameObject Spawn(string name, Transform parent)
    {
        foreach (var guid in AssetDatabase.FindAssets(name + " t:Prefab"))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (!p.Contains("FirefightersPack") || System.IO.Path.GetFileNameWithoutExtension(p) != name) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(p), parent);
            return go;
        }
        Debug.LogWarning("Не знайдено префаб " + name);
        return null;
    }

    static Bounds GetBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) if (!(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
        return b;
    }

    static void Place(GameObject go, Vector3 bottomCenter)
    {
        var b = GetBounds(go);
        go.transform.position += bottomCenter - new Vector3(b.center.x, b.min.y, b.center.z);
    }

    static void FitBox(GameObject go)
    {
        var b = GetBounds(go);
        var t = go.transform;
        var bc = go.AddComponent<BoxCollider>();
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            var p = t.InverseTransformPoint(c);
            min = Vector3.Min(min, p); max = Vector3.Max(max, p);
        }
        bc.center = (min + max) / 2f;
        bc.size = max - min;
    }
}
