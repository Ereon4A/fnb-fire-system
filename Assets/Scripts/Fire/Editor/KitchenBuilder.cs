using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools → Fire → Build Kitchen Scene
/// Збирає кухню 6×5 м з паків Household / Kabungus прямо на відкритій сцені:
/// стіни, підлога, світло, меблі, і на кожен предмет — колайдер, Flammable з потрібним
/// матеріалом, FlammableVisuals і (для рухомих) Rigidbody. Повторний запуск перебудовує кухню.
/// Розміщення рахується по реальних bounds моделей, тож не залежить від pivot'ів у паках.
public static class KitchenBuilder
{
    const float RoomW = 6f, RoomD = 5f, WallH = 2.8f, WallT = 0.2f;
    const string MatFolder = "Assets/Data/Kitchen";

    static Transform root;
    static readonly HashSet<string> meshPaths = new HashSet<string>();
    static readonly List<string> missing = new List<string>();
    static FireMaterial wood, cloth, metal, oil, gas;

    static float InnerBack => RoomD / 2f - WallT / 2f;
    static float InnerLeft => -RoomW / 2f + WallT / 2f;
    static float InnerRight => RoomW / 2f - WallT / 2f;

    [MenuItem("Tools/Fire/Build Kitchen Scene")]
    static void Build()
    {
        if (!Object.FindAnyObjectByType<FireSystem>())
        {
            EditorUtility.DisplayDialog("Kitchen", "На сцені немає FireSystem. Відкрий SampleScene.", "OK");
            return;
        }

        wood = LoadFM("FM_Wood"); cloth = LoadFM("FM_Cloth"); metal = LoadFM("FM_Metal");
        oil = LoadFM("FM_Oil"); gas = LoadFM("FM_GasCylinder");
        if (!wood || !cloth || !metal || !oil || !gas)
        {
            EditorUtility.DisplayDialog("Kitchen", "Не знайдено всі FM_* матеріали в Assets/Data/Fire", "OK");
            return;
        }

        var old = GameObject.Find("Kitchen");
        if (old) Undo.DestroyObjectImmediate(old);
        meshPaths.Clear();
        missing.Clear();

        root = new GameObject("Kitchen").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Kitchen");

        DisableOldTestObjects();
        BuildRoom();
        BuildCounterRow(out var stove, out var drawers, out var doubleCounter);
        BuildStoveArea(stove, drawers, doubleCounter);
        BuildDining();
        BuildCorners();
        PlacePlayer();
        MakeMeshesReadable();

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Selection.activeGameObject = root.gameObject;

        string msg = "Кухню зібрано.";
        if (missing.Count > 0) msg += " Не знайдено префаби: " + string.Join(", ", missing);
        Debug.Log(msg);
    }

    // ---------------- Кімната ----------------

    static void BuildRoom()
    {
        // Стара площина підлоги — трохи нижче, щоб не мерехтіла з новою
        var oldFloor = GameObject.Find("Floor");
        if (oldFloor && !oldFloor.transform.IsChildOf(root))
        {
            Undo.RecordObject(oldFloor.transform, "Lower floor");
            var p = oldFloor.transform.position;
            oldFloor.transform.position = new Vector3(p.x, -0.02f, p.z);
        }

        var room = Group("Room");
        var wallMat = MakeMat("M_KitchenWall", new Color(0.93f, 0.87f, 0.76f));
        var floorMat = MakeMat("M_KitchenFloor", new Color(0.55f, 0.42f, 0.33f));

        Box("Floor", room, new Vector3(0, -0.05f, 0), new Vector3(RoomW, 0.1f, RoomD), floorMat);

        float hx = RoomW / 2f, hz = RoomD / 2f;
        Box("Wall_Back", room, new Vector3(0, WallH / 2, hz), new Vector3(RoomW + WallT, WallH, WallT), wallMat);
        Box("Wall_Left", room, new Vector3(-hx, WallH / 2, 0), new Vector3(WallT, WallH, RoomD), wallMat);
        Box("Wall_Right", room, new Vector3(hx, WallH / 2, 0), new Vector3(WallT, WallH, RoomD), wallMat);

        // Передня стіна з дверним прорізом (x від 1.1 до 2.5)
        float doorL = 1.1f, doorR = 2.5f, doorH = 2.2f;
        Box("Wall_Front_L", room, new Vector3((-hx + doorL) / 2f, WallH / 2, -hz), new Vector3(doorL + hx, WallH, WallT), wallMat);
        Box("Wall_Front_R", room, new Vector3((doorR + hx) / 2f, WallH / 2, -hz), new Vector3(hx - doorR, WallH, WallT), wallMat);
        Box("Wall_Front_Top", room, new Vector3((doorL + doorR) / 2f, (doorH + WallH) / 2f, -hz), new Vector3(doorR - doorL, WallH - doorH, WallT), wallMat);

        var lightGo = new GameObject("CeilingLight");
        lightGo.transform.SetParent(room, false);
        lightGo.transform.localPosition = new Vector3(0, WallH - 0.2f, 0);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 9f;
        l.intensity = 4f;
        l.color = new Color(1f, 0.92f, 0.8f);
        l.shadows = LightShadows.Soft;
    }

