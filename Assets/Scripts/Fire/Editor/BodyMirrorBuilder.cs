using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools → Fire → Build Player Body + Mirror
/// 1) Модель пожежника з Firefighter Pack як тіло гравця (шар PlayerBody, Animator з бленд-деревом Speed).
/// 2) Дзеркало на правій стіні кухні біля дверей.
/// Повторний запуск перебудовує обидва.
public static class BodyMirrorBuilder
{
    const string DataFolder = "Assets/Data/Player";

    [MenuItem("Tools/Fire/Build Player Body + Mirror")]
    static void Build()
    {
        var player = Object.FindAnyObjectByType<SimpleFPSController>();
        if (!player) { EditorUtility.DisplayDialog("Body", "Не знайдено гравця (SimpleFPSController).", "OK"); return; }

        int bodyLayer = EnsureLayer("PlayerBody");
        int playerLayer = LayerMask.NameToLayer("Player");
        if (bodyLayer < 0) { EditorUtility.DisplayDialog("Body", "Немає вільного шару для PlayerBody.", "OK"); return; }

        BuildBody(player, bodyLayer);
        BuildMirror(bodyLayer, playerLayer);

        var cam = player.GetComponentInChildren<Camera>();
        if (cam)
        {
            Undo.RecordObject(cam, "Culling mask");
            cam.cullingMask &= ~(1 << bodyLayer); // від першої особи тіла не видно
        }

        EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        AssetDatabase.SaveAssets();
    }

    // ---------------- Тіло ----------------

