using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Tools → Fire → Build First-Person Hands
/// Збирає під Main Camera руки (рукав куртки зі смужками + оливкові рукавички, як у трейлері),
/// брандспойт з Firefighter Pack (Nozzle) і вогнегасник з примітивів.
/// Повторний запуск перебудовує. Tools → Fire → Flip Nozzle — якщо брандспойт дивиться назад.
public static class ViewModelBuilder
{
    static readonly Color Coat = new Color(0.78f, 0.6f, 0.32f);
    static readonly Color StripeYellow = new Color(0.97f, 0.85f, 0.2f);
    static readonly Color StripeGray = new Color(0.78f, 0.8f, 0.82f);
    static readonly Color Glove = new Color(0.33f, 0.38f, 0.2f);
    static readonly Color ExtRed = new Color(0.85f, 0.1f, 0.08f);
    static readonly Color Black = new Color(0.08f, 0.08f, 0.08f);
    static readonly Color HoseColor = new Color(0.9f, 0.85f, 0.7f);

    // Розраховано під вертикальний FOV 60°: на глибині z видно ±0.58·z по вертикалі
    static readonly Vector3 HoseMuzzle = new Vector3(0.17f, -0.16f, 0.72f);
    static readonly Vector3 ExtMuzzle = new Vector3(0.15f, -0.14f, 0.68f);

    static Material litTemplate;
    static int playerLayer;

    [MenuItem("Tools/Fire/Build First-Person Hands")]
    static void Build()
    {
        var hose = Object.FindAnyObjectByType<WaterHose>();
        if (!hose)
        {
            EditorUtility.DisplayDialog("Hands", "Не знайдено WaterHose на камері гравця.", "OK");
            return;
        }
        var cam = hose.transform;
        playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer < 0) playerLayer = 0;
        litTemplate = new Material(Shader.Find("Universal Render Pipeline/Lit"));

