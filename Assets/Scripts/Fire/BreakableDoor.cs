using System;
using System.Collections.Generic;
using UnityEngine;

/// Дощані двері, які виламують сокирою (як у трейлері Flame and Blame).
/// Двері — суцільні довгі дошки й дві суцільні поперечки (дочірні "Chunk_*", будує Tools/Fire/Build Breakable Door).
///
/// Як ламаються: удар пошкоджує дошки навколо точки удару. Коли дошка "здається", вона НЕ відлітає цілою —
/// у місці удару з неї вибивається шматок (~0.5 м), а верх і низ лишаються на місці, тримаючись на поперечках.
/// Так у дверях з'являється справжня діра там, куди б'єш, а конструкція лишається цілою, доки її не прорубали.
/// Вибиті шматки — фізичні уламки (їх можна підняти й кинути). Коли вибито достатньо площі — решта обвалюється.
/// Якщо всередині вже горить, з першого пролому виривається хмара диму — двері тримали дим у кімнаті.
public class BreakableDoor : MonoBehaviour
{
    [Tooltip("Скільки 'урону' витримує дошка до того, як з неї виб'ють шматок (удар у центр = 1)")]
    public float plankHealth = 2f;
    [Tooltip("Поперечки міцніші")]
    public float battenHealth = 3f;
    [Tooltip("Радіус удару: дошки далі не пошкоджуються")]
    public float hitRadius = 0.3f;
    [Tooltip("Довжина шматка, що вибивається з дошки за раз, м")]
    public float breakLength = 0.5f;
    [Tooltip("Залишок, коротший за це, теж відпадає")]
    public float minPiece = 0.18f;
    [Tooltip("Яку частку площі дверей треба вибити, щоб обвалилась решта")]
    [Range(0.1f, 1f)] public float collapseFraction = 0.35f;
    public float debrisImpulse = 2.5f;
    public float debrisLifetime = 20f;

    public bool IsOpen { get; private set; }
    public event Action Opened;

    class Chunk
    {
        public Transform t;
        public Renderer r;
        public float hp, maxHp;
        public Vector3 basePos;
        public Quaternion baseRot;
        public int axis;        // довга вісь у локальних координатах дверей (0 = x, 1 = y, 2 = z)
        public bool batten;
    }

    readonly List<Chunk> chunks = new();
    readonly List<Chunk> toSplit = new();
    readonly List<Vector3> splitAt = new();
    ParticleSystem splinters;
    float totalArea, removedArea;
    bool smokeReleased;
    float lastBreakSound = -1f;

    void Awake()
    {
        var list = new List<Transform>();
        foreach (Transform c in transform) if (c.name.StartsWith("Chunk")) list.Add(c);
        foreach (var c in list) Register(c);
        foreach (var c in chunks) totalArea += FaceArea(c);
        splinters = BuildSplinters(chunks.Count > 0 ? chunks[0].r : null);
    }

    Chunk Register(Transform t)
    {
        var s = t.localScale;
        int axis = s.x >= s.y && s.x >= s.z ? 0 : (s.y >= s.z ? 1 : 2);
        bool batten = axis != 1; // горизонтальна — поперечка
        var c = new Chunk
        {
            t = t, r = t.GetComponent<Renderer>(), basePos = t.localPosition, baseRot = t.localRotation,
            axis = axis, batten = batten, hp = batten ? battenHealth : plankHealth, maxHp = batten ? battenHealth : plankHealth
        };
        chunks.Add(c);
        return c;
    }

    /// Площа "лицьової" сторони шматка (без товщини)
    static float FaceArea(Chunk c)
    {
        var s = c.t.localScale;
        float thin = Mathf.Min(s.x, Mathf.Min(s.y, s.z));
        return s.x * s.y * s.z / Mathf.Max(0.001f, thin);
    }