    // ---------------- Ряд тумб уздовж задньої стіни ----------------

    static void BuildCounterRow(out GameObject stove, out GameObject drawers, out GameObject doubleCounter)
    {
        stove = drawers = doubleCounter = null;
        var row = Group("BackCounters");

        string[] names =
        {
            "DEC_KitchenCounterSingle",
            "DEC_KitchenCounterFourDrawers",
            "DEC_KitchenCounterInductionStove",
            "DEC_KitchenCounterDouble",
            "DEC_KitchenCounterSingle",
        };

        float x = InnerLeft + 0.05f;
        foreach (var n in names)
        {
            var go = Spawn(n, row);
            if (!go) continue;
            var b = GetBounds(go);
            Place(go, new Vector3(x + b.size.x / 2f, 0f, InnerBack - b.size.z / 2f));
            x += b.size.x;

            bool isStove = n.Contains("Stove");
            Setup(go, isStove ? metal : wood, false);
            if (isStove) stove = go;
            else if (n.Contains("FourDrawers")) drawers = go;
            else if (n.Contains("Double")) doubleCounter = go;
        }

        var fridge = Spawn("DEC_Refrigerator", row);
        if (fridge)
        {
            var b = GetBounds(fridge);
            Place(fridge, new Vector3(x + 0.05f + b.size.x / 2f, 0f, InnerBack - b.size.z / 2f));
            Setup(fridge, metal, false);
        }

        CenterPivot(row);
    }

    // ---------------- Плита: олія, газ, рушники ----------------

    static void BuildStoveArea(GameObject stove, GameObject drawers, GameObject doubleCounter)
    {
        var g = Group("StoveArea");

        if (stove)
        {
            var sb = GetBounds(stove);

            // Сковорідка з олією на плиті — головна пастка сцени
            var pan = Spawn("PHY_NonStickPan", g);
            if (pan)
            {
                pan.name = "OilPan";
                Place(pan, new Vector3(sb.center.x, sb.max.y + 0.01f, sb.center.z));
                Setup(pan, oil, true, 1.5f);
            }

            // Рушники на стіні обабіч плити — вогонь лізе вгору
            var towelMat = MakeMat("M_Towel", new Color(0.85f, 0.25f, 0.2f));
            for (int side = -1; side <= 1; side += 2)
            {
                float tx = side < 0 ? sb.min.x - 0.15f : sb.max.x + 0.15f;
                var towel = Box(side < 0 ? "Towel_L" : "Towel_R", g,
                    new Vector3(tx, sb.max.y + 0.55f, InnerBack - 0.03f), new Vector3(0.35f, 0.7f, 0.03f), towelMat);
                Setup(towel, cloth, false);
            }

            // Газовий балон на підлозі перед плитою
            var can = Spawn("GasCan", g);
            if (can)
            {
                can.name = "GasCylinder";
                NormalizeHeight(can, 0.55f);
                Place(can, new Vector3(sb.min.x - 0.25f, 0f, sb.min.z - 0.35f));
                Setup(can, gas, true, 8f);
            }
        }

        // Пляшки олії на тумбі з шухлядами — їх можна схопити й кинути
        if (drawers)
        {
            var db = GetBounds(drawers);
            for (int i = 0; i < 2; i++)
            {
                var bottle = Spawn(i == 0 ? "Bottle1" : "Bottle2", g);
                if (!bottle) continue;
                bottle.name = "OilBottle_" + i;
                NormalizeHeight(bottle, 0.3f);
                Place(bottle, new Vector3(db.center.x - 0.12f + i * 0.24f, db.max.y + 0.01f, db.center.z));
                Setup(bottle, oil, true, 1f);
            }
        }

        if (doubleCounter)
        {
            var mb = GetBounds(doubleCounter);
            var micro = Spawn("DEC_Microwave", g);
            if (micro)
            {
                Place(micro, new Vector3(mb.center.x, mb.max.y + 0.01f, mb.center.z));
                Setup(micro, metal, false);
            }
        }

        var trash = Spawn("PHY_KitchenTrashCan", g);
        if (trash)
        {
            var b = GetBounds(trash);
            Place(trash, new Vector3(InnerRight - b.size.x / 2f - 0.1f, 0f, InnerBack - 1.0f));
            Setup(trash, cloth, true, 2f);
        }
    }