        var old = cam.Find("ViewModel");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);

        var root = new GameObject("ViewModel").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build hands");
        root.SetParent(cam, false);
        var vm = root.gameObject.AddComponent<ViewModel>();

        vm.hoseModel = BuildHose(root);
        vm.extinguisherModel = BuildExtinguisher(root);
        vm.extinguisherModel.SetActive(false);

        SetLayerNoShadowsNoColliders(root.gameObject);

        // Вода/піна вилітають з наконечника моделі
        SetMuzzle(hose, HoseMuzzle);
        var ext = cam.GetComponent<FireExtinguisher>();
        if (ext) SetMuzzle(ext, ExtMuzzle);

        var c = cam.GetComponent<Camera>();
        if (c)
        {
            Undo.RecordObject(c, "Near clip");
            c.nearClipPlane = 0.03f; // щоб руки не обрізались камерою
        }

        EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("Руки зібрано під " + cam.name + "/ViewModel");
    }

    [MenuItem("Tools/Fire/Flip Nozzle")]
    static void FlipNozzle()
    {
        var holder = GameObject.Find("NozzleHolder");
        if (!holder || holder.transform.childCount == 0) return;
        var model = holder.transform.GetChild(0);
        Undo.RecordObject(model, "Flip nozzle");
        model.localRotation = Quaternion.Euler(0f, 180f, 0f) * model.localRotation;
        AlignTipToOrigin(holder.transform, model);
    }

    // ---------- Сокира ----------

    static readonly Vector3 AxeGrip = new Vector3(0.24f, -0.36f, 0.5f);

    /// Додає сокиру до вже зібраних рук, не перебудовуючи шланг і вогнегасник
    [MenuItem("Tools/Fire/Add Axe to Hands")]
    static void AddAxe()
    {
        var vm = Object.FindAnyObjectByType<ViewModel>();
        if (!vm) { EditorUtility.DisplayDialog("Axe", "Спершу Tools → Fire → Build First-Person Hands.", "OK"); return; }
        var cam = vm.transform.parent;
        playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer < 0) playerLayer = 0;
        litTemplate = new Material(Shader.Find("Universal Render Pipeline/Lit"));

        var old = vm.transform.Find("Axe");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);

        var pivot = new GameObject("Axe").transform;
        Undo.RegisterCreatedObjectUndo(pivot.gameObject, "Add axe");
        pivot.SetParent(vm.transform, false);
        pivot.localPosition = AxeGrip;
        pivot.localRotation = Quaternion.Euler(10f, 0f, 22f); // трохи вперед і нахилена до центру екрана

        var holder = new GameObject("AxeModelHolder").transform;
        holder.SetParent(pivot, false);
        var prefab = FindPrefab("Axe", "FirefightersPack");
        if (prefab)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var model = inst.transform;
            model.localPosition = Vector3.zero;
            // Довшу вісь (руків'я) ставимо вертикально і масштабуємо до 0.8 м
            var b = LocalBounds(holder, model);
            Vector3 sz = b.size;
            if (sz.x >= sz.y && sz.x >= sz.z) model.localRotation = Quaternion.Euler(0f, 0f, 90f);
            else if (sz.z >= sz.x && sz.z >= sz.y) model.localRotation = Quaternion.Euler(90f, 0f, 0f);
            b = LocalBounds(holder, model);
            model.localScale *= 0.8f / Mathf.Max(0.001f, b.size.y);
            AlignGrip(holder, model);
        }
        else
        {
            // Запасна сокира з примітивів
            Cyl("Handle", holder, new Vector3(0f, 0.25f, 0f), new Vector3(0.035f, 0.4f, 0.035f), Quaternion.identity, new Color(0.55f, 0.33f, 0.18f));
            Box("Head", holder, new Vector3(0.05f, 0.6f, 0f), new Vector3(0.2f, 0.09f, 0.03f), Quaternion.identity, ExtRed);
        }

        // Руки — діти pivot, щоб рухались разом із сокирою під час удару
        Arm("Arm_R", pivot, ToLocal(pivot, new Vector3(0.38f, -0.62f, 0.14f)), Vector3.zero);
        Arm("Arm_L", pivot, ToLocal(pivot, new Vector3(-0.16f, -0.6f, 0.3f)), new Vector3(0f, 0.17f, 0f));

        SetLayerNoShadowsNoColliders(pivot.gameObject);
        pivot.gameObject.SetActive(false);

        Undo.RecordObject(vm, "Assign axe");
        vm.axeModel = pivot.gameObject;
        EditorUtility.SetDirty(vm);

        if (!cam.GetComponent<FireAxe>()) Undo.AddComponent<FireAxe>(cam.gameObject);
        EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);
        Selection.activeGameObject = pivot.gameObject;
        Debug.Log("Сокиру додано: " + cam.name + "/ViewModel/Axe. Якщо лезо внизу — Tools/Fire/Flip Axe, якщо дивиться вбік — Rotate Axe 90°");
    }

    [MenuItem("Tools/Fire/Flip Axe")]
    static void FlipAxe() => TurnAxe(Quaternion.Euler(180f, 0f, 0f));

    [MenuItem("Tools/Fire/Rotate Axe 90°")]
    static void RotateAxe() => TurnAxe(Quaternion.Euler(0f, 90f, 0f));

    static void TurnAxe(Quaternion q)
    {
        // Сокира поза Play Mode неактивна (показується лише як інструмент 3), а GameObject.Find
        // неактивних не бачить — тож шукаємо через посилання у ViewModel
        var vm = Object.FindAnyObjectByType<ViewModel>(FindObjectsInactive.Include);
        var holder = vm && vm.axeModel ? vm.axeModel.transform.Find("AxeModelHolder") : null;
        if (!holder || holder.childCount == 0) { Debug.LogWarning("Сокиру не знайдено — спершу Tools/Fire/Add Axe to Hands"); return; }
        var model = holder.GetChild(0);
        Undo.RecordObject(model, "Turn axe");
        model.localRotation = q * model.localRotation;
        AlignGrip(holder, model);
        EditorUtility.SetDirty(model);
        EditorSceneManager.MarkSceneDirty(model.gameObject.scene);
    }

    /// Хват — на 15% довжини від низу руків'я; руків'я по центру осі
    static void AlignGrip(Transform holder, Transform model)
    {
        var b = LocalBounds(holder, model);
        model.localPosition += new Vector3(-b.center.x, -(b.min.y + b.size.y * 0.15f), -b.center.z);
    }

    static Vector3 ToLocal(Transform pivot, Vector3 parentSpacePoint) =>
        Quaternion.Inverse(pivot.localRotation) * (parentSpacePoint - pivot.localPosition);

    static void SetMuzzle(Component c, Vector3 v)
    {
        var so = new SerializedObject(c);
        var p = so.FindProperty("muzzleOffset");
        if (p == null) return;
        p.vector3Value = v;
        so.ApplyModifiedProperties();
    }

    // ---------- Шланг ----------

    static GameObject BuildHose(Transform root)
    {
        var g = new GameObject("Hose").transform;
        g.SetParent(root, false);

        var holder = new GameObject("NozzleHolder").transform;
        holder.SetParent(g, false);
        holder.localPosition = HoseMuzzle;

        Vector3 gripBack, gripFront;
        var prefab = FindPrefab("Nozzle", "FirefightersPack");
        if (prefab)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var model = inst.transform;
            model.localPosition = Vector3.zero;
            // Довшу вісь моделі розвертаємо вздовж погляду і масштабуємо до 0.32 м
            var b = LocalBounds(holder, model);
            Vector3 s = b.size;
            if (s.x >= s.y && s.x >= s.z) model.localRotation = Quaternion.Euler(0f, -90f, 0f);
            else if (s.y >= s.x && s.y >= s.z) model.localRotation = Quaternion.Euler(90f, 0f, 0f);
            b = LocalBounds(holder, model);
            float len = Mathf.Max(b.size.z, 0.001f);
            model.localScale *= 0.32f / len;
            AlignTipToOrigin(holder, model);
        }
        else
        {
            // Запасний брандспойт з примітивів
            Cyl("NozzleBody", holder, new Vector3(0, 0, -0.14f), new Vector3(0.05f, 0.14f, 0.05f), Quaternion.Euler(90, 0, 0), ExtRed);
            Cyl("NozzleTip", holder, new Vector3(0, 0, -0.01f), new Vector3(0.035f, 0.03f, 0.035f), Quaternion.Euler(90, 0, 0), new Color(0.75f, 0.6f, 0.25f));
        }

        gripFront = HoseMuzzle + new Vector3(-0.01f, -0.035f, -0.1f);
        gripBack = HoseMuzzle + new Vector3(0.01f, -0.045f, -0.26f);

        // Рукав шланга — від хвоста брандспойта вниз за кадр
        var tailStart = HoseMuzzle + new Vector3(0f, 0f, -0.33f);
        // Рукав від першої особи не малюємо: він виглядав як обрізана труба. Справжній рукав (HoseRope) видно, коли дивишся вниз.

        Arm("Arm_R", g, new Vector3(0.34f, -0.55f, 0.12f), gripBack);
        Arm("Arm_L", g, new Vector3(-0.18f, -0.55f, 0.28f), gripFront);
        return g.gameObject;
    }

    // ---------- Вогнегасник ----------

    static GameObject BuildExtinguisher(Transform root)
    {
        var g = new GameObject("Extinguisher").transform;
        g.SetParent(root, false);

        var bodyCenter = new Vector3(0.2f, -0.36f, 0.5f);
        Cyl("Body", g, bodyCenter, new Vector3(0.13f, 0.16f, 0.13f), Quaternion.Euler(-12f, 0f, 0f), ExtRed);
        var top = bodyCenter + Quaternion.Euler(-12f, 0f, 0f) * Vector3.up * 0.16f;
        Sphere("Dome", g, top, new Vector3(0.13f, 0.06f, 0.13f), ExtRed);
        Cyl("Valve", g, top + Vector3.up * 0.04f, new Vector3(0.04f, 0.03f, 0.04f), Quaternion.identity, Black);
        Box("Handle", g, top + new Vector3(0f, 0.07f, -0.03f), new Vector3(0.03f, 0.015f, 0.12f), Quaternion.Euler(-15f, 0f, 0f), Black);
        Box("Label", g, bodyCenter + new Vector3(0f, 0.02f, -0.066f), new Vector3(0.07f, 0.08f, 0.005f), Quaternion.Euler(-12f, 0f, 0f), new Color(0.95f, 0.95f, 0.9f));

        // Чорний шланг-розтруб від клапана до точки розпилення
        var valve = top + Vector3.up * 0.05f;
        Tube("Pipe", g, valve, ExtMuzzle + new Vector3(0f, 0f, -0.06f), 0.022f, Black);
        Cyl("Horn", g, ExtMuzzle + new Vector3(0f, 0f, -0.03f), new Vector3(0.05f, 0.035f, 0.05f), Quaternion.Euler(90f, 0f, 0f), Black);

        Arm("Arm_R", g, new Vector3(0.36f, -0.58f, 0.15f), top + new Vector3(0.03f, 0.08f, -0.05f));
        Arm("Arm_L", g, new Vector3(-0.18f, -0.55f, 0.3f), ExtMuzzle + new Vector3(-0.02f, -0.035f, -0.08f));
        return g.gameObject;
    }

    // ---------- Рука: рукав зі смужками + рукавичка ----------

    static void Arm(string name, Transform parent, Vector3 from, Vector3 hand)
    {
        var arm = new GameObject(name).transform;
        arm.SetParent(parent, false);
        arm.localPosition = from;
        arm.localRotation = Quaternion.LookRotation(hand - from, Vector3.up);
        float len = Vector3.Distance(from, hand);
        float sleeveLen = len - 0.045f;

        Cyl("Sleeve", arm, new Vector3(0, 0, sleeveLen / 2f), new Vector3(0.075f, sleeveLen / 2f, 0.075f), Quaternion.Euler(90, 0, 0), Coat);
        Cyl("Cuff", arm, new Vector3(0, 0, sleeveLen - 0.02f), new Vector3(0.083f, 0.022f, 0.083f), Quaternion.Euler(90, 0, 0), Coat * 0.85f);
        Cyl("Stripe_Y", arm, new Vector3(0, 0, sleeveLen - 0.12f), new Vector3(0.078f, 0.016f, 0.078f), Quaternion.Euler(90, 0, 0), StripeYellow);
        Cyl("Stripe_G", arm, new Vector3(0, 0, sleeveLen - 0.155f), new Vector3(0.078f, 0.011f, 0.078f), Quaternion.Euler(90, 0, 0), StripeGray);
        Cyl("Stripe_Y2", arm, new Vector3(0, 0, sleeveLen - 0.19f), new Vector3(0.078f, 0.016f, 0.078f), Quaternion.Euler(90, 0, 0), StripeYellow);

        var glove = new GameObject("Glove").transform;
        glove.SetParent(arm, false);
        glove.localPosition = new Vector3(0, 0, len - 0.02f);
        Box("Palm", glove, Vector3.zero, new Vector3(0.065f, 0.045f, 0.075f), Quaternion.identity, Glove);
        Box("Fingers", glove, new Vector3(0f, -0.012f, 0.045f), new Vector3(0.062f, 0.034f, 0.038f), Quaternion.Euler(25f, 0f, 0f), Glove * 0.9f);
        Box("Thumb", glove, new Vector3(-0.037f, 0.008f, 0.015f), new Vector3(0.019f, 0.022f, 0.045f), Quaternion.Euler(0f, -25f, 0f), Glove * 0.9f);
    }

    // ---------- Допоміжне ----------

    static void AlignTipToOrigin(Transform holder, Transform model)
    {
        var b = LocalBounds(holder, model);
        model.localPosition += new Vector3(-b.center.x, -b.center.y, -b.max.z);
    }

    static Bounds LocalBounds(Transform space, Transform obj)
    {
        bool has = false;
        var b = new Bounds();
        foreach (var mf in obj.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3(
                    (i & 1) == 0 ? mb.min.x : mb.max.x,
                    (i & 2) == 0 ? mb.min.y : mb.max.y,
                    (i & 4) == 0 ? mb.min.z : mb.max.z);
                var p = space.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (!has) { b = new Bounds(p, Vector3.zero); has = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    static GameObject FindPrefab(string name, string pathContains)
    {
        foreach (var guid in AssetDatabase.FindAssets(name + " t:Prefab"))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.Contains(pathContains) && System.IO.Path.GetFileNameWithoutExtension(p) == name)
                return AssetDatabase.LoadAssetAtPath<GameObject>(p);
        }
        return null;
    }

    static Material Mat(Color c)
    {
        string folder = "Assets/Data/Hands";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Data", "Hands");
        string name = "M_VM_" + ColorUtility.ToHtmlStringRGB(c);
        string path = $"{folder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(litTemplate);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
    }

    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Color c)
    {
        var go = GameObject.CreatePrimitive(t);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = Mat(c);
        return go;
    }

    static GameObject Cyl(string n, Transform p, Vector3 pos, Vector3 s, Quaternion r, Color c) => Prim(PrimitiveType.Cylinder, n, p, pos, s, r, c);
    static GameObject Box(string n, Transform p, Vector3 pos, Vector3 s, Quaternion r, Color c) => Prim(PrimitiveType.Cube, n, p, pos, s, r, c);
    static GameObject Sphere(string n, Transform p, Vector3 pos, Vector3 s, Color c) => Prim(PrimitiveType.Sphere, n, p, pos, s, Quaternion.identity, c);

    /// Циліндр від a до b (Unity-циліндр має висоту 2 по Y)
    static void Tube(string name, Transform parent, Vector3 a, Vector3 b, float radius, Color c)
    {
        var mid = (a + b) / 2f;
        float len = Vector3.Distance(a, b);
        var rot = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
        Cyl(name, parent, mid, new Vector3(radius * 2f, len / 2f, radius * 2f), rot, c);
    }

    static void SetLayerNoShadowsNoColliders(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = playerLayer;
        foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
    }
}
