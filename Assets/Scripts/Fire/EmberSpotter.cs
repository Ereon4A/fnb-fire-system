using System.Collections.Generic;
using UnityEngine;

/// Наслідки затягнутої пожежі: якщо кухня горить довго й сильно, з даху валить дим,
/// а вітер розносить іскри на вулицю — і займаються дерева, лавки, коробки.
/// Як у справжніх пожежах ("spotting"): вогонь стрибає не по сусідах, а через вулицю.
/// Мокре не займається — тож дерева можна заздалегідь полити.
/// Створюється сам при старті сцени, якщо є будинок із Roof.
public class EmberSpotter : MonoBehaviour
{
    [Header("Коли починається")]
    [Tooltip("Скільки секунд кухня має горіти, перш ніж полетять іскри — шанс встигнути")]
    public float graceTime = 20f;
    [Tooltip("Сумарна інтенсивність вогню в будинку, з якої летять іскри (≈ 2 об'єкти на повну)")]
    public float minSeverity = 1f;

    [Header("Іскри")]
    public float intervalSlow = 12f;   // при слабкій пожежі
    public float intervalFast = 4f;    // при пожежі на всю кухню
    public float maxRange = 45f;
    [Range(0, 1)] public float igniteChance = 0.7f;
    public float flightTime = 2.6f;
    public float gravityScale = 0.35f; // іскри легкі — летять дугою, а не падають каменем
    public int maxActive = 6;

    [Header("Дах")]
    [Tooltip("Скільки секунд пожежі в будинку, перш ніж почне прогріватися дах")]
    public float roofDelay = 45f;
    [Tooltip("Градусів за секунду на секцію даху від вогнища на повну інтенсивність прямо під нею")]
    public float roofHeatRate = 30f;
    public float roofHeatRange = 4f;

    [Header("Кіптява в кімнаті")]
    [Tooltip("Наскільки швидко темніють стіни й стеля: частка за секунду на одиницю сили пожежі")]
    public float sootRate = 0.007f;
    [Range(0, 1)] public float maxSoot = 0.8f;
    public Color sootColor = new Color(0.07f, 0.06f, 0.05f);

    [Header("Дим із даху")]
    public float plumeRatePerSeverity = 4f;

    Transform roof;
    Bounds roofBounds;
    Vector3 windDir;
    float burningSince = -1f, nextEmber;
    float chaosSince = -1f; // відколи вогонь вирвався з будинку (загорівся дах); скидається, лише коли не горить нічого

    public static EmberSpotter Instance { get; private set; }
    /// Скільки секунд триває "хаос" — від нього залежить, що вже може зайнятися (сусіди, завод)
    public float ChaosTime => chaosSince > 0f ? Time.time - chaosSince : 0f;
    ParticleSystem plume;
    Material emberMat;
    readonly List<Ember> embers = new List<Ember>();
    readonly List<Flammable> targets = new List<Flammable>();
    readonly List<Flammable> roofParts = new List<Flammable>();
    float nextFinale;
    [Tooltip("Цілі з такою затримкою (і більше) — \"фінальні\" (завод): коли настає їхній час, іскри летять саме туди і гарантовано підпалюють")]
    public float finaleDelay = 60f;
    // Внутрішні стіни й стеля: (рендерер, колірна властивість, початковий колір)
    readonly List<(Renderer r, int prop, Color baseColor)> sootSurfaces = new List<(Renderer, int, Color)>();
    MaterialPropertyBlock sootBlock;
    float soot;
    // Зовнішні стіни (цегла, вікна, фронтони): (рендерер, властивість, колір, вага за висотою)
    readonly List<(Renderer r, int prop, Color baseColor, float weight)> outerSurfaces = new List<(Renderer, int, Color, float)>();
    float outerSoot;
    [Tooltip("Наскільки чорніє будинок ззовні від палаючого даху")]
    public float outerSootRate = 0.012f;
    [Range(0, 1)] public float maxOuterSoot = 0.7f;

    class Ember
    {
        public Transform t;
        public TrailRenderer trail;
        public Vector3 pos, vel;
        public float age, life;
        public bool alive;
        public Flammable forced; // "фінальна" іскра: долетить — підпалить ціль гарантовано
    }