    /// Удар у точку point у напрямку dir. Повертає true, якщо щось вибито.
    public bool Hit(Vector3 point, Vector3 dir, float damage)
    {
        if (IsOpen) return false;
        dir.Normalize();
        EmitSplinters(point, dir, 14);

        Vector3 inward = transform.InverseTransformDirection(dir);
        toSplit.Clear(); splitAt.Clear();
        foreach (var c in chunks)
        {
            var bounds = c.r ? c.r.bounds : new Bounds(c.t.position, Vector3.one * 0.3f);
            float d = Vector3.Distance(bounds.ClosestPoint(point), point);
            if (d > hitRadius) continue;
            c.hp -= damage * (1f - d / hitRadius * 0.6f);
            if (c.hp <= 0f) { toSplit.Add(c); splitAt.Add(point); continue; }

            // Тріснута дошка прогинається всередину й трохи перекошується — видно, що двері піддаються
            float k = 1f - c.hp / c.maxHp;
            c.t.localPosition = c.basePos + inward * 0.025f * k;
            c.t.localRotation = c.baseRot * Quaternion.Euler(
                UnityEngine.Random.Range(-1.5f, 1.5f) * k, UnityEngine.Random.Range(-1.5f, 1.5f) * k, UnityEngine.Random.Range(-1.5f, 1.5f) * k);
        }

        for (int i = 0; i < toSplit.Count; i++) Split(toSplit[i], splitAt[i], dir);

        if (!IsOpen && removedArea >= totalArea * collapseFraction)
        {
            // Обвал: усе, що лишилось, падає всередину, слабше
            var rest = new List<Chunk>(chunks);
            foreach (var c in rest) Detach(c, dir, 0.5f);
            IsOpen = true;
            Opened?.Invoke();
        }
        return toSplit.Count > 0;
    }

    /// Вибити з дошки шматок у місці удару: [низ — лишається] [шматок — летить] [верх — лишається]
    void Split(Chunk c, Vector3 hitPoint, Vector3 dir)
    {
        chunks.Remove(c);
        Vector3 ax = c.axis == 0 ? Vector3.right : c.axis == 1 ? Vector3.up : Vector3.forward;
        float len = c.t.localScale[c.axis];
        float h = Vector3.Dot(transform.InverseTransformPoint(hitPoint) - c.basePos, ax);
        float gap = breakLength * UnityEngine.Random.Range(0.8f, 1.2f) * (c.batten ? 0.9f : 1f);
        float a = Mathf.Clamp(h - gap / 2f, -len / 2f, len / 2f);
        float b = Mathf.Clamp(h + gap / 2f, -len / 2f, len / 2f);

        // Залишки, закороткі щоб триматись, відпадають разом зі шматком
        if (a - (-len / 2f) < minPiece) a = -len / 2f;
        if (len / 2f - b < minPiece) b = len / 2f;

        var lower = a > -len / 2f ? Segment(c, -len / 2f, a) : null;
        var upper = b < len / 2f ? Segment(c, b, len / 2f) : null;

        // Шматок, що вилітає, — двома половинками, щоб виглядало як розколоте дерево
        float mid = (a + b) / 2f;
        bool twoPieces = b - a > 0.3f;
        var p1 = Segment(c, a, twoPieces ? mid : b);
        var p2 = twoPieces ? Segment(c, mid, b) : null;

        // Ручка (дочірня сфера) переходить на шматок, у межах якого вона висить
        foreach (Transform child in c.t.GetComponentsInChildren<Transform>())
        {
            if (child == c.t || !child.name.StartsWith("Knob")) continue;
            float k = Vector3.Dot(transform.InverseTransformPoint(child.position) - c.basePos, ax);
            var target = k < a ? lower : k > b ? upper : (p2 && k > mid ? p2 : p1);
            if (target) child.SetParent(target, true);
        }

        if (lower) Register(lower);
        if (upper) Register(upper);

        removedArea += (b - a) * FaceArea(c) / Mathf.Max(0.001f, len); // довжина вибитого × ширина дошки

        Destroy(c.t.gameObject);
        Debris(p1, dir, 1f);
        if (p2) Debris(p2, dir, 1f);
    }

    /// Новий шматок дошки між s0 і s1 уздовж її довгої осі (у локальних координатах дверей)
    Transform Segment(Chunk c, float s0, float s1)
    {
        Vector3 ax = c.axis == 0 ? Vector3.right : c.axis == 1 ? Vector3.up : Vector3.forward;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = c.t.name;
        go.layer = c.t.gameObject.layer;
        go.transform.SetParent(transform, false);
        go.transform.localRotation = c.baseRot;
        go.transform.localPosition = c.basePos + ax * ((s0 + s1) / 2f);
        var s = c.t.localScale;
        s[c.axis] = Mathf.Max(0.01f, s1 - s0);
        go.transform.localScale = s;
        if (c.r) go.GetComponent<Renderer>().sharedMaterial = c.r.sharedMaterial;
        return go.transform;
    }

