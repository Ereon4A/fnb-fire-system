using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Tools → Fire → Create VFX Prefabs
/// Генерує префаби частинок (вогонь, дим, пара, вибух, вода, піна) на URP Particles/Unlit
/// і одразу прописує їх у FireSystem на відкритій сцені.
public static class FireVfxBuilder
{
    const string Root = "Assets/Prefabs";
    const string Folder = "Assets/Prefabs/VFX";

    [MenuItem("Tools/Fire/Create VFX Prefabs")]
    static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets", "Prefabs");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Root, "VFX");

        var tex = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
        var flameTex = GenerateFlameSheet();
        var smokeTex = GenerateSmokePuff();

        var additive = CreateMaterial("M_FireAdditive", tex, true);       // іскри, вибух
        var flameMat = CreateMaterial("M_Flame", flameTex, false);        // полум'я (flipbook 4×4), звичайне змішування — видно на світлому фоні
        var alpha = CreateMaterial("M_SmokeAlpha", smokeTex, false);      // дим, пара
        var dropMat = CreateMaterial("M_Droplet", tex, false);            // вода, піна

        var fire = Save(BuildFire(flameMat, additive), "VFX_Fire");
        var smoke = Save(BuildSmoke(alpha, "VFX_Smoke", new Color(0.32f, 0.31f, 0.3f, 0.6f), 2.2f, 3.6f, 0.8f, 1.4f), "VFX_Smoke");
        var steam = Save(BuildSmoke(alpha, "VFX_Steam", new Color(0.97f, 0.97f, 1f, 0.7f), 1.0f, 1.8f, 0.45f, 0.9f), "VFX_Steam");
        var explosion = Save(BuildExplosion(additive, alpha), "VFX_Explosion");
        var water = Save(BuildWater(dropMat, alpha), "VFX_Water");
        var ribbonMat = CreateRibbonMaterial();
        var foam = Save(BuildFoam(alpha), "VFX_Foam");
        var sootMat = CreateMaterial("M_Soot", smokeTex, false);
        sootMat.SetColor("_BaseColor", new Color(0.03f, 0.025f, 0.02f, 0.85f));
        var soot = Save(BuildSoot(sootMat), "VFX_Soot");
        var charOverlay = CreateCharOverlay();

        var fs = Object.FindAnyObjectByType<FireSystem>();
        if (fs)
        {
            Undo.RecordObject(fs, "Assign Fire VFX");
            fs.fireVfx = fire.GetComponent<ParticleSystem>();
            fs.smokeVfx = smoke.GetComponent<ParticleSystem>();
            fs.steamVfx = steam.GetComponent<ParticleSystem>();
            fs.explosionVfx = explosion;
            fs.waterVfx = water.GetComponent<ParticleSystem>();
            fs.foamVfx = foam.GetComponent<ParticleSystem>();
            fs.sootDecal = soot;
            fs.charOverlay = charOverlay;
            fs.waterRibbonMat = null; // стрічку вимкнено: не вписалась у стиль, лишаємо краплі
            if (!fs.fireVfxPrefab) fs.fireVfxPrefab = FindPackFire(); // вибраний вручну пак не затираємо
            EditorUtility.SetDirty(fs);
            EditorSceneManager.MarkSceneDirty(fs.gameObject.scene);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Fire VFX створено в {Folder}" + (fs ? " і прописано у FireSystem" : ". FireSystem на сцені не знайдено — признач вручну"));
    }

    // ---------- Матеріали ----------

