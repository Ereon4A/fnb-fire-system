using UnityEngine;

/// Пожежний гідрант: кінець шланга треба під'єднати (E на муфті, що лежить поруч; E на патрубку — від'єднати),
/// а вентиль — розкрутити, ШВИДКО й ПОСТІЙНО натискаючи E на гідранті (Q — так само прикрутити).
/// Вентиль тугий: кожне натискання лише "розганяє" його, а розганяння швидко згасає. Рідкі натискання
/// нічого не дають — відкривається лише від частого ритму (як справжній тугий вентиль ривками).
/// Тиск у шлангу наростає поступово — WaterHose бере з нього силу струменя.
///
/// Гег: якщо відкрити вентиль, НЕ під'єднавши шланг, вода б'є з відкритого патрубка — туди, де мав бути шланг.
/// Потужний струмінь мочить і гасить усе на шляху, відкидає предмети й самого пожежника.
/// Логіка та сама, що в реальності: вода виходить лише через патрубок; під'єднав шланг — вона йде в шланг. Під'єднати шланг можна й під час гейзера.
/// Компонент додається сам (HoseRope знаходить гідрант за своїм якорем) — налаштовувати нічого не треба.
public class Hydrant : MonoBehaviour
{
    public static Hydrant Instance { get; private set; }

    [Tooltip("Як швидко згасає розгін вентиля між натисканнями (більше — треба жати частіше)")]
    public float crankDecay = 4f;
    [Tooltip("Розгін, нижче якого вентиль не рухається (тугість). ~0.6 ≈ треба жати частіше ніж 3 рази/с")]
    public float crankThreshold = 0.6f;
    [Tooltip("Швидкість відкриття на одиницю розгону понад поріг, частка за секунду")]
    public float crankRate = 0.25f;
    [Tooltip("Вище цього відкриття шланг під струменем не накрутити")]
    public float maxConnectValve = 0.3f;
    public float pressureRise = 1.5f;    // секунд до повного тиску
    public float geyserRate = 260f;
    public float geyserPush = 30f;       // м/с² на пожежника в струмені

    public bool Connected { get; private set; }
    public float Valve { get; private set; }     // 0 — закритий, 1 — відкритий
    public float Pressure { get; private set; }  // 0..1 — тиск у шлангу
    public bool Geyser => !Connected && Valve > 0.15f;

    public Transform Outlet { get; private set; }
    public Transform LooseEnd { get; private set; }
    public Transform CurrentAnchor => Connected ? Outlet : LooseEnd;

    Transform nut;
    Vector3 nutBaseScale;
    float nutAngle, nutKick;
    float crankOpen, crankClose;
    Collider outletHit;
    GameObject looseVisual;
    ParticleSystem geyser;
    ParticleSystem.MinMaxCurve geyserSpeed;
    SimpleFPSController player;
    readonly Collider[] buf = new Collider[32];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    public static Hydrant Ensure(Transform outlet)
    {
        var h = outlet.GetComponentInParent<Hydrant>();
        if (!h) { h = outlet.parent.gameObject.AddComponent<Hydrant>(); h.Init(outlet); }
        return h;
    }

    void Awake() => Instance = this;

    void Init(Transform outlet)
    {
        Outlet = outlet;
        // Латунна гайка на верхівці — крутиться разом із вентилем
        // Спершу за іменем (після Use Pack Hydrant Model гайку могли пересунути), інакше — за висотою
        nut = transform.Find("Nut");
        if (!nut)
            foreach (Transform c in transform)
                if (Mathf.Abs(c.localPosition.y - 0.77f) < 0.02f) nut = c;
        if (nut) nutBaseScale = nut.localScale;

        // Кінець шланга лежить на тротуарі поруч, муфтою до гідранта
        var end = new GameObject("HoseLooseEnd").transform;
        end.SetParent(transform, false);
        Vector3 p = outlet.position + outlet.forward * 0.55f + transform.right * 0.25f;
        if (Physics.Raycast(p + Vector3.up, Vector3.down, out var g, 3f, ~0, QueryTriggerInteraction.Ignore))
            p.y = g.point.y + 0.05f;
        end.position = p;
        var coupling = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        coupling.name = "Coupling";
        Destroy(coupling.GetComponent<Collider>());
        coupling.transform.SetParent(end, false);
        // Колайдер, щоб на муфту можна було навестись і натиснути E. Шар Ignore Raycast —
        // шланг (HoseRope) його не бачить і не тремтить, а промінь взаємодії (маска ~0) бачить
        var hitBox = end.gameObject.AddComponent<SphereCollider>();
        hitBox.radius = 0.15f;
        int ir = LayerMask.NameToLayer("Ignore Raycast");
        if (ir >= 0) end.gameObject.layer = ir;
        coupling.transform.localScale = new Vector3(0.1f, 0.03f, 0.1f);
        coupling.transform.rotation = Quaternion.LookRotation(Vector3.up, outlet.position - p); // вісь циліндра — до гідранта
        var brass = FindBrass();
        if (brass) coupling.GetComponent<Renderer>().sharedMaterial = brass;
        LooseEnd = end;

        // Колайдер на патрубку — щоб навестись на під'єднаний шланг і зняти його (E)
        var oh = outlet.gameObject.AddComponent<SphereCollider>();
        oh.radius = 0.12f;
        if (ir >= 0) outlet.gameObject.layer = ir;
        outletHit = oh;
        looseVisual = coupling;
    }

