using System.Collections.Generic;
using UnityEngine;

/// Один на сцену. Фіксований тік (10 Гц за замовчуванням):
///  1) кожен палаючий об'єкт віддає тепло сусідам у радіусі;
///  2) кожен об'єкт оновлює свій стан.
/// Сусідів шукаємо лише навколо палаючих об'єктів, тому вартість залежить
/// від кількості вогнищ, а не від розміру сцени. Рухомі об'єкти працюють автоматично.
[DefaultExecutionOrder(-100)]
public class FireSystem : MonoBehaviour
{
    public const float AmbientTemperature = 20f;

    [SerializeField] float tickRate = 10f;

    [Header("Темп пожежі")]
    [Tooltip("Множник передачі тепла між об'єктами. Менше — вогонь розходиться повільніше")]
    [Range(0.1f, 2f)] public float heatTransferScale = 0.55f;
    [Tooltip("Множник тривалості горіння. Більше — об'єкти горять довше")]
    [Range(0.5f, 6f)] public float burnDurationScale = 3f;

    public static float BurnDurationScale => Instance ? Instance.burnDurationScale : 1f;
    [Tooltip("Шари з горючими об'єктами (рекомендовано окремий шар Flammable + Player)")]
    [SerializeField] LayerMask flammableMask = ~0;

    static readonly List<Flammable> all = new();
    static readonly Dictionary<Collider, Flammable> byCollider = new();
    static readonly HashSet<Flammable> touched = new();
    static readonly HashSet<Rigidbody> pushed = new();
    static readonly Collider[] hits = new Collider[128];
    static int mask = ~0;

    [Header("Default VFX (заповнює Tools/Fire/Create VFX Prefabs)")]
    [Tooltip("Префаб вогню з паку (кілька систем частинок). Якщо заданий — використовується замість fireVfx")]
    public GameObject fireVfxPrefab;
    public ParticleSystem fireVfx;
    public ParticleSystem smokeVfx;
    public ParticleSystem steamVfx;
    public GameObject explosionVfx;
    public ParticleSystem waterVfx;
    public ParticleSystem foamVfx;
    [Tooltip("Пляма кіптяви, що лишається після згорілого об'єкта")]
    public GameObject sootDecal;
    [Tooltip("Прозорий чорний шар поверх моделей, чиї шейдери не мають кольору")]
    public Material charOverlay;
    [Tooltip("Матеріал суцільної стрічки води (мультяшний струмінь)")]
    public Material waterRibbonMat;

    [Header("Audio (необов'язково)")]
    public AudioClip explosionClip;
    public AudioClip fireLoopClip;
    public AudioClip hoseLoopClip;
    public AudioClip foamLoopClip;

    /// Позиція і радіус вибуху — для трясіння камери та інших реакцій
    public static event System.Action<Vector3, float> ExplosionHappened;

    public static FireSystem Instance { get; private set; }
    public static IReadOnlyList<Flammable> All => all;
    public static int BurningCount { get; private set; }

    float accumulator;

    // Скидання статики, якщо вимкнено Domain Reload у Enter Play Mode Options
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        all.Clear();
        byCollider.Clear();
        BurningCount = 0;
        mask = ~0;
        Instance = null;
        ExplosionHappened = null;
    }

    void Awake()
    {
        Instance = this;
        mask = flammableMask;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------- Реєстр ----------

    public static void Register(Flammable f)
    {
        if (all.Contains(f)) return;
        all.Add(f);
        foreach (var c in f.Colliders) byCollider[c] = f;
    }

    public static void Unregister(Flammable f)
    {
        if (!all.Remove(f) || f.Colliders == null) return;
        foreach (var c in f.Colliders) if (c) byCollider.Remove(c);
    }

    public static bool TryGet(Collider c, out Flammable f) => byCollider.TryGetValue(c, out f);

    // ---------- Тік ----------

    void Update()
    {
        float step = 1f / tickRate;
        accumulator += Time.deltaTime;

        int steps = 0;
        while (accumulator >= step && steps < 3)
        {
            Tick(step);
            accumulator -= step;
            steps++;
        }
        if (steps == 3) accumulator = Mathf.Min(accumulator, step); // не накопичуємо борг на лагах
    }

    void Tick(float dt)
    {
        int burning = 0;
        for (int i = 0; i < all.Count; i++)
        {
            var f = all[i];
            if (!f.IsBurning) continue;
            burning++;
            EmitHeat(f.WorldBounds, f.material.spreadRadius, f.material.heatOutput * f.Intensity * dt * heatTransferScale, f);
        }
        BurningCount = burning;

        // Назад, бо вибух вимикає об'єкт і він видаляється зі списку
        for (int i = all.Count - 1; i >= 0; i--)
        {
            if (i < all.Count) all[i].Simulate(dt);
        }
    }

    // ---------- Взаємодії ----------

    /// Передає тепло всім горючим у межах range від поверхні source-bounds, зі спаданням по відстані.
    public static void EmitHeat(Bounds source, float range, float amount, Flammable sourceObj = null)
    {
        if (amount <= 0f) return;
        float radius = range + source.extents.magnitude;
        int n = Physics.OverlapSphereNonAlloc(source.center, radius, hits, mask, QueryTriggerInteraction.Collide);

        touched.Clear();
        for (int i = 0; i < n; i++)
        {
            if (!byCollider.TryGetValue(hits[i], out var f) || f == sourceObj || !touched.Add(f)) continue;

            Vector3 p = hits[i].bounds.ClosestPoint(source.center);
            float d = Vector3.Distance(source.ClosestPoint(p), p);
            float falloff = 1f - Mathf.Clamp01(d / range);
            if (falloff > 0f) f.AddHeat(amount * falloff);
        }
    }

    public static void Explode(Vector3 pos, FireMaterial m, Flammable sourceObj)
    {
        if (Instance && Instance.explosionVfx)
            Instantiate(Instance.explosionVfx, pos, Quaternion.identity);
        if (Instance && Instance.explosionClip)
            AudioSource.PlayClipAtPoint(Instance.explosionClip, pos, 1f);
        ExplosionHappened?.Invoke(pos, m.explosionRadius);

        int n = Physics.OverlapSphereNonAlloc(pos, m.explosionRadius, hits, ~0, QueryTriggerInteraction.Ignore);

        touched.Clear();
        pushed.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = hits[i];
            float falloff = 1f - Mathf.Clamp01(Vector3.Distance(c.bounds.ClosestPoint(pos), pos) / m.explosionRadius);

            var rb = c.attachedRigidbody;
            if (rb && !rb.isKinematic && pushed.Add(rb))
                rb.AddExplosionForce(m.explosionForce, pos, m.explosionRadius, 0.5f, ForceMode.Impulse);

            if (c is CharacterController && c.TryGetComponent(out SimpleFPSController player))
            {
                Vector3 dir = c.bounds.center - pos;
                dir.y = 0f;
                player.AddImpulse(dir.normalized * m.explosionForce * 0.6f * falloff + Vector3.up * 5f * falloff);
            }

            if (byCollider.TryGetValue(c, out var f) && f != sourceObj && touched.Add(f))
                f.AddHeat(m.explosionHeat * falloff);
        }
    }
}