    static Material CreateMaterial(string name, Texture2D tex, bool additive)
    {
        string path = $"{Folder}/{name}.mat";
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.shader = shader;

        if (tex) mat.SetTexture("_BaseMap", tex);
        mat.SetFloat("_Surface", 1f);                     // Transparent
        mat.SetFloat("_Blend", additive ? 2f : 0f);       // 2 = Additive, 0 = Alpha
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ---------- Системи ----------

    static ParticleSystem NewSystem(string name, Material mat, out GameObject go)
    {
        go = new GameObject(name);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;

        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World; // кинутий предмет лишає слід
        main.startSpeed = 0f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = Vector3.one;
        return ps;
    }

    static void Rise(ParticleSystem ps, float min, float max)
    {
        var v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
        v.y = new ParticleSystem.MinMaxCurve(min, max);
        v.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
    }

    static Gradient Grad(params (float t, Color c)[] keys)
    {
        var g = new Gradient();
        var ck = new GradientColorKey[keys.Length];
        var ak = new GradientAlphaKey[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            ck[i] = new GradientColorKey(keys[i].c, keys[i].t);
            ak[i] = new GradientAlphaKey(keys[i].c.a, keys[i].t);
        }
        g.SetKeys(ck, ak);
        return g;
    }

    static GameObject BuildFire(Material flameMat, Material sparkMat)
    {
        var ps = NewSystem("VFX_Fire", flameMat, out var go);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f); // язики стоять вертикально
        main.startColor = Color.white; // кольори — в текстурі
        main.maxParticles = 300;

        var em = ps.emission;
        em.rateOverTime = 0f;

        Rise(ps, 0.8f, 1.6f);

        // Кожна частинка програє свій "язик" із атласу, стартуючи з випадкового кадру
        var tsa = ps.textureSheetAnimation;
        tsa.enabled = true;
        tsa.mode = ParticleSystemAnimationMode.Grid;
        tsa.numTilesX = 4;
        tsa.numTilesY = 4;
        tsa.animation = ParticleSystemAnimationType.WholeSheet;
        tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
        tsa.cycleCount = 1;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 1f, 1f, 0f)),
            (0.08f, new Color(1f, 1f, 1f, 1f)),
            (0.7f, new Color(1f, 1f, 1f, 1f)),
            (1f, new Color(1f, 0.75f, 0.55f, 0f))));

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.5f)));

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.3f;
        noise.frequency = 1.2f;
        noise.scrollSpeed = 1.5f;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sortingFudge = 0f;
        r.maxParticleSize = 2f;

        // Іскри — sub-emitter: частина язиків полум'я викидає жарину, що летить угору
        var sparks = NewSystem("Sparks", sparkMat, out var sparksGo);
        sparksGo.transform.SetParent(go.transform, false);
        var sm = sparks.main;
        sm.loop = true;
        sm.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        sm.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        sm.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
        sm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.5f, 0.1f));
        sm.gravityModifier = -0.15f;
        sm.maxParticles = 200;
        var se = sparks.emission;
        se.rateOverTime = 0f;
        se.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)1) });
        var ss = sparks.shape;
        ss.enabled = false;
        Rise(sparks, 0.5f, 1.2f);
        var sn = sparks.noise;
        sn.enabled = true;
        sn.strength = 0.8f;
        sn.frequency = 2f;
        var sc = sparks.colorOverLifetime;
        sc.enabled = true;
        sc.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 1f, 1f, 1f)),
            (0.7f, new Color(1f, 0.6f, 0.2f, 1f)),
            (1f, new Color(1f, 0.3f, 0f, 0f))));
        var sr = sparksGo.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.Stretch;
        sr.velocityScale = 0.05f;
        sr.lengthScale = 1f;

        // Жар — великі м'які адитивні плями під язиками: "склеюють" їх у суцільне вогнище
        var glow = NewSystem("Glow", sparkMat, out var glowGo);
        glowGo.transform.SetParent(go.transform, false);
        var gm = glow.main;
        gm.loop = true;
        gm.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
        gm.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.5f);
        gm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f, 0.22f), new Color(1f, 0.35f, 0.05f, 0.15f));
        gm.maxParticles = 150;
        var ge = glow.emission;
        ge.rateOverTime = 0f;
        ge.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)1) });
        var gs = glow.shape;
        gs.enabled = false;
        Rise(glow, 0.2f, 0.5f);
        var gc = glow.colorOverLifetime;
        gc.enabled = true;
        gc.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 1f, 1f, 0f)),
            (0.3f, new Color(1f, 1f, 1f, 1f)),
            (1f, new Color(1f, 1f, 1f, 0f))));
        glowGo.GetComponent<ParticleSystemRenderer>().sortingFudge = 2f; // позаду язиків

        var sub = ps.subEmitters;
        sub.enabled = true;
        sub.AddSubEmitter(sparks, ParticleSystemSubEmitterType.Birth, ParticleSystemSubEmitterProperties.InheritNothing, 0.08f);
        sub.AddSubEmitter(glow, ParticleSystemSubEmitterType.Birth, ParticleSystemSubEmitterProperties.InheritNothing, 0.35f);

        return go;
    }

    // ---------- Процедурні текстури ----------

    /// smoothstep як у шейдерах: 0 при x<=e0, 1 при x>=e1.
    /// (Mathf.SmoothStep — це інше: інтерполяція МІЖ e0 і e1.)
    static float SS(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / (e1 - e0));
        return t * t * (3f - 2f * t);
    }

    static float Fbm(float x, float y)
    {
        float v = 0f, a = 0.5f, f = 1f;
        for (int o = 0; o < 4; o++)
        {
            v += a * Mathf.PerlinNoise(x * f + 31.7f * o, y * f + 17.3f * o);
            f *= 2f;
            a *= 0.5f;
        }
        return v / 0.9375f;
    }

    /// Атлас 4×4 кадрів язиків полум'я 128px: біле ядро → жовте → помаранчеве → червоний край
    static Texture2D GenerateFlameSheet()
    {
        const int tile = 128, tiles = 4, sizePx = tile * tiles;
        var tex = new Texture2D(sizePx, sizePx, TextureFormat.RGBA32, false);
        var px = new Color[sizePx * sizePx];

        for (int f = 0; f < tiles * tiles; f++)
        {
            int tx = f % tiles;
            int ty = tiles - 1 - f / tiles; // кадр 0 — верхній лівий (як читає Texture Sheet Animation)
            float t = f / 16f;
            float phase = f * 0.9f;

            for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
            {
                float u = (x + 0.5f) / tile;
                float v = (y + 0.5f) / tile; // 0 = низ, 1 = верх

                // Toon-стиль як у трейлері: тверді краї, три плоскі кольорові смуги
                float sway = 0.09f * Mathf.Sin(v * 4f + phase) * v;
                float width = 0.4f * Mathf.Pow(1f - v, 0.8f) + 0.03f;
                float n = Fbm(u * 2.5f + phase, v * 3f - t * 4f);
                float d = Mathf.Abs(u - 0.5f - sway) / width;

                float flame = 1f - d + (n - 0.5f) * 0.6f * (0.3f + v);
                flame *= SS(0f, 0.1f, v);
                flame *= 1f - SS(0.6f, 1f, v + (n - 0.5f) * 0.35f);
                flame = Mathf.Clamp01(flame);

                float a = SS(0.16f, 0.22f, flame);
                float heat = flame - v * 0.25f;
                Color c = heat > 0.62f ? new Color(1f, 0.96f, 0.72f)
                        : heat > 0.38f ? new Color(1f, 0.78f, 0.2f)
                        : new Color(1f, 0.47f, 0.08f);
                c.a = a;
                px[(ty * tile + y) * sizePx + tx * tile + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return SaveTexture(tex, "T_FlameSheet");
    }

    /// Клуб диму з рваними краями (білий — колір задає частинка)
    static Texture2D GenerateSmokePuff()
    {
        const int sizePx = 128;
        var tex = new Texture2D(sizePx, sizePx, TextureFormat.RGBA32, false);
        var px = new Color[sizePx * sizePx];
        for (int y = 0; y < sizePx; y++)
        for (int x = 0; x < sizePx; x++)
        {
            float u = (x + 0.5f) / sizePx - 0.5f, v = (y + 0.5f) / sizePx - 0.5f;
            float r = Mathf.Sqrt(u * u + v * v) * 2f;
            float n = Fbm(u * 4f + 5f, v * 4f + 9f);
            float a = 1f - SS(0.35f, 1f, r + (n - 0.5f) * 0.6f);
            a *= 0.55f + 0.45f * n;
            float shade = 0.75f + 0.25f * n;
            px[y * sizePx + x] = new Color(shade, shade, shade, Mathf.Clamp01(a));
        }
        tex.SetPixels(px);
        tex.Apply();
        return SaveTexture(tex, "T_SmokePuff");
    }

    /// Мультяшна стрічка води: блакитна, зі світлою смугою по центру й "потоками" вздовж
    static Material CreateRibbonMaterial()
    {
        const int W = 128, H = 32;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var px = new Color[W * H];
        var baseC = new Color(0.45f, 0.82f, 0.92f);
        var light = new Color(0.82f, 0.97f, 1f);
        var dark = new Color(0.3f, 0.62f, 0.8f);
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float v = (y + 0.5f) / H, u = (x + 0.5f) / W;
            float across = Mathf.Abs(v - 0.5f) * 2f; // 0 центр, 1 край
            float n = Fbm(u * 6f, v * 2f);
            Color c = across < 0.25f + (n - 0.5f) * 0.25f ? light : across > 0.8f ? dark : baseC;
            // поздовжні білі "штрихи" течії
            if (Mathf.Abs(Mathf.Sin((u * 6f + n) * Mathf.PI)) > 0.97f && across < 0.6f) c = Color.white;
            c.a = 1f - SS(0.9f, 1f, across);
            px[y * W + x] = c;
        }
        tex.SetPixels(px);
        tex.Apply();
        tex = SaveTexture(tex, "T_WaterRibbon");
        var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
        ti.wrapModeU = TextureWrapMode.Repeat;
        ti.wrapModeV = TextureWrapMode.Clamp;
        ti.SaveAndReimport();
        tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(tex));

        string path = $"{Folder}/M_WaterRibbon.mat";
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    /// Вогонь з паку "Fully Opaque Fire" (RomanCHACORNAC), якщо імпортований
    static GameObject FindPackFire()
    {
        foreach (var guid in AssetDatabase.FindAssets("VFX_Fire t:Prefab"))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.Contains("RomanCHACORNAC")) return AssetDatabase.LoadAssetAtPath<GameObject>(p);
        }
        return null;
    }

    static Texture2D SaveTexture(Texture2D tex, string name)
    {
        string folder = Folder + "/Textures";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Folder, "Textures");
        string path = $"{folder}/{name}.png";
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Default;
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.mipmapEnabled = true;
        ti.sRGBTexture = true;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static GameObject BuildSmoke(Material mat, string name, Color color, float lifeMin, float lifeMax, float sizeMin, float sizeMax)
    {
        var ps = NewSystem(name, mat, out var go);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = color;
        main.maxParticles = 300;

        var em = ps.emission;
        em.rateOverTime = 0f;

        Rise(ps, 0.6f, 1.3f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 1f, 1f, 0f)),
            (0.2f, new Color(1f, 1f, 1f, 1f)),
            (1f, new Color(1f, 1f, 1f, 0f))));

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2f));

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);

        go.GetComponent<ParticleSystemRenderer>().sortingFudge = 10f; // дим за вогнем
        return go;
    }

    static GameObject BuildExplosion(Material additive, Material alpha)
    {
        // Корінь — дим (живе найдовше і знищує весь префаб), дочірній — вогняна куля
        var smoke = NewSystem("VFX_Explosion", alpha, out var root);
        var sm = smoke.main;
        sm.loop = false;
        sm.duration = 1f;
        sm.playOnAwake = true;
        sm.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
        sm.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
        sm.startSize = new ParticleSystem.MinMaxCurve(1f, 2f);
        sm.startColor = new Color(0.1f, 0.1f, 0.1f, 0.7f);
        sm.stopAction = ParticleSystemStopAction.Destroy;
        var se = smoke.emission;
        se.rateOverTime = 0f;
        se.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)25) });
        var ss = smoke.shape;
        ss.shapeType = ParticleSystemShapeType.Sphere;
        ss.radius = 0.5f;
        var sc = smoke.colorOverLifetime;
        sc.enabled = true;
        sc.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 1f, 1f, 1f)),
            (1f, new Color(1f, 1f, 1f, 0f))));
        var ssz = smoke.sizeOverLifetime;
        ssz.enabled = true;
        ssz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 2f));
        root.GetComponent<ParticleSystemRenderer>().sortingFudge = 10f;

        var fire = NewSystem("Fireball", additive, out var fireGo);
        fireGo.transform.SetParent(root.transform, false);
        var fm = fire.main;
        fm.loop = false;
        fm.duration = 0.5f;
        fm.playOnAwake = true;
        fm.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
        fm.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
        fm.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        fm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.5f), new Color(1f, 0.45f, 0.1f));
        var fe = fire.emission;
        fe.rateOverTime = 0f;
        fe.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)80) });
        var fs = fire.shape;
        fs.shapeType = ParticleSystemShapeType.Sphere;
        fs.radius = 0.3f;
        var fc = fire.colorOverLifetime;
        fc.enabled = true;
        fc.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 0.95f, 0.6f, 1f)),
            (0.4f, new Color(1f, 0.5f, 0.1f, 0.9f)),
            (1f, new Color(0.3f, 0.05f, 0f, 0f))));
        var fsz = fire.sizeOverLifetime;
        fsz.enabled = true;
        fsz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var limit = fire.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 1.5f;
        limit.dampen = 0.15f;

        return root;
    }

    static GameObject BuildWater(Material mat, Material splashMat = null)
    {
        // Як у трейлері: товстий яскраво-блакитний струмінь, біла піна в місці удару
        var ps = NewSystem("VFX_Water", mat, out var go);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(14f, 16f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.3f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 0.78f, 1f, 0.9f), new Color(0.7f, 0.9f, 1f, 0.9f));
        main.gravityModifier = 1f;
        main.maxParticles = 1000;

        var em = ps.emission;
        em.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone; // летить уздовж +Z
        shape.angle = 1.5f;
        shape.radius = 0.02f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.15f), new Keyframe(0.05f, 1f), new Keyframe(1f, 1.4f))); // тонкий біля брандспойта, далі розширюється

        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.quality = ParticleSystemCollisionQuality.High;
        col.dampen = 0.6f;
        col.bounce = 0.15f;
        col.lifetimeLoss = 0.5f;
        col.sendCollisionMessages = true;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.025f; // короткий хвіст: смуга тягнеться НАЗАД, довга — "вода до брандспойта"
        r.lengthScale = 1f;
        r.sortingFudge = 5f;

        // Бризки білої піни — на кожне зіткнення
        var splash = NewSystem("Splash", splashMat ? splashMat : mat, out var splashGo);
        splashGo.transform.SetParent(go.transform, false);
        var sm = splash.main;
        sm.loop = true;
        sm.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
        sm.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
        sm.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.32f);
        sm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.62f, 0.9f, 0.95f, 1f), new Color(0.92f, 0.98f, 1f, 1f));
        sm.gravityModifier = 1.2f;
        sm.maxParticles = 400;
        var se = splash.emission;
        se.rateOverTime = 0f;
        se.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)2, (short)3) });
        var ssh = splash.shape;
        ssh.shapeType = ParticleSystemShapeType.Hemisphere;
        ssh.radius = 0.05f;
        var sc = splash.colorOverLifetime;
        sc.enabled = true;
        sc.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 1f, 1f, 1f)),
            (1f, new Color(1f, 1f, 1f, 0f))));
        splashGo.GetComponent<ParticleSystemRenderer>().sortingFudge = 4f;

        var sub = ps.subEmitters;
        sub.enabled = true;
        sub.AddSubEmitter(splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing, 0.35f);
        return go;
    }

    static GameObject BuildFoam(Material mat)
    {
        var ps = NewSystem("VFX_Foam", mat, out var go);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.35f);
        main.startColor = new Color(0.95f, 0.97f, 1f, 0.75f);
        main.gravityModifier = 0.15f;
        main.maxParticles = 600;

        var em = ps.emission;
        em.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone; // ширший конус — хмара, а не струмінь
        shape.angle = 10f;
        shape.radius = 0.05f;

        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.quality = ParticleSystemCollisionQuality.High;
        col.dampen = 0.8f;
        col.bounce = 0.05f;
        col.lifetimeLoss = 0.6f;
        col.sendCollisionMessages = true;

        var c = ps.colorOverLifetime;
        c.enabled = true;
        c.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 1f, 1f, 1f)),
            (0.7f, new Color(1f, 1f, 1f, 0.7f)),
            (1f, new Color(1f, 1f, 1f, 0f))));

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.5f));

        go.GetComponent<ParticleSystemRenderer>().sortingFudge = 5f;
        return go;
    }

    static Material CreateCharOverlay()
    {
        string path = $"{Folder}/M_CharOverlay.mat";
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.shader = shader;

        mat.SetColor("_BaseColor", new Color(0.02f, 0.015f, 0.01f, 0f));
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent - 10; // раніше за частинки
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static GameObject BuildSoot(Material mat)
    {
        // Корінь: Y — нормаль поверхні. Дочірній quad лежить у площині XZ
        var root = new GameObject("VFX_Soot");
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(quad.GetComponent<Collider>());
        quad.name = "Decal";
        quad.transform.SetParent(root.transform, false);
        quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var r = quad.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return root;
    }

    static GameObject Save(GameObject go, string name)
    {
        string path = $"{Folder}/{name}.prefab";
        var asset = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return asset;
    }
}