    Material FindBrass()
    {
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (r.sharedMaterial && r.sharedMaterial.name.Contains("Brass")) return r.sharedMaterial;
        return null;
    }

    // ---------- Взаємодія (викликає PhysicsGrabber) ----------

    /// E на муфті шланга: накрутити шланг на патрубок
    public string Connect()
    {
        if (Connected) return null;
        // Накрутити муфту на патрубок, з якого б'є повний струмінь, неможливо — як і в реальності.
        // Спершу прикрути вентиль (Q) хоча б до слабкого струменя
        if (Valve > maxConnectValve) return $"Тиск занадто сильний! Прикрути вентиль (Q) до {maxConnectValve * 100f:0}%";
        Connected = true;
        return Valve > 0.15f ? "Під'єднано! Гейзер приборкано." : "Шланг під'єднано";
    }

    /// Одне натискання: +1 — розганяти вентиль на відкриття, −1 — на закриття
    public void Press(float dir)
    {
        if (dir > 0f) crankOpen += 1f; else crankClose += 1f;
        nutKick = 1f; // гайка "смикається" при кожному натисканні
    }

    /// E на патрубку: зняти шланг. Під тиском — можна, але вода одразу хльосне з патрубка
    public string Disconnect()
    {
        if (!Connected) return null;
        Connected = false;
        return Valve > 0.15f ? "Ой! Шланг зірвало з-під тиску!" : "Шланг від'єднано";
    }

    public bool IsOutlet(Collider c) => Connected && outletHit && c == outletHit;

    /// 0..1 — наскільки швидко зараз жмуть (для підказки)
    public float CrankLevel => Mathf.Clamp01(Mathf.Max(crankOpen, crankClose) / 2.5f);

    public bool IsLooseEnd(Collider c) => LooseEnd && !Connected && c.transform.IsChildOf(LooseEnd);

    public string Prompt()
    {
        string pct = $"{Valve * 100f:0}%";
        // Шкала "розгону" — видно, що жати треба частіше
        int bars = Mathf.RoundToInt(CrankLevel * 8f);
        string meter = bars > 0 ? "  " + new string('|', bars) : "";
        return Valve > 0f || bars > 0
            ? $"Вентиль {pct}{meter}     швидко жми E — відкрити     швидко жми Q — закрити"
            : "Швидко жми E — відкрити вентиль";
    }

    // ---------- Тиск і гейзер ----------