    // ---------------- Обідній стіл ----------------

    static void BuildDining()
    {
        var g = Group("Dining");
        var table = Spawn("PHY_DiningTable", g);
        if (!table) return;

        Vector3 c = new Vector3(0.4f, 0f, -0.3f);
        Place(table, c);
        Setup(table, wood, true);
        var tb = GetBounds(table);

        // Стільці: z = 0 — передом до -Z (стандарт для асетів), повертаємо до столу
        (Vector3 off, float yaw)[] chairs =
        {
            (new Vector3(tb.extents.x + 0.35f, 0, 0), 90f),
            (new Vector3(-tb.extents.x - 0.35f, 0, 0), -90f),
            (new Vector3(0, 0, tb.extents.z + 0.35f), 0f),
            (new Vector3(0, 0, -tb.extents.z - 0.35f), 180f),
        };
        foreach (var (off, yaw) in chairs)
        {
            var ch = Spawn("PHY_DiningChair", g, yaw);
            if (!ch) continue;
            Place(ch, new Vector3(tb.center.x, 0f, tb.center.z) + off);
            Setup(ch, wood, true);
        }

        // Посуд на столі — кидабельні дрібниці (кераміка не горить → metal)
        string[] items = { "PHY_CoffeeMug_EMPTY", "PHY_CeramicDinnerPlate", "PHY_CoffeeMug_EMPTY", "PHY_CeramicDinnerPlate" };
        for (int i = 0; i < items.Length; i++)
        {
            var it = Spawn(items[i], g);
            if (!it) continue;
            float ox = (i % 2 == 0 ? -1 : 1) * tb.extents.x * 0.45f;
            float oz = (i < 2 ? -1 : 1) * tb.extents.z * 0.35f;
            Place(it, new Vector3(tb.center.x + ox, tb.max.y + 0.01f, tb.center.z + oz));
            Setup(it, metal, true);
        }
    }

    // ---------------- Кути: коробки, диван, полиця ----------------

    static void BuildCorners()
    {
        // Стос коробок у лівому передньому куті — швидко горять
        var boxes = Group("Boxes");
        Vector3 basePos = new Vector3(InnerLeft + 0.45f, 0f, -RoomD / 2f + 0.6f);
        float y = 0f;
        for (int i = 0; i < 3; i++)
        {
            var bx = Spawn("PHY_CardboardBox_CLOSED", boxes, i * 15f);
            if (!bx) continue;
            Place(bx, new Vector3(basePos.x, y, basePos.z));
            y = GetBounds(bx).max.y + 0.01f;
            Setup(bx, cloth, true, 1f);
        }
        for (int i = 0; i < 2; i++)
        {
            var bx = Spawn("PHY_CardboardBox_OPENED", boxes, 30f * i);
            if (!bx) continue;
            Place(bx, basePos + new Vector3(0.7f, 0f, 0.1f + i * 0.6f));
            Setup(bx, cloth, true, 1f);
        }

        // Диван біля лівої стіни, передом до кімнати
        var sofa = Spawn("PHY_SofaThreeSeats", Group("Sofa"), -90f);
        if (sofa)
        {
            var b = GetBounds(sofa);
            Place(sofa, new Vector3(InnerLeft + b.size.x / 2f + 0.05f, 0f, 0.4f));
            Setup(sofa, cloth, true);

            var pillow = Spawn("PHY_SofaPilow", sofa.transform.parent);
            if (pillow)
            {
                Place(pillow, new Vector3(b.center.x + 0.1f, b.min.y + b.size.y * 0.5f, b.center.z + 0.4f));
                Setup(pillow, cloth, true, 0.5f);
            }
        }

        // Книжкова полиця біля правої стіни
        var shelf = Spawn("Bookshelf", Group("Shelf"), 90f);
        if (shelf)
        {
            NormalizeHeight(shelf, 1.8f);
            var b = GetBounds(shelf);
            Place(shelf, new Vector3(InnerRight - b.size.x / 2f - 0.05f, 0f, -0.3f));
            Setup(shelf, wood, false);
        }
    }