    /// Обвал: цілий шматок відривається й падає
    void Detach(Chunk c, Vector3 dir, float force)
    {
        chunks.Remove(c);
        Debris(c.t, dir, force);
    }

    void Debris(Transform t, Vector3 dir, float force)
    {
        var go = t.gameObject;
        t.SetParent(null, true);
        var rb = go.GetComponent<Rigidbody>();
        if (!rb) rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.mass = Mathf.Clamp(t.localScale.x * t.localScale.y * t.localScale.z * 600f, 0.4f, 8f); // ~дерево
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.AddForce((dir + UnityEngine.Random.insideUnitSphere * 0.3f) * debrisImpulse * force * Mathf.Sqrt(rb.mass), ForceMode.Impulse);
        rb.AddTorque(UnityEngine.Random.insideUnitSphere * force * rb.mass, ForceMode.Impulse);
        Destroy(go, debrisLifetime + UnityEngine.Random.value * 5f);
        DebrisPusher.Register(rb); // гравець не застрягає в уламках, а розкидає їх

        var fs = FireSystem.Instance;
        // Кілька шматків відлітає за один удар — звук один, а не хор
        if (fs && Time.time - lastBreakSound > 0.12f) { lastBreakSound = Time.time; FireAudio.PlayAt(fs.doorBreakClip, t.position, 0.85f, 0.12f); }
        if (!smokeReleased && FireSystem.BurningCount > 0) ReleaseSmoke(t.position, -dir);
    }

    void EmitSplinters(Vector3 point, Vector3 dir, int count)
    {
        if (!splinters) return;
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        for (int i = 0; i < count; i++)
        {
            ep.position = point;
            ep.velocity = -dir * UnityEngine.Random.Range(1f, 3.5f) + UnityEngine.Random.insideUnitSphere * 2f + Vector3.up * 1.5f;
            splinters.Emit(ep, 1);
        }
    }

    /// Перший пролом у кімнату, де вже горить, — дим виривається назовні
    void ReleaseSmoke(Vector3 at, Vector3 outward)
    {
        var fs = FireSystem.Instance;
        if (!fs || !fs.smokeVfx) return;
        smokeReleased = true;
        var ps = Instantiate(fs.smokeVfx, at, Quaternion.identity);
        if (fs.packSmokeMaterial) FlammableVisuals.Restyle(ps, fs.packSmokeMaterial, fs.packSmokeTiles);
        var em = ps.emission; em.rateOverTime = 0f;
        var main = ps.main; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = true };
        for (int i = 0; i < 45; i++)
        {
            ep.velocity = outward * UnityEngine.Random.Range(1.5f, 4f) + Vector3.up * UnityEngine.Random.Range(0.3f, 1.5f)
                          + UnityEngine.Random.insideUnitSphere * 0.8f;
            ep.startSize = UnityEngine.Random.Range(0.8f, 1.6f);
            ps.Emit(ep, 1);
        }
        Destroy(ps.gameObject, 8f);
    }

    /// Тріски — маленькі брусочки з матеріалом дверей, з гравітацією й відскоком від підлоги
    ParticleSystem BuildSplinters(Renderer sample)
    {
        var go = new GameObject("DoorSplinters");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main;
        m.loop = false;
        m.playOnAwake = false;
        m.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
        m.startSpeed = 0f;
        m.startSize3D = true;
        m.startSizeX = new ParticleSystem.MinMaxCurve(0.02f, 0.04f);
        m.startSizeY = new ParticleSystem.MinMaxCurve(0.015f, 0.03f);
        m.startSizeZ = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        m.startRotation3D = true;
        m.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.gravityModifier = 1f;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 300;
        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
        rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.bounce = 0.3f;
        col.dampen = 0.4f;
        var size = ps.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        r.alignment = ParticleSystemRenderSpace.World;
        if (sample) r.sharedMaterial = sample.sharedMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }
}