    // Через sceneLoaded, а не AfterSceneLoad: той спрацьовує лише раз за запуск,
    // а R ("заново") перезавантажує сцену — і без цього іскри після рестарту зникли б
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        if (FindAnyObjectByType<EmberSpotter>()) return;
        var roofGo = GameObject.Find("Roof");
        if (!roofGo || !FireSystem.Instance) return;
        new GameObject("EmberSpotter").AddComponent<EmberSpotter>();
    }

    void Start()
    {
        Instance = this;
        var roofGo = GameObject.Find("Roof");
        if (!roofGo || !roofGo.TryGetComponent(out Renderer rr)) { enabled = false; return; }
        roof = roofGo.transform;
        roofBounds = rr.bounds;
        // Є двоскатний дах (Dress House) — дим та іскри йдуть з нього, а не з пласкої плити під ним
        var gable = GameObject.Find("RoofGable");
        if (gable)
            foreach (var r in gable.GetComponentsInChildren<MeshRenderer>()) roofBounds.Encapsulate(r.bounds);

        // Вітер — від будинку через вулицю (до дальнього тротуару, якщо він є)
        var far = GameObject.Find("Sidewalk_Far");
        Vector3 to = far && far.TryGetComponent(out Renderer fr) ? fr.bounds.center : roofBounds.center + Vector3.back * 10f;
        windDir = Vector3.ProjectOnPlane(to - roofBounds.center, Vector3.up).normalized;

        if (gable)
            foreach (var f in gable.GetComponentsInChildren<Flammable>()) roofParts.Add(f);
        BuildPlume();
        emberMat = BuildEmberMaterial();
        CollectSootSurfaces();
    }

    void Update()
    {
        float severity = 0f, outdoorFire = 0f;
        foreach (var f in FireSystem.All)
        {
            if (!f || !f.IsBurning || f.GetComponent<PlayerFire>()) continue;
            if (f.GetComponent<OutdoorProp>()) outdoorFire += f.Intensity;
            else severity += f.Intensity;
        }

        if (severity > 0.01f) { if (burningSince < 0f) burningSince = Time.time; }
        else burningSince = -1f;

        // Дим із даху — видно з вулиці, що в будинку справжня пожежа
        if (plume)
        {
            var em = plume.emission;
            float k = burningSince > 0f ? Mathf.Clamp01((Time.time - burningSince) / 15f) : 0f; // розгоряється поступово
            em.rateOverTime = severity * plumeRatePerSeverity * k;
            if (severity > 0.01f && !plume.isPlaying) plume.Play();
        }

        if (burningSince > 0f && Time.time - burningSince > roofDelay) HeatRoof(Time.deltaTime);
        UpdateSoot(severity, Time.deltaTime);

        // Іскри вилітають з палаючого даху: поки дах цілий або політий — будинок закритий і вогонь
        // на вулицю не перекидається. Без горючого даху (старий будинок) — як раніше, від сили пожежі
        bool spotting; float t;
        if (roofParts.Count > 0)
        {
            float roofFire = 0f;
            foreach (var p in roofParts) if (p && p.IsBurning) roofFire += p.Intensity;
            UpdateOuterSoot(roofFire + severity * 0.15f, Time.deltaTime); // палає дах — чорніє будинок ззовні
            if (roofFire > 0.05f && chaosSince < 0f) chaosSince = Time.time;
            if (FireSystem.BurningCount == 0) chaosSince = -1f;
            // Іскри дає палаючий дах, а коли хаос уже почався — ще й вулиця, що горить (дерево → сусіднє дерево → ...)
            spotting = roofFire > 0.05f || (chaosSince > 0f && outdoorFire > 0.05f);
            t = Mathf.InverseLerp(0.2f, roofParts.Count * 0.8f, roofFire + outdoorFire * 0.3f);
        }
        else
        {
            spotting = burningSince > 0f && Time.time - burningSince > graceTime && severity >= minSeverity;
            t = Mathf.InverseLerp(minSeverity, 6f, severity);
        }
        if (spotting && Time.time >= nextEmber)
        {
            nextEmber = Time.time + Mathf.Lerp(intervalSlow, intervalFast, t) * Random.Range(0.7f, 1.3f);
            Launch();
        }

        TryFinale();
        Simulate(Time.deltaTime);
    }

    /// Фінал не має залежати від везіння: серед десятків лавок і дерев завод — лише одна з цілей,
    /// і звичайні іскри могли його так і не зачепити. Тож коли настає його час — летить окрема іскра саме туди
    void TryFinale()
    {
        if (chaosSince <= 0f || Time.time < nextFinale) return;
        nextFinale = Time.time + 5f;
        foreach (var f in FireSystem.All)
        {
            if (!f || !f.TryGetComponent(out OutdoorProp op) || op.emberDelay < finaleDelay || op.Locked) continue;
            if (f.State != FireState.Cold && f.State != FireState.Heating) continue;
            bool inFlight = false;
            foreach (var e in embers) if (e.alive && e.forced == f) inFlight = true;
            if (!inFlight) Launch(f);
        }
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // ---------- Кіптява ----------

    /// Дим осідає на стінах і стелі кімнати: чим довше й сильніше горить — тим темніше.
    /// Стіни ззовні закриті цеглою, стеля зверху — дахом, тож темніє лише те, що видно всередині.
    /// Локальні плями (над згорілими предметами) й далі ставить FlammableVisuals — разом це дає і загальну
    /// закопченість, і сліди саме там, де горіло
    void CollectSootSurfaces()
    {
        var room = roof ? roof.parent : null;
        if (!room) return;
        foreach (Transform c in room)
        {
            if (!(c.name.StartsWith("Wall_") || c == roof) || !c.TryGetComponent(out Renderer r) || !r.sharedMaterial) continue;
            var m = r.sharedMaterial;
            int prop = m.HasProperty("_BaseColor") ? Shader.PropertyToID("_BaseColor") : m.HasProperty("_Color") ? Shader.PropertyToID("_Color") : -1;
            if (prop == -1) continue;
            sootSurfaces.Add((r, prop, m.GetColor(prop)));
        }
        sootBlock = new MaterialPropertyBlock();

        // Ззовні: цегла, вікна, фронтони. Секції даху не чіпаємо — вони обвуглюються самі (FlammableVisuals)
        var outer = new List<Renderer>();
        foreach (var name in new[] { "BrickCladding", "HouseDress" })
        {
            var g = room.Find(name);
            if (g) foreach (var r in g.GetComponentsInChildren<Renderer>()) if (!r.GetComponentInParent<Flammable>()) outer.Add(r);
        }
        if (outer.Count == 0) return;
        Bounds hb = outer[0].bounds;
        foreach (var r in outer) hb.Encapsulate(r.bounds);
        foreach (var r in outer)
        {
            var m = r.sharedMaterial;
            if (!m) continue;
            int prop = m.HasProperty("_BaseColor") ? Shader.PropertyToID("_BaseColor") : m.HasProperty("_Color") ? Shader.PropertyToID("_Color") : -1;
            if (prop == -1) continue;
            // Кіптява повзе знизу вгору від даху: що вище — то чорніше
            float h = Mathf.InverseLerp(hb.min.y, hb.max.y, r.bounds.center.y);
            outerSurfaces.Add((r, prop, m.GetColor(prop), Mathf.Lerp(0.35f, 1f, h)));
        }
    }

    void UpdateOuterSoot(float fire, float dt)
    {
        if (outerSurfaces.Count == 0 || fire <= 0f || outerSoot >= maxOuterSoot) return;
        outerSoot = Mathf.Min(maxOuterSoot, outerSoot + fire * outerSootRate * dt);
        foreach (var (r, prop, baseColor, w) in outerSurfaces)
        {
            if (!r) continue;
            r.GetPropertyBlock(sootBlock);
            sootBlock.SetColor(prop, Color.Lerp(baseColor, sootColor, outerSoot * w));
            r.SetPropertyBlock(sootBlock);
        }
    }

    void UpdateSoot(float severity, float dt)
    {
        if (sootSurfaces.Count == 0 || severity <= 0f || soot >= maxSoot) return;
        soot = Mathf.Min(maxSoot, soot + severity * sootRate * dt);
        foreach (var (r, prop, baseColor) in sootSurfaces)
        {
            if (!r) continue;
            r.GetPropertyBlock(sootBlock);
            sootBlock.SetColor(prop, Color.Lerp(baseColor, sootColor, soot));
            r.SetPropertyBlock(sootBlock);
        }
    }

    // ---------- Дах ----------

    /// Жар піднімається: секція даху гріється від вогнищ під нею (чим ближче по горизонталі — тим сильніше).
    /// Звичайне поширення тепла сюди не дістає — між вогнем і дахом стеля, тому моделюємо окремо
    void HeatRoof(float dt)
    {
        foreach (var part in roofParts)
        {
            if (!part || part.IsBurning || part.State == FireState.Charred) continue;
            Vector3 pc = part.WorldBounds.center;
            float heat = 0f;
            foreach (var f in FireSystem.All)
            {
                if (!f || !f.IsBurning || roofParts.Contains(f) || f.GetComponent<OutdoorProp>() || f.GetComponent<PlayerFire>()) continue;
                Vector3 d = f.WorldBounds.center - pc; d.y = 0f;
                heat += f.Intensity * Mathf.Clamp01(1f - d.magnitude / roofHeatRange);
            }
            if (heat > 0f) part.AddHeat(heat * roofHeatRate * dt);
        }
    }

    Flammable BurningRoofPart()
    {
        int n = 0;
        foreach (var p in roofParts) if (p && p.IsBurning) n++;
        if (n == 0) return null;
        int pick = Random.Range(0, n);
        foreach (var p in roofParts) if (p && p.IsBurning && pick-- == 0) return p;
        return null;
    }

    // ---------- Іскри ----------

    void Launch(Flammable forcedTarget = null)
    {
        int active = 0;
        foreach (var e in embers) if (e.alive) active++;
        if (active >= maxActive && !forcedTarget) return;

        Vector3 start = roofBounds.center + Vector3.up * (roofBounds.extents.y + 0.3f)
                      + new Vector3(Random.Range(-1f, 1f) * roofBounds.extents.x * 0.5f, 0f, Random.Range(-1f, 1f) * roofBounds.extents.z * 0.5f);
        // Злітає з секції даху, що горить; немає такої — з того, що горить на вулиці
        var source = BurningRoofPart();
        if (!source && chaosSince > 0f) source = BurningOutdoor();
        if (source)
        {
            var sb = source.WorldBounds;
            start = sb.center + Vector3.up * (sb.extents.y + 0.3f);
        }

        var target = forcedTarget ? forcedTarget : PickTarget(start);
        if (!target) return;
        var e2 = GetEmber();
        e2.forced = forcedTarget;
        var tb = target.WorldBounds;
        Vector3 aim = tb.center + Vector3.up * tb.extents.y * 0.4f + Random.insideUnitSphere * 0.3f;

        // Балістика: стартова швидкість, щоб за flightTime долетіти до цілі під нашою "легкою" гравітацією
        float T = flightTime * Random.Range(0.85f, 1.15f);
        Vector3 g = Physics.gravity * gravityScale;
        e2.pos = start;
        e2.vel = (aim - start - 0.5f * g * T * T) / T;
        e2.age = 0f;
        e2.life = T + 1.5f; // невеликий запас: промахнулась — догорає в повітрі
        e2.alive = true;
        e2.t.position = start;
        e2.t.gameObject.SetActive(true);
        e2.trail.Clear();
    }

    Flammable BurningOutdoor()
    {
        targets.Clear();
        foreach (var f in FireSystem.All) if (f && f.IsBurning && f.GetComponent<OutdoorProp>()) targets.Add(f);
        return targets.Count > 0 ? targets[Random.Range(0, targets.Count)] : null;
    }

    Flammable PickTarget(Vector3 origin)
    {
        targets.Clear();
        float total = 0f;
        foreach (var f in FireSystem.All)
        {
            if (!f || !f.material || !f.material.CanBurn || !f.TryGetComponent(out OutdoorProp op)
                || f.State != FireState.Cold && f.State != FireState.Heating) continue; // метал (урни, автомати) іскрами не підпалиш
            if (op.Locked) continue; // сусідні будинки й завод "чекають" свого часу
            Vector3 d = f.WorldBounds.center - origin;
            float dist = d.magnitude;
            if (dist > maxRange) continue;
            targets.Add(f);
            total += Weight(f, d, dist);
        }
        if (targets.Count == 0) return null;
        float r = Random.value * total;
        foreach (var f in targets)
        {
            Vector3 d = f.WorldBounds.center - origin;
            r -= Weight(f, d, d.magnitude);
            if (r <= 0f) return f;
        }
        return targets[targets.Count - 1];
    }

    // Ближче й за вітром — імовірніше
    float Weight(Flammable f, Vector3 d, float dist)
    {
        float downwind = windDir == Vector3.zero ? 1f : 0.4f + 0.6f * Mathf.Clamp01(Vector3.Dot(d.normalized, windDir) * 0.5f + 0.5f);
        // Те, що "чекало свого часу" (сусіди, завод), щойно стало доступним — пріоритетна ціль:
        // інакше фінал міг і не настати, поки вулиця догорає
        float late = 1f;
        if (f.TryGetComponent(out OutdoorProp op)) late += op.emberDelay / 10f;
        return downwind * late / Mathf.Max(3f, dist);
    }

    void Simulate(float dt)
    {
        Vector3 g = Physics.gravity * gravityScale;
        foreach (var e in embers)
        {
            if (!e.alive) continue;
            e.age += dt;
            Vector3 next = e.pos + e.vel * dt + 0.5f * g * dt * dt;
            e.vel += g * dt;
            // Легке тремтіння — іскру несе потоком повітря
            next += new Vector3(Mathf.PerlinNoise(e.age * 3f, 0f) - 0.5f, 0f, Mathf.PerlinNoise(0f, e.age * 3f) - 0.5f) * dt * 0.8f;

            Vector3 step = next - e.pos;
            if (e.age > 0.25f && Physics.Raycast(e.pos, step.normalized, out var hit, step.magnitude + 0.05f, ~0, QueryTriggerInteraction.Ignore))
            {
                Land(hit.collider, hit.point);
                Kill(e);
                continue;
            }
            e.pos = next;
            e.t.position = next;
            float fade = 1f - Mathf.Clamp01((e.age - (e.life - 0.5f)) / 0.5f);
            e.t.localScale = Vector3.one * 0.09f * fade;
            if (e.age >= e.life) Kill(e);
        }
    }

    void Land(Collider c, Vector3 point)
    {
        // Іскра, що по дорозі влучила в "ще не готовий" завод чи будинок, його не підпалює
        if (!FireSystem.TryGet(c, out var f) || !f.TryGetComponent(out OutdoorProp op) || op.Locked) return;
        if (f.Wetness > 0.1f) return;            // политe — іскра шипить і гасне
        if (Random.value > igniteChance) { f.AddHeat(60f); return; } // не займилось, але нагрілось
        f.Ignite();
    }

    void Kill(Ember e)
    {
        var f = e.forced;
        e.forced = null;
        if (f && (f.State == FireState.Cold || f.State == FireState.Heating) && f.Wetness <= 0.1f
            && !(f.TryGetComponent(out OutdoorProp op) && op.Locked))
        {
            f.Ignite();
        }
        e.alive = false;
        e.t.gameObject.SetActive(false);
    }

    Ember GetEmber()
    {
        foreach (var e in embers) if (!e.alive) return e;
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Ember";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localScale = Vector3.one * 0.09f;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = emberMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var tr = go.AddComponent<TrailRenderer>();
        tr.sharedMaterial = emberMat;
        tr.time = 0.45f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.07f), new Keyframe(1f, 0f));
        tr.minVertexDistance = 0.1f;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var created = new Ember { t = go.transform, trail = tr };
        embers.Add(created);
        return created;
    }

    static Material BuildEmberMaterial()
    {
        // URP Lit точно є в білді (ним намальована вся сцена)
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Universal Render Pipeline/Simple Lit");
        var m = new Material(sh) { name = "M_Ember" };
        var c = new Color(1f, 0.55f, 0.12f);
        m.SetColor("_BaseColor", c);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", c * 6f); // світиться, і Bloom дає ореол
        return m;
    }

    // ---------- Дим із даху ----------

    void BuildPlume()
    {
        var fs = FireSystem.Instance;
        if (!fs || !fs.smokeVfx) return;
        plume = Instantiate(fs.smokeVfx, roofBounds.center + Vector3.up * roofBounds.extents.y, Quaternion.identity, transform);
        plume.name = "RoofSmoke";
        if (fs.packSmokeMaterial) FlammableVisuals.Restyle(plume, fs.packSmokeMaterial, fs.packSmokeTiles);
        plume.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = plume.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 3f);
        main.maxParticles = 300;
        main.gravityModifier = 0f;

        var shape = plume.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(roofBounds.size.x * 0.7f, 0.1f, roofBounds.size.z * 0.7f);
        shape.rotation = Vector3.zero;
        shape.position = Vector3.zero;

        // Дим підіймається й зноситься вітром у бік вулиці
        var vel = plume.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(windDir.x * 0.8f, windDir.x * 1.6f);
        vel.y = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        vel.z = new ParticleSystem.MinMaxCurve(windDir.z * 0.8f, windDir.z * 1.6f);

        var em = plume.emission;
        em.rateOverTime = 0f;
    }

}