    // ---------------- Гравець і старі тестові об'єкти ----------------

    static void PlacePlayer()
    {
        var pc = Object.FindAnyObjectByType<SimpleFPSController>();
        if (!pc) return;
        Undo.RecordObject(pc.transform, "Move player");
        pc.transform.position = new Vector3(1.8f, 1.05f, -1.9f);
        pc.transform.rotation = Quaternion.Euler(0f, -20f, 0f);
    }

    static void DisableOldTestObjects()
    {
        foreach (var f in Object.FindObjectsByType<Flammable>(FindObjectsInactive.Exclude))
        {
            if (f.GetComponent<PlayerFire>()) continue;
            if (f.transform.IsChildOf(root)) continue;
            Undo.RecordObject(f.gameObject, "Disable test object");
            f.gameObject.SetActive(false);
        }
    }

    // ---------------- Допоміжне ----------------

    static Transform Group(string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root, false);
        return t;
    }

    static GameObject Spawn(string prefabName, Transform parent, float yaw = 0f)
    {
        string path = null;
        foreach (var guid in AssetDatabase.FindAssets(prefabName + " t:Prefab"))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(p) == prefabName) { path = p; break; }
        }
        if (path == null)
        {
            if (!missing.Contains(prefabName)) missing.Add(prefabName);
            return null;
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        return go;
    }

    static Bounds GetBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        bool has = false;
        var b = new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in rs)
        {
            if (r is ParticleSystemRenderer) continue;
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    /// Ставить об'єкт так, щоб центр його нижньої грані був у bottomCenter
    static void Place(GameObject go, Vector3 bottomCenter)
    {
        var b = GetBounds(go);
        go.transform.position += bottomCenter - new Vector3(b.center.x, b.min.y, b.center.z);
    }

    static void NormalizeHeight(GameObject go, float height)
    {
        var b = GetBounds(go);
        if (b.size.y > 0.001f) go.transform.localScale *= height / b.size.y;
    }

    static void CenterPivot(Transform group)
    {
        if (group.childCount == 0) return;
        bool has = false;
        var b = new Bounds();
        foreach (Transform c in group)
        {
            var cb = GetBounds(c.gameObject);
            if (!has) { b = cb; has = true; } else b.Encapsulate(cb);
        }
        var children = new List<(Transform t, Vector3 p)>();
        foreach (Transform c in group) children.Add((c, c.position));
        group.position = new Vector3(b.center.x, 0f, b.center.z);
        foreach (var (t, p) in children) t.position = p;
    }

    static void Setup(GameObject go, FireMaterial fm, bool dynamic, float mass = -1f)
    {
        if (go.GetComponentsInChildren<Collider>().Length == 0) FitBox(go);

        var rb = go.GetComponent<Rigidbody>();
        if (dynamic)
        {
            if (!rb) rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = false;
            if (mass > 0f) rb.mass = mass;
        }
        else if (rb) rb.isKinematic = true;

        var f = go.GetComponent<Flammable>();
        if (!f) f = go.AddComponent<Flammable>();
        f.material = fm;
        if (!go.GetComponent<FlammableVisuals>()) go.AddComponent<FlammableVisuals>();

        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh) meshPaths.Add(AssetDatabase.GetAssetPath(mf.sharedMesh));
    }

    static void FitBox(GameObject go)
    {
        var b = GetBounds(go);
        var t = go.transform;
        var bc = go.AddComponent<BoxCollider>();
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) == 0 ? b.min.x : b.max.x,
                (i & 2) == 0 ? b.min.y : b.max.y,
                (i & 4) == 0 ? b.min.z : b.max.z);
            var p = t.InverseTransformPoint(corner);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        bc.center = (min + max) / 2f;
        bc.size = max - min;
    }

    static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material MakeMat(string name, Color color)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/Data", "Kitchen");
        string path = $"{MatFolder}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static FireMaterial LoadFM(string name) =>
        AssetDatabase.LoadAssetAtPath<FireMaterial>($"Assets/Data/Fire/{name}.asset");

    /// Read/Write на моделях — щоб вогонь народжувався на поверхні меша, а не "коробкою"
    static void MakeMeshesReadable()
    {
        foreach (var path in meshPaths)
        {
            if (string.IsNullOrEmpty(path)) continue;
            if (AssetImporter.GetAtPath(path) is ModelImporter mi && !mi.isReadable)
            {
                mi.isReadable = true;
                mi.SaveAndReimport();
            }
        }
    }
}