    void Update()
    {
        float dt = Time.deltaTime;

        // Вентиль ривками: розгін від натискань згасає; рухається лише те, що понад поріг тугості
        Valve = Mathf.Clamp01(Valve + (Mathf.Max(0f, crankOpen - crankThreshold) - Mathf.Max(0f, crankClose - crankThreshold)) * crankRate * dt);
        crankOpen = Mathf.Max(0f, crankOpen - crankOpen * crankDecay * dt);
        crankClose = Mathf.Max(0f, crankClose - crankClose * crankDecay * dt);
        if (outletHit) outletHit.enabled = Connected;
        float target = Connected ? Valve : 0f;
        Pressure = Mathf.MoveTowards(Pressure, target, dt / (target > Pressure ? pressureRise : 0.4f));
        // Гайка докручується до кута вентиля з невеликим "смиканням" на кожне натискання
        nutAngle = Mathf.Lerp(nutAngle, Valve * 720f, dt * 12f);
        nutKick = Mathf.MoveTowards(nutKick, 0f, dt * 6f);
        if (nut)
        {
            nut.localRotation = Quaternion.Euler(0f, nutAngle, 0f);
            nut.localScale = nutBaseScale * (1f + nutKick * 0.15f);
        }
        // Муфта на тротуарі — це кінець шланга; під'єднали — вона тепер на патрубку, а не на землі
        if (looseVisual && looseVisual.activeSelf == Connected)
        {
            looseVisual.SetActive(!Connected);
            if (LooseEnd && LooseEnd.TryGetComponent(out Collider lc)) lc.enabled = !Connected;
        }

        float g = Geyser ? Valve : 0f;
        if (g > 0f && !geyser) BuildGeyser();
        if (geyser)
        {
            var em = geyser.emission;
            em.rateOverTime = geyserRate * g;
            var main = geyser.main;
            main.startSpeed = PackWater.ScaleCurve(geyserSpeed, 0.5f + 0.5f * g);
            if (g > 0f && !geyser.isPlaying) geyser.Play();
        }
        if (geyser) geyser.transform.SetPositionAndRotation(GeyserOrigin(), Quaternion.LookRotation(GeyserDir()));
        if (g > 0f) PushInStream(g, dt);
        UpdateGeyserAudio(g);
        UpdateValveAudio(dt);
    }

    // Справжній вентиль не клацає на кожен рух, а скрипить, поки крутиться.
    // Тож звук іде від швидкості обертання: жмеш часто — скрип гучніший і вищий,
    // перестав — затихає. Вентиль уперся в 0% або 100% — тиша, хоч скільки жми.
    [Tooltip("Швидкість вентиля (частка за секунду), за якої скрип на повну")]
    public float valveSoundFullSpeed = 0.15f;
    AudioSource valveAudio;
    float lastValve, valveSpeed, valveSilence;

    void UpdateValveAudio(float dt)
    {
        if (dt <= 0f) return;
        float v = Mathf.Abs(Valve - lastValve) / dt;
        lastValve = Valve;
        valveSpeed = Mathf.Lerp(valveSpeed, v, dt * 5f); // згладжено: між кліками швидкість не падає до нуля миттєво
        var fs = FireSystem.Instance;
        if (!valveAudio)
        {
            if (!fs || !fs.valveClip || valveSpeed < 0.001f) return;
            valveAudio = (nut ? nut.gameObject : gameObject).AddComponent<AudioSource>();
            valveAudio.clip = fs.valveClip;
            valveAudio.loop = true;
            valveAudio.playOnAwake = false;
            valveAudio.spatialBlend = 1f;
            valveAudio.minDistance = 1.5f;
            valveAudio.maxDistance = 20f;
            valveAudio.rolloffMode = AudioRolloffMode.Linear;
        }
        // Луп грає безперервно, поки вентиль крутять, а між натисканнями лише стихає — НЕ зупиняється.
        // Раніше на кожній паузі між кліками гучність падала до нуля → Stop, а наступний клік — Play
        // з початку, і при частому клацанні звук безкінечно "перезапускався"
        float k = Mathf.Clamp01(valveSpeed / valveSoundFullSpeed);
        float target = k > 0.03f ? 0.3f + 0.5f * k : 0f;
        if (target > 0f && !valveAudio.isPlaying)
        {
            valveAudio.volume = 0f;
            valveAudio.Play();
        }
        float rate = target > valveAudio.volume ? 1f / 0.06f : 1f / 0.4f;
        valveAudio.volume = Mathf.MoveTowards(valveAudio.volume, target, rate * dt);
        // Зупиняємо лише після довгої тиші — тоді наступне прокручування почнеться наново, і це природно
        valveSilence = valveAudio.volume <= 0.001f ? valveSilence + dt : 0f;
        if (valveSilence > 1.5f && valveAudio.isPlaying) valveAudio.Stop();
        // Висота тону теж плавна, інакше вона "стрибає" з кожним кліком
        valveAudio.pitch = Mathf.Lerp(valveAudio.pitch, 0.85f + 0.3f * k, dt * 4f);
    }

    AudioSource geyserAudio;

