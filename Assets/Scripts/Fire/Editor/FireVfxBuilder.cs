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
        var additive = CreateMaterial("M_FireAdditive", tex, true);
        var alpha = CreateMaterial("M_SmokeAlpha", tex, false);

        var fire = Save(BuildFire(additive), "VFX_Fire");
        var smoke = Save(BuildSmoke(alpha, "VFX_Smoke", new Color(0.12f, 0.12f, 0.12f, 0.55f), 2f, 3.5f, 0.6f, 1.2f), "VFX_Smoke");
        var steam = Save(BuildSmoke(alpha, "VFX_Steam", new Color(0.95f, 0.95f, 1f, 0.45f), 0.8f, 1.4f, 0.25f, 0.5f), "VFX_Steam");
        var explosion = Save(BuildExplosion(additive, alpha), "VFX_Explosion");
        var water = Save(BuildWater(alpha), "VFX_Water");
        var foam = Save(BuildFoam(alpha), "VFX_Foam");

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

    static GameObject BuildFire(Material mat)
    {
        var ps = NewSystem("VFX_Fire", mat, out var go);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.5f, 0.1f));
        main.maxParticles = 400;

        var em = ps.emission;
        em.rateOverTime = 0f;

        Rise(ps, 1f, 2f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(Grad(
            (0f, new Color(1f, 0.9f, 0.5f, 0f)),
            (0.15f, new Color(1f, 0.65f, 0.15f, 1f)),
            (0.6f, new Color(0.9f, 0.25f, 0.05f, 0.6f)),
            (1f, new Color(0.3f, 0.05f, 0f, 0f))));

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.4f;
        noise.frequency = 1.5f;
        noise.scrollSpeed = 1f;

        go.GetComponent<ParticleSystemRenderer>().sortingFudge = 0f;
        return go;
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

    static GameObject BuildWater(Material mat)
    {
        var ps = NewSystem("VFX_Water", mat, out var go);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(14f, 17f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.18f);
        main.startColor = new Color(0.65f, 0.82f, 1f, 0.8f);
        main.gravityModifier = 1f;
        main.maxParticles = 800;

        var em = ps.emission;
        em.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone; // летить уздовж +Z
        shape.angle = 2.5f;
        shape.radius = 0.03f;

        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.quality = ParticleSystemCollisionQuality.High;
        col.dampen = 0.6f;
        col.bounce = 0.15f;
        col.lifetimeLoss = 0.4f;
        col.sendCollisionMessages = true;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; // струмінь, а не крапки
        r.velocityScale = 0.04f;
        r.lengthScale = 1.5f;
        r.sortingFudge = 5f;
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

    static GameObject Save(GameObject go, string name)
    {
        string path = $"{Folder}/{name}.prefab";
        var asset = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return asset;
    }
}