    static void BuildBody(SimpleFPSController player, int layer)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/Data", "Player");
        var old = player.transform.Find("Body");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);

        var capsule = player.GetComponent<MeshRenderer>();
        if (capsule) { Undo.RecordObject(capsule, "Hide capsule"); capsule.enabled = false; }

        var prefab = FindAsset<GameObject>("Firefighter", "t:Prefab", "FirefightersPack");
        if (!prefab) { Debug.LogError("Не знайдено префаб Firefighter у FirefightersPack"); return; }

        var body = new GameObject("Body");
        body.transform.SetParent(player.transform, false);
        Undo.RegisterCreatedObjectUndo(body, "Body");

        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, body.transform);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        foreach (var col in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
        foreach (var t in body.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

        // Висота ~1.75 м, ноги — на рівні низу CharacterController
        var b = GetBounds(model);
        if (b.size.y > 0.01f) model.transform.localScale *= 1.75f / b.size.y;
        b = GetBounds(model);
        var cc = player.GetComponent<CharacterController>();
        float feetY = player.transform.position.y + (cc ? cc.center.y - cc.height / 2f : -1f);
        model.transform.position += new Vector3(player.transform.position.x - b.center.x, feetY - b.min.y, player.transform.position.z - b.center.z);

        var anim = model.GetComponentInChildren<Animator>();
        if (!anim) anim = model.AddComponent<Animator>();
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.runtimeAnimatorController = BuildController(model);

        var pb = body.AddComponent<PlayerBody>();
        pb.hand = FindRightHand(model.transform);
        Debug.Log("Кисть для інструментів: " + (pb.hand ? pb.hand.name : "не знайдено — інструмент буде перед тілом"));
        pb.hoseProp = BuildHoseProp(body.transform, layer);
        pb.extinguisherProp = BuildExtProp(body.transform, layer);
        pb.extinguisherProp.SetActive(false);
    }

    /// Сокира в руці тіла (видно в дзеркалі). Копіює модель з рук від першої особи —
    /// разом з поворотом леза, який ти там уже виставив.
    [MenuItem("Tools/Fire/Add Axe to Body (mirror)")]
    static void AddAxeToBody()
    {
        var pb = Object.FindAnyObjectByType<PlayerBody>(FindObjectsInactive.Include);
        var vm = Object.FindAnyObjectByType<ViewModel>(FindObjectsInactive.Include);
        var holder = vm && vm.axeModel ? vm.axeModel.transform.Find("AxeModelHolder") : null;
        if (!pb || !holder)
        {
            EditorUtility.DisplayDialog("Axe", "Потрібні тіло гравця (Build Player Body + Mirror) і сокира в руках (Add Axe to Hands).", "OK");
            return;
        }
        var old = pb.transform.Find("AxeProp");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);

        var root = new GameObject("AxeProp");
        Undo.RegisterCreatedObjectUndo(root, "Add axe to body");
        root.transform.SetParent(pb.transform, false);
        var copy = Object.Instantiate(holder.gameObject, root.transform);
        copy.name = "AxeModel";
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = holder.localRotation;
        copy.transform.localScale = holder.localScale;
        int bodyLayer = LayerMask.NameToLayer("PlayerBody");
        Finish(root, bodyLayer >= 0 ? bodyLayer : pb.gameObject.layer); // шар тіла: видно в дзеркалі, не видно камері гравця
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        root.SetActive(false);

        Undo.RecordObject(pb, "Assign axe prop");
        pb.axeProp = root;
        EditorUtility.SetDirty(pb);
        EditorSceneManager.MarkSceneDirty(pb.gameObject.scene);
        Debug.Log("Сокиру додано тілу: " + root.name);
    }

    /// Після перемикання Firefighter.fbx на Humanoid: вмикає IK Pass у контролері тіла,
    /// ставить Animator'у гуманоїдний аватар і вимикає root motion
    [MenuItem("Tools/Fire/Enable Body IK (Humanoid)")]
    static void EnableBodyIK()
    {
        var pb = Object.FindAnyObjectByType<PlayerBody>(FindObjectsInactive.Include);
        var anim = pb ? pb.GetComponentInChildren<Animator>(true) : null;
        if (!anim) { EditorUtility.DisplayDialog("IK", "Не знайдено тіло гравця з Animator.", "OK"); return; }

        string fbx = null;
        foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var p = AssetDatabase.GetAssetPath(smr.sharedMesh);
            if (!string.IsNullOrEmpty(p) && p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) { fbx = p; break; }
        }
        var avatar = fbx == null ? null : AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
        if (!avatar || !avatar.isHuman)
        {
            EditorUtility.DisplayDialog("IK", "Аватар моделі не гуманоїдний. Виділи FBX → Rig → Animation Type: Humanoid → Apply.", "OK");
            return;
        }
        Undo.RecordObject(anim, "Enable body IK");
        anim.avatar = avatar;
        anim.applyRootMotion = false;
        EditorUtility.SetDirty(anim);

        if (anim.runtimeAnimatorController is AnimatorController ac)
        {
            var layers = ac.layers;
            for (int i = 0; i < layers.Length; i++) layers[i].iKPass = true;
            ac.layers = layers; // шари — структури, треба переприсвоїти
            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
        }
        EditorSceneManager.MarkSceneDirty(anim.gameObject.scene);
        Debug.Log("IK тіла увімкнено: аватар " + avatar.name + ", IK Pass у " + anim.runtimeAnimatorController?.name);
    }

    static Transform FindRightHand(Transform root)
    {
        Transform best = null;
        int bestDepth = int.MaxValue;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLower().Replace(" ", "");
            if (!n.Contains("hand")) continue;
            if (n.Contains("thumb") || n.Contains("index") || n.Contains("middle") || n.Contains("ring") || n.Contains("pinky") || n.Contains("finger")) continue;
            bool right = n.Contains("right") || n.EndsWith(".r") || n.EndsWith("_r") || n.EndsWith(".r.001") || n.Contains("hand_r") || n.Contains("r_hand") || n.Contains("handr") || n.EndsWith("r");
            if (!right) continue;
            int depth = 0;
            for (var p = t; p != root && p; p = p.parent) depth++;
            if (depth < bestDepth) { best = t; bestDepth = depth; }
        }
        return best;
    }

    static GameObject BuildHoseProp(Transform parent, int layer)
    {
        var root = new GameObject("HoseProp");
        root.transform.SetParent(parent, false);
        var prefab = FindAsset<GameObject>("Nozzle", "t:Prefab", "FirefightersPack");
        if (prefab)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var m = inst.transform;
            m.localPosition = Vector3.zero;
            var b = LocalBounds(root.transform, m);
            var sz = b.size;
            if (sz.x >= sz.y && sz.x >= sz.z) m.localRotation = Quaternion.Euler(0f, -90f, 0f);
            else if (sz.y >= sz.x && sz.y >= sz.z) m.localRotation = Quaternion.Euler(90f, 0f, 0f);
            b = LocalBounds(root.transform, m);
            m.localScale *= 0.32f / Mathf.Max(b.size.z, 0.001f);
            b = LocalBounds(root.transform, m);
            // Задній кінець — у кисті, наконечник — вперед
            m.localPosition += new Vector3(-b.center.x, -b.center.y, -b.min.z - 0.08f);
        }
        Finish(root, layer);
        return root;
    }

    static GameObject BuildExtProp(Transform parent, int layer)
    {
        var root = new GameObject("ExtinguisherProp");
        root.transform.SetParent(parent, false);
        var red = new Color(0.85f, 0.1f, 0.08f);
        var black = new Color(0.08f, 0.08f, 0.08f);
        // Початок координат — ручка в кисті, балон під нею
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0, -0.2f, 0), new Vector3(0.13f, 0.16f, 0.13f), Quaternion.identity, red);
        Prim(PrimitiveType.Sphere, root.transform, new Vector3(0, -0.04f, 0), new Vector3(0.13f, 0.06f, 0.13f), Quaternion.identity, red);
        Prim(PrimitiveType.Cube, root.transform, new Vector3(0, 0.01f, 0), new Vector3(0.03f, 0.02f, 0.12f), Quaternion.identity, black);
        Tube(root.transform, new Vector3(0, 0f, 0.02f), new Vector3(0, -0.02f, 0.22f), 0.015f, black);
        Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0, -0.02f, 0.24f), new Vector3(0.04f, 0.03f, 0.04f), Quaternion.Euler(90, 0, 0), black);
        Finish(root, layer);
        return root;
    }

    static void Finish(GameObject root, int layer)
    {
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    static void Tube(Transform parent, Vector3 a, Vector3 b, float radius, Color c)
    {
        var rot = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
        Prim(PrimitiveType.Cylinder, parent, (a + b) / 2f, new Vector3(radius * 2f, Vector3.Distance(a, b) / 2f, radius * 2f), rot, c);
    }

    static void Prim(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Color c)
    {
        var go = GameObject.CreatePrimitive(t);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = ColorMat(c);
    }

    static Material ColorMat(Color c)
    {
        string path = $"{DataFolder}/M_Prop_{ColorUtility.ToHtmlStringRGB(c)}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c);
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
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
                var c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                var p = space.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (!has) { b = new Bounds(p, Vector3.zero); has = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    static RuntimeAnimatorController BuildController(GameObject model)
    {
        // Шлях до FBX, з якого зроблено модель
        string fbx = null;
        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var p = AssetDatabase.GetAssetPath(smr.sharedMesh);
            if (!string.IsNullOrEmpty(p) && p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) { fbx = p; break; }
        }
        if (fbx == null) { Debug.LogWarning("FBX тіла не знайдено — тіло без анімації"); return null; }

        // Зациклюємо всі кліпи
        if (AssetImporter.GetAtPath(fbx) is ModelImporter mi)
        {
            var clips = mi.clipAnimations.Length > 0 ? mi.clipAnimations : mi.defaultClipAnimations;
            bool changed = false;
            foreach (var c in clips) if (!c.loopTime) { c.loopTime = true; changed = true; }
            if (changed || mi.clipAnimations.Length == 0)
            {
                mi.clipAnimations = clips;
                mi.SaveAndReimport();
            }
        }

        var all = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToArray();
        Debug.Log("Кліпи тіла: " + string.Join(", ", all.Select(c => c.name)));
        if (all.Length == 0) return null;

        AnimationClip Pick(params string[] keys) =>
            all.FirstOrDefault(c => keys.Any(k => c.name.ToLower().Contains(k)));

        var idle = Pick("idle") ?? all[0];
        var sprint = Pick("sprint");
        var run = all.FirstOrDefault(c => c.name.ToLower().Contains("run") && !c.name.ToLower().Contains("sprint"));
        var walk = Pick("walk");

        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/Data", "Player");
        string path = DataFolder + "/AC_PlayerBody.controller";
        AssetDatabase.DeleteAsset(path);

        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.CreateBlendTreeInController("Locomotion", out var tree, 0);
        tree.blendParameter = "Speed";
        tree.blendType = BlendTreeType.Simple1D;
        tree.useAutomaticThresholds = false;
        tree.AddChild(idle, 0f);
        if (walk) tree.AddChild(walk, 1.8f);
        if (run) tree.AddChild(run, 4.5f);
        if (sprint) tree.AddChild(sprint, 7f);
        return ac;
    }

    // ---------------- Дзеркало ----------------

    static void BuildMirror(int bodyLayer, int playerLayer)
    {
        var old = GameObject.Find("Mirror");
        if (old) Undo.DestroyObjectImmediate(old);

        var kitchen = GameObject.Find("Kitchen");
        var root = new GameObject("Mirror").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Mirror");
        if (kitchen) root.SetParent(kitchen.transform, false);

        // Права стіна (внутрішня грань x = 2.9), між дверима й полицею
        root.position = new Vector3(2.885f, 1.45f, -1.6f);
        root.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up); // forward — у стіну
        Vector2 size = new Vector2(0.8f, 1.4f);

        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Surface";
        Object.DestroyImmediate(quad.GetComponent<Collider>());
        quad.transform.SetParent(root, false);
        quad.transform.localScale = new Vector3(size.x, size.y, 1f);
        quad.layer = 4; // Water — дзеркальна камера його не рендерить
        var surf = quad.GetComponent<MeshRenderer>();
        surf.sharedMaterial = MirrorMaterial();
        surf.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var bc = root.gameObject.AddComponent<BoxCollider>();
        bc.size = new Vector3(size.x + 0.1f, size.y + 0.1f, 0.03f);
        bc.center = new Vector3(0f, 0f, 0.01f);

        // Дерев'яна рамка
        var frameMat = AssetDatabase.LoadAssetAtPath<Material>(DataFolder + "/M_MirrorFrame.mat");
        if (!frameMat)
        {
            frameMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            frameMat.SetColor("_BaseColor", new Color(0.45f, 0.28f, 0.15f));
            AssetDatabase.CreateAsset(frameMat, DataFolder + "/M_MirrorFrame.mat");
        }
        float t = 0.05f;
        Frame("Top", root, new Vector3(0, size.y / 2 + t / 2, 0), new Vector3(size.x + 2 * t, t, 0.04f), frameMat);
        Frame("Bottom", root, new Vector3(0, -size.y / 2 - t / 2, 0), new Vector3(size.x + 2 * t, t, 0.04f), frameMat);
        Frame("Left", root, new Vector3(-size.x / 2 - t / 2, 0, 0), new Vector3(t, size.y, 0.04f), frameMat);
        Frame("Right", root, new Vector3(size.x / 2 + t / 2, 0, 0), new Vector3(t, size.y, 0.04f), frameMat);

        var mr = root.gameObject.AddComponent<MirrorReflection>();
        mr.surface = surf;
        mr.size = size;
        int mask = ~(1 << 4);
        if (playerLayer >= 0) mask &= ~(1 << playerLayer); // руки від першої особи в дзеркалі не потрібні
        mr.reflectMask = mask;
    }

    static void Frame(string name, Transform parent, Vector3 pos, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos + new Vector3(0, 0, 0.005f);
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
    }

    static Material MirrorMaterial()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/Data", "Player");
        string path = DataFolder + "/M_Mirror.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", new Color(0.92f, 0.95f, 1f));
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
    }

    // ---------------- Допоміжне ----------------

    static int EnsureLayer(string name)
    {
        int l = LayerMask.NameToLayer(name);
        if (l >= 0) return l;
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        for (int i = 8; i < 32; i++)
        {
            var sp = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(sp.stringValue))
            {
                sp.stringValue = name;
                tm.ApplyModifiedProperties();
                return i;
            }
        }
        return -1;
    }

    static Bounds GetBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static T FindAsset<T>(string name, string filter, string pathContains) where T : Object
    {
        foreach (var guid in AssetDatabase.FindAssets(name + " " + filter))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.Contains(pathContains) && System.IO.Path.GetFileNameWithoutExtension(p) == name)
                return AssetDatabase.LoadAssetAtPath<T>(p);
        }
        return null;
    }
}