    /// Гейзер шумить тим самим звуком шланга, але нижче й гучніше — "ревучий" патрубок
    void UpdateGeyserAudio(float g)
    {
        var fs = FireSystem.Instance;
        if (!geyserAudio)
        {
            if (g <= 0f || !fs || !fs.hoseLoopClip) return;
            geyserAudio = gameObject.AddComponent<AudioSource>();
            geyserAudio.clip = fs.hoseLoopClip;
            geyserAudio.loop = true;
            geyserAudio.spatialBlend = 1f;
            geyserAudio.minDistance = 2f;
            geyserAudio.maxDistance = 30f;
            geyserAudio.pitch = 0.75f;
        }
        geyserAudio.volume = Mathf.MoveTowards(geyserAudio.volume, g, Time.deltaTime * 3f);
        if (geyserAudio.volume > 0.01f && !geyserAudio.isPlaying) geyserAudio.Play();
        else if (geyserAudio.volume <= 0.01f && geyserAudio.isPlaying) geyserAudio.Stop();
    }

    /// Струмінь гейзера відкидає пожежника й предмети, що в нього потрапили
    void PushInStream(float g, float dt)
    {
        if (!Outlet) return;
        Vector3 o = GeyserOrigin();
        Vector3 dir = GeyserDir();
        if (!player) player = FindAnyObjectByType<SimpleFPSController>();
        if (player && PlayerInStream(o, dir))
            player.AddImpulse((dir + Vector3.up * 0.25f) * geyserPush * g * dt); // струмінь у груди — відлітаєш
        int n = Physics.OverlapSphereNonAlloc(o + dir * 1.5f, 1.5f, buf, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var rb = buf[i].attachedRigidbody;
            if (!rb || rb.isKinematic) continue;
            rb.AddForce(dir * geyserPush * 0.5f * g, ForceMode.Acceleration);
        }
    }

    /// Чи перетинає струмінь тіло гравця. Перевіряємо кілька точок по висоті капсули —
    /// патрубок низько (~0.5 м), а позиція гравця може бути і в ногах, і в центрі.
    bool PlayerInStream(Vector3 o, Vector3 dir)
    {
        var cc = player.GetComponent<CharacterController>();
        Bounds b = cc ? cc.bounds : new Bounds(player.transform.position + Vector3.up, new Vector3(0.6f, 2f, 0.6f));
        for (int k = 0; k < 4; k++)
        {
            Vector3 p = new Vector3(b.center.x, Mathf.Lerp(b.min.y + 0.2f, b.max.y - 0.2f, k / 3f), b.center.z);
            Vector3 to = p - o;
            float along = Vector3.Dot(to, dir);
            if (along <= 0f || along > 5f) continue;
            if ((to - dir * along).magnitude < 0.45f + along * 0.25f + (cc ? cc.radius : 0.3f)) return true;
        }
        return false;
    }

    // Б'є з відкритого патрубка, трохи вгору, з легким "хитанням" — струмінь живий, а не палиця
    Vector3 GeyserDir() =>
        (Outlet.forward + Vector3.up * 0.3f + Outlet.right * Mathf.Sin(Time.time * 1.7f) * 0.05f).normalized;

    Vector3 GeyserOrigin() => Outlet.position;

    void BuildGeyser()
    {
        var fs = FireSystem.Instance;
        if (!fs || !fs.waterVfx) return;
        geyser = fs.packWaterPrefab
            ? PackWater.BuildStream(fs.waterVfx, fs.packWaterPrefab, fs.packWaterDroplets, fs.packWaterSize * 1.8f, Outlet, fs.packWaterTrail * 1.5f)
            : Instantiate(fs.waterVfx, Outlet);
        geyser.name = "HydrantGeyser";
        geyser.transform.SetParent(transform, true);
        geyser.transform.position = GeyserOrigin();
        geyser.transform.rotation = Quaternion.LookRotation(GeyserDir());
        var main = geyser.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        geyserSpeed = PackWater.ScaleCurve(main.startSpeed, 0.9f);
        var shape = geyser.shape;
        shape.angle = 7f;
        var ws = geyser.gameObject.AddComponent<WaterStream>();
        ws.waterPerParticle = 0.03f;
        ws.pushForce = 0.08f;
        if (fs.packSplashPrefab) { ws.splashPrefab = fs.packSplashPrefab; ws.splashScale = fs.packSplashScale; }
        var col = geyser.collision;
        col.sendCollisionMessages = true;
    }
}
