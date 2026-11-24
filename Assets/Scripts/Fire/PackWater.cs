using System.Collections.Generic;
using UnityEngine;

/// Вода з паку (NamuFX Stylized Water Effects).
///
/// Ідея та сама, що з вогнем і димом: ВИГЛЯД беремо з паку, ПОВЕДІНКУ лишаємо свою.
/// Струмінь: беремо з префаба паку одну систему частинок (краплі) — з її матеріалом, фліпбуком,
/// кольором і custom data для шейдера, — а все, що впливає на гру (швидкість, гравітація,
/// форма струменя, зіткнення, що гасять вогонь), копіюємо з нашого VFX_Water.
/// Бризки: префаб паку програється в точці влучання, з пулу (без Instantiate щокадру).
public static class PackWater
{
    public static ParticleSystem BuildStream(ParticleSystem ours, GameObject look, string childName,
                                             float sizeMul, Transform parent, float trailSeconds = 0.15f,
                                             Transform followRoot = null, float rotationSharpness = 0f)
    {
        var inst = Object.Instantiate(look);
        ParticleSystem src = null;
        foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true))
            if (ps.name == childName) { src = ps; break; }
        if (!src) // запасний варіант: перша система з витягнутими частинками
            foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true))
            {
                var rr = ps.GetComponent<ParticleSystemRenderer>();
                if (rr && rr.renderMode == ParticleSystemRenderMode.Stretch) { src = ps; break; }
            }
        if (!src)
        {
            Debug.LogWarning($"PackWater: у {look.name} немає системи '{childName}' — лишаю стару воду");
            Object.Destroy(inst);
            return Object.Instantiate(ours, parent);
        }

        // Відриваємо потрібну систему від префаба, решту знищуємо
        src.transform.SetParent(parent, false);
        foreach (Transform child in src.transform) Object.Destroy(child.gameObject);
        Object.Destroy(inst);
        src.name = "PackWaterStream";
        src.gameObject.layer = ours.gameObject.layer;
        src.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // --- Геймплей з нашого струменя ---
        var m = src.main; var o = ours.main;
        m.duration = Mathf.Max(1f, o.duration);
        m.loop = true;
        m.prewarm = false;
        m.startDelay = 0f;
        m.playOnAwake = true;
        m.startLifetime = o.startLifetime;
        m.startSpeed = o.startSpeed;
        m.startSize3D = false;
        m.startSize = Scale(o.startSize, sizeMul);
        m.gravityModifier = o.gravityModifier;
        // Простір симуляції "їде" разом з гравцем, але не обертається з ним.
        // Чому: у світовому просторі сліди крапель лишаються там, де їх випустили, — коли гравець
        // біжить уперед, він обганяє ці точки й сліди з'являються збоку від брандспойта.
        // А якщо прив'язати до самого гравця повністю, струмінь крутився б як жорстка палиця.
        // Позиція — з гравцем, поворот — світовий: при повороті струмінь гнеться дугою, як справжній.
        if (followRoot) AttachFollowSpace(src, followRoot, rotationSharpness);
        else m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.scalingMode = ParticleSystemScalingMode.Local;
        m.maxParticles = o.maxParticles;

        var em = src.emission;
        em.enabled = true;
        em.rateOverTime = 0f;
        em.SetBursts(new ParticleSystem.Burst[0]);

        var s = src.shape; var os = ours.shape;
        s.enabled = true;
        s.shapeType = os.shapeType;
        s.angle = os.angle;
        s.radius = os.radius;
        s.radiusThickness = os.radiusThickness;
        s.arc = 360f;
        s.position = os.position;
        s.rotation = os.rotation;
        s.scale = os.scale;
        s.randomDirectionAmount = 0f;
        s.sphericalDirectionAmount = 0f;
        s.alignToDirection = false;

        var sz = src.sizeOverLifetime; var osz = ours.sizeOverLifetime;
        sz.enabled = osz.enabled;
        sz.separateAxes = false;
        sz.size = osz.size;

        // Модулі, що змінили б траєкторію чи додали зайвого, — вимикаємо
        var vol = src.velocityOverLifetime; vol.enabled = false;
        var lim = src.limitVelocityOverLifetime; lim.enabled = false;
        var inh = src.inheritVelocity; inh.enabled = false;
        var fol = src.forceOverLifetime; fol.enabled = false;
        var noise = src.noise; noise.enabled = false;
        var sub = src.subEmitters; sub.enabled = false;
        // Сліди (trails): у паку суцільний струмінь — це частинки зі стрічками-слідами (stream_up у Water_Impact).
        // Якщо шаблон ними користується — лишаємо, але довжину рахуємо від НАШОЇ тривалості життя частинки,
        // інакше слід тягнувся б на 10+ метрів.
        var trails = src.trails;
        if (trails.enabled)
        {
            float life = AvgLifetime(o.startLifetime);
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.worldSpace = !followRoot; // точки сліду — у тому ж просторі, що й краплі
            trails.dieWithParticles = true;
            trails.minVertexDistance = 0.1f;
            trails.lifetime = Mathf.Clamp01(trailSeconds / Mathf.Max(0.1f, life));
        }
        var lights = src.lights; lights.enabled = false;

        var c = src.collision; var oc = ours.collision;
        c.enabled = true;
        c.type = oc.type;
        c.mode = oc.mode;
        c.quality = oc.quality;
        c.dampen = oc.dampen;
        c.bounce = oc.bounce;
        c.lifetimeLoss = oc.lifetimeLoss;
        c.minKillSpeed = oc.minKillSpeed;
        c.radiusScale = oc.radiusScale;
        c.collidesWith = oc.collidesWith;
        c.enableDynamicColliders = oc.enableDynamicColliders;
        c.maxCollisionShapes = oc.maxCollisionShapes;
        c.sendCollisionMessages = true;

        var r = src.GetComponent<ParticleSystemRenderer>();
        var or = ours.GetComponent<ParticleSystemRenderer>();
        if (r && or) r.sortingFudge = or.sortingFudge;
        return src;
    }

    /// Даємо системі власний простір симуляції, що повторює позицію цілі, а поворот — з затримкою
    /// (див. FollowPosition). Струмінь не "відстає" при бігу і не розсипається при повороті камери.
    public static void AttachFollowSpace(ParticleSystem ps, Transform target, float rotationSharpness)
    {
        var space = new GameObject(ps.name + "_SimSpace").transform;
        space.SetPositionAndRotation(target.position, rotationSharpness > 0f ? target.rotation : Quaternion.identity);
        var follow = space.gameObject.AddComponent<FollowPosition>();
        follow.target = target;
        follow.rotationSharpness = rotationSharpness;
        var m = ps.main;
        m.simulationSpace = ParticleSystemSimulationSpace.Custom;
        m.customSimulationSpace = space;
    }

    static float AvgLifetime(ParticleSystem.MinMaxCurve v)
    {
        switch (v.mode)
        {
            case ParticleSystemCurveMode.Constant: return v.constant;
            case ParticleSystemCurveMode.TwoConstants: return (v.constantMin + v.constantMax) * 0.5f;
            default: return v.curveMultiplier;
        }
    }

    /// Масштабує криву/константи цілком (Multiplier-властивості модулів у режимі TwoConstants
    /// міняють лише максимум — діапазон спотворюється)
    public static ParticleSystem.MinMaxCurve ScaleCurve(ParticleSystem.MinMaxCurve v, float k) => Scale(v, k);

    static ParticleSystem.MinMaxCurve Scale(ParticleSystem.MinMaxCurve v, float k)
    {
        switch (v.mode)
        {
            case ParticleSystemCurveMode.Constant: return new ParticleSystem.MinMaxCurve(v.constant * k);
            case ParticleSystemCurveMode.TwoConstants: return new ParticleSystem.MinMaxCurve(v.constantMin * k, v.constantMax * k);
            default: v.curveMultiplier *= k; return v;
        }
    }

    // ---------- Бризки з пулу ----------

    const int PoolSize = 10;
    static readonly Dictionary<GameObject, List<ParticleSystem[]>> pools = new();
    static readonly Dictionary<GameObject, int> next = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { pools.Clear(); next.Clear(); }

    /// Програє бризки в точці; "верх" префаба (вісь Y) дивиться вздовж нормалі поверхні
    public static void Splash(GameObject prefab, Vector3 pos, Vector3 normal, float scale)
    {
        if (!prefab) return;
        if (!pools.TryGetValue(prefab, out var list) || list.Count == 0 || list[0] == null || !list[0][0])
        {
            list = new List<ParticleSystem[]>();
            for (int i = 0; i < PoolSize; i++)
            {
                var go = Object.Instantiate(prefab);
                go.name = prefab.name + "_Pooled";
                var all = go.GetComponentsInChildren<ParticleSystem>(true);
                if (all.Length == 0) { Object.Destroy(go); return; }
                foreach (var p in all)
                {
                    var mm = p.main;
                    mm.playOnAwake = false;
                    mm.loop = false;
                    mm.scalingMode = ParticleSystemScalingMode.Hierarchy; // щоб масштаб кореня працював
                    p.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
                list.Add(all);
            }
            pools[prefab] = list;
            next[prefab] = 0;
        }

        int idx = next[prefab];
        next[prefab] = (idx + 1) % list.Count;
        var systems = list[idx];
        if (systems == null || !systems[0]) return;
        var t = systems[0].transform.root;
        t.SetPositionAndRotation(pos + normal * 0.02f, Quaternion.FromToRotation(Vector3.up, normal));
        t.localScale = Vector3.one * scale;
        foreach (var p in systems)
        {
            p.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            p.Play(false);
        }
    }
}

