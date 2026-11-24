using System.Collections.Generic;
using UnityEngine;

/// Обгортка над префабом вогню з паку (кілька систем частинок).
///
/// Два режими, вибираються автоматично за префабом:
///  • Box  — прості білборд-паки (RomanCHACORNAC): форму кожного емітера замінюємо на коробку
///           розміром з предмет, а частоту множимо на площу.
///  • Keep — авторські ефекти з меш-частинками / конусами (Hun0FX): форму НЕ чіпаємо, бо тоді
///           розвалюється задуманий силует. Натомість масштабуємо весь ефект під предмет,
///           а довгі предмети (стіл, полиця) накриваємо кількома копіями вздовж довгої осі.
/// В обох режимах інтенсивність (0..1) керує частотою кожної системи від її власної базової.
public class PackFire
{
    public Transform Root { get; private set; }
    public bool KeepShapes { get; private set; }
    /// У префабі є власний шар диму — тоді наш дим під час горіння приглушуємо, щоб не було подвійного
    public bool HasSmoke { get; private set; }

    readonly List<ParticleSystem> systems = new List<ParticleSystem>();
    readonly List<float> baseRates = new List<float>();
    readonly List<Transform> tiles = new List<Transform>();
    float area = 1f;
    float tileScale = 1f;

    public static PackFire Create(GameObject prefab, Transform parent, Vector3 boxSize, float area,
                                  float scale = 1f, bool worldSpace = true, int layer = -1)
    {
        var pf = new PackFire();
        pf.Root = new GameObject("PackFire").transform;
        pf.Root.SetParent(parent, false);
        pf.KeepShapes = NeedsKeepShapes(prefab);

        if (pf.KeepShapes) pf.BuildKeep(prefab, boxSize, worldSpace);
        else pf.BuildBox(prefab, boxSize, area, scale, worldSpace);

        if (layer >= 0)
            foreach (var t in pf.Root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        return pf;
    }

    // ---------- Box: старий режим ----------

    void BuildBox(GameObject prefab, Vector3 boxSize, float a, float scale, bool worldSpace)
    {
        area = a;
        var inst = Spawn(prefab);
        inst.localScale = Vector3.one * scale;
        foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true))
        {
            Register(ps, worldSpace);
            var main = ps.main;
            main.maxParticles = Mathf.CeilToInt(main.maxParticles * Mathf.Max(1f, area) * 1.5f);
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = Vector3.zero;
            shape.rotation = Vector3.zero;
            shape.scale = boxSize / Mathf.Max(0.01f, scale);
        }
    }

    // ---------- Keep: авторська форма, масштаб + плитки ----------

    void BuildKeep(GameObject prefab, Vector3 boxSize, bool worldSpace)
    {
        area = 1f; // густину дає кількість копій, а не множник частоти
        float lx = Mathf.Max(0.05f, boxSize.x), lz = Mathf.Max(0.05f, boxSize.z);
        bool alongX = lx >= lz;
        float longSide = alongX ? lx : lz, shortSide = alongX ? lz : lx;

        // Скільки копій: довжину ділимо на ширину, але не більше 4 (продуктивність WebGL)
        int n = Mathf.Clamp(Mathf.RoundToInt(longSide / shortSide), 1, 4);
        float tileSize = Mathf.Max(shortSide, longSide / n);

        var fs = FireSystem.Instance;
        float userMul = fs ? fs.packFireSize : 1f;
        tileScale = tileSize / Footprint(prefab) * userMul;

        for (int i = 0; i < n; i++)
        {
            var inst = Spawn(prefab);
            float t = n == 1 ? 0f : (i / (float)(n - 1) - 0.5f) * (longSide - tileSize);
            inst.localPosition = alongX ? new Vector3(t, 0f, 0f) : new Vector3(0f, 0f, t);
            inst.localScale = Vector3.one * tileScale;
            tiles.Add(inst);
            foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true))
            {
                Register(ps, worldSpace);
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy; // інакше масштаб кореня ігнорується
            }
        }
    }

    Transform Spawn(GameObject prefab)
    {
        var inst = Object.Instantiate(prefab, Root).transform;
        inst.localPosition = Vector3.zero;
        inst.localRotation = Quaternion.identity;
        // Контролер паку в OnEnable скидає масштаб на свій — керуємо самі
        foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb.GetType().Name == "HunFXController") mb.enabled = false;
        return inst;
    }

    void Register(ParticleSystem ps, bool worldSpace)
    {
        var em = ps.emission;
        if (ps.name.ToLowerInvariant().Contains("smoke")) HasSmoke = true;
        systems.Add(ps);
        baseRates.Add(em.rateOverTimeMultiplier);
        em.rateOverTimeMultiplier = 0f;
        // Префаб грає сам при появі, а burst-и (разові викиди на кожному циклі) множником частоти
        // не вимикаються — тому система має бути зупинена, поки предмет не горить
        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
    }

    /// Чи потрібно зберігати форму емітерів: є меш-частинки або контролер Hun0FX
    static bool NeedsKeepShapes(GameObject prefab)
    {
        foreach (var mb in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb && mb.GetType().Name == "HunFXController") return true;
        foreach (var r in prefab.GetComponentsInChildren<ParticleSystemRenderer>(true))
            if (r.renderMode == ParticleSystemRenderMode.Mesh) return true;
        return false;
    }

    /// Приблизна ширина ефекту при масштабі 1 (м): за радіусом емітерів і розміром язиків.
    /// Іскри й дим не враховуємо — вони розлітаються далеко за межі самого вогню.
    static float Footprint(GameObject prefab)
    {
        float w = 0f;
        foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
        {
            string n = ps.name.ToLowerInvariant();
            if (n.Contains("ember") || n.Contains("smoke") || n.Contains("spark")) continue;
            var shape = ps.shape;
            if (shape.enabled) w = Mathf.Max(w, shape.radius * 2f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r && r.renderMode != ParticleSystemRenderMode.Mesh)
                w = Mathf.Max(w, ps.main.startSize.constantMax * 0.6f);
        }
        return Mathf.Clamp(w, 0.3f, 6f);
    }

    /// k: 0 — не горить, 1 — повна інтенсивність
    public void SetIntensity(float k)
    {
        float m = k * area;
        for (int i = 0; i < systems.Count; i++)
        {
            if (!systems[i]) continue;
            var ps = systems[i];
            var em = ps.emission;
            em.rateOverTimeMultiplier = baseRates[i] * m;
            if (m > 0f) { if (!ps.isEmitting) ps.Play(false); }
            else if (ps.isEmitting) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting); // догорають, нові не з'являються
        }
        // У Keep-режимі вогонь ще й росте з інтенсивністю — розгоряння видно по висоті
        if (KeepShapes && k > 0f)
        {
            float s = tileScale * (0.55f + 0.45f * Mathf.Clamp01(k));
            foreach (var t in tiles) if (t) t.localScale = Vector3.one * s;
        }
    }

    /// Ставить у світову позицію; язики завжди вгору
    public void Place(Vector3 worldPos)
    {
        if (Root) Root.SetPositionAndRotation(worldPos, Quaternion.identity);
    }
}
