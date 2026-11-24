using UnityEngine;
using UnityEngine.Rendering;

/// Тільки читає стан Flammable і показує його. Логіка й візуал розділені,
/// тож VFX можна міняти (або пулити) без змін у симуляції.
/// Якщо поля частинок порожні — бере дефолтні префаби з FireSystem
/// і підганяє форму емітера під меш об'єкта.
[RequireComponent(typeof(Flammable))]
public class FlammableVisuals : MonoBehaviour
{
    [Tooltip("Порожньо = дефолтні префаби з FireSystem")]
    [SerializeField] ParticleSystem fire;
    [SerializeField] ParticleSystem smoke;
    [SerializeField] ParticleSystem steam;
    [SerializeField] float fireRate = 70f;
    [SerializeField] float smokeRate = 10f;
    [SerializeField] float steamRate = 35f;
    [Tooltip("Скільки секунд димить після згасання")]
    [SerializeField] float smokeAfterFire = 4f;
    [Tooltip("Скільки секунд тліє згорілий об'єкт (тонка цівка диму)")]
    [SerializeField] float smolderTime = 25f;
    [Header("Fire light")]
    [SerializeField] float lightIntensity = 3f;
    [SerializeField] float lightRange = 3.5f;
    [SerializeField] Color lightColor = new Color(1f, 0.55f, 0.2f);
    [Tooltip("Порожньо = всі MeshRenderer у дочірніх")]
    [SerializeField] Renderer[] renderers;

    static readonly string[] ColorPropNames = { "_BaseColor", "_Color", "_MainColor", "_Tint" };

    Flammable flammable;
    MaterialPropertyBlock mpb;
    Color[] originalColors;
    int[] colorProps;
    float lastChar = -1f;
    float sizeScale = 1f;
    float smokeUntil;
    bool smoldering;
    bool ready;
    bool overlaysAdded;

    // Вогонь з паку
    PackFire packFire;
    Material[] overlays;
    bool sootPlaced;
    Light fireLight;
    float flickerSeed;

    static int activeLights;
    const int MaxActiveLights = 8; // WebGL: світло дороге, обмежуємо кількість

    AudioSource fireAudio;
    AudioSource steamAudio; // шипіння, поки вода/піна б'є в гаряче

    Transform fireAnchor;
    // Додаткові точки вогню (дах: по одній на кожному скаті) — кожна зі своїм ефектом
    readonly System.Collections.Generic.List<(PackFire fire, Transform at)> extraFires = new System.Collections.Generic.List<(PackFire, Transform)>();

    void Awake()
    {
        flammable = GetComponent<Flammable>();
        fireAnchor = transform.Find("FireAnchor");
        mpb = new MaterialPropertyBlock();

        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<MeshRenderer>();

        originalColors = new Color[renderers.Length];
        colorProps = new int[renderers.Length];
        overlays = new Material[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            var mat = renderers[i].sharedMaterial;
            colorProps[i] = FindColorProp(mat);
            originalColors[i] = colorProps[i] != -1 ? mat.GetColor(colorProps[i]) : Color.white;
        }

        flammable.Extinguished += OnFireEnded;
        flammable.Charred += OnCharred;
        flammable.Charred += PlaceSoot;
        flickerSeed = Random.value * 100f;
    }

    void Start()
    {
        var fs = FireSystem.Instance;
        if (!fire && fs && fs.fireVfxPrefab) SetupPackFire(fs.fireVfxPrefab);
        else fire = Setup(fire, fs ? fs.fireVfx : null);
        smoke = Setup(smoke, fs ? fs.smokeVfx : null);
        steam = Setup(steam, fs ? fs.steamVfx : null);
        if (fs && fs.packSmokeMaterial)
        {
            Restyle(smoke, fs.packSmokeMaterial, fs.packSmokeTiles);
            Restyle(steam, fs.packSmokeMaterial, fs.packSmokeTiles);
        }

        // Більший об'єкт — більше частинок
        sizeScale = Mathf.Max(1f, flammable.WorldBounds.size.magnitude / 1.7f);

        if (fs && fs.fireLoopClip)
        {
            fireAudio = gameObject.AddComponent<AudioSource>();
            fireAudio.clip = fs.fireLoopClip;
            fireAudio.loop = true;
            fireAudio.playOnAwake = false;
            fireAudio.spatialBlend = 1f;
            fireAudio.minDistance = 1.5f;
            fireAudio.maxDistance = 20f;
            fireAudio.rolloffMode = AudioRolloffMode.Linear;
            fireAudio.volume = 0f;
        }

        SetRate(fire, 0f);
        SetRate(smoke, 0f);
        SetRate(steam, 0f);
        ready = true;
    }

    void OnDestroy()
    {
        if (!flammable) return;
        flammable.Extinguished -= OnFireEnded;
        flammable.Charred -= OnCharred;
        flammable.Charred -= PlaceSoot;
    }

    void OnDisable()
    {
        // Вибух вимикає об'єкт — повертаємо "слот" світла
        if (fireLight && fireLight.enabled) { fireLight.enabled = false; activeLights--; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        activeLights = 0;
    }

    ParticleSystem Setup(ParticleSystem existing, ParticleSystem prefab)
    {
        if (existing) return existing;
        if (!prefab) return null;

        var ps = Instantiate(prefab, transform);
        ps.transform.localRotation = Quaternion.identity;
        ps.transform.localScale = Vector3.one;

        var shape = ps.shape;
        ps.transform.localPosition = Vector3.zero;

        // Найбільший MeshRenderer серед дочірніх — моделі з паків часто мають меш не на корені
        MeshRenderer mr = null;
        float best = -1f;
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            float v = r.bounds.size.x * r.bounds.size.y * r.bounds.size.z;
            if (v > best) { best = v; mr = r; }
        }
        var mf = mr ? mr.GetComponent<MeshFilter>() : null;

        if (mr && mf && mf.sharedMesh && mf.sharedMesh.isReadable)
        {
            // Частинки народжуються на поверхні меша, а не всередині (де їх не видно)
            shape.shapeType = ParticleSystemShapeType.MeshRenderer;
            shape.meshRenderer = mr;
            shape.normalOffset = 0.05f;
        }
        else
        {
            // Меш без Read/Write — запасний варіант: коробка по bounds об'єкта
            var wb = flammable.WorldBounds;
            ps.transform.localPosition = transform.InverseTransformPoint(wb.center);
            var s = transform.InverseTransformVector(wb.size);
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        }

        var main = ps.main;
        main.scalingMode = ParticleSystemScalingMode.Shape; // масштаб об'єкта впливає на форму, але не на розмір частинок
        return ps;
    }

    /// Перемальовує наш дим/пару матеріалом паку, щоб увесь дим у сцені був одного стилю.
    /// Логіка (коли і скільки диміти) лишається наша — міняється лише вигляд.
    public static void Restyle(ParticleSystem ps, Material mat, Vector2Int tiles)
    {
        if (!ps) return;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        if (r) r.sharedMaterial = mat;
        var uv = ps.textureSheetAnimation;
        uv.enabled = tiles.x * tiles.y > 1;
        if (!uv.enabled) return;
        uv.mode = ParticleSystemAnimationMode.Grid;
        uv.numTilesX = Mathf.Max(1, tiles.x);
        uv.numTilesY = Mathf.Max(1, tiles.y);
        uv.animation = ParticleSystemAnimationType.WholeSheet;
        uv.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        uv.cycleCount = 1;
    }

    void Update()
    {
        if (!ready) return;

        bool burning = flammable.IsBurning;
        float intensity = flammable.Intensity;

        SetRate(fire, burning ? fireRate * intensity * sizeScale : 0f);
        UpdatePackFire(burning, intensity);

        float smokeTarget = 0f;
        if (burning) smokeTarget = smokeRate * (0.5f + intensity) * sizeScale
                                 * (packFire != null && packFire.HasSmoke ? 0.3f : 1f);
        else if (Time.time < smokeUntil) smokeTarget = smokeRate * (smoldering ? 0.2f : 0.6f) * sizeScale;
        SetRate(smoke, smokeTarget);

        SetRate(steam, flammable.IsSteaming ? steamRate * sizeScale : 0f);
        UpdateSteamAudio();

        if (fireAudio)
        {
            float target = burning ? 0.3f + 0.7f * intensity : 0f;
            fireAudio.volume = Mathf.MoveTowards(fireAudio.volume, target, Time.deltaTime * 2f);
            if (fireAudio.volume > 0f && !fireAudio.isPlaying)
            {
                fireAudio.time = Random.Range(0f, fireAudio.clip.length); // різні об'єкти не звучать в унісон
                fireAudio.Play();
            }
            else if (fireAudio.volume <= 0f && fireAudio.isPlaying) fireAudio.Stop();
        }

        UpdateLight(burning, intensity);

        float c = flammable.CharAmount;
        if (c > 0.02f && !overlaysAdded) AddCharOverlays();
        if (Mathf.Abs(c - lastChar) > 0.01f)
        {
            lastChar = c;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (colorProps[i] == -1)
                {
                    if (overlays[i]) overlays[i].SetColor("_BaseColor", new Color(0.02f, 0.015f, 0.01f, c * 0.85f));
                    continue;
                }
                renderers[i].GetPropertyBlock(mpb);
                mpb.SetColor(colorProps[i], Color.Lerp(originalColors[i], flammable.material.charredColor, c));
                renderers[i].SetPropertyBlock(mpb);
            }
        }
    }

    // ---------- Вогонь з паку ----------

    // Язики народжуються у верхній третині предмета: на стільниці, сидінні, а не між ніжками
    const float TopPortion = 0.35f;

    void SetupPackFire(GameObject prefab)
    {
        var wb = flammable.WorldBounds;
        float h = Mathf.Max(0.05f, wb.size.y * TopPortion);
        // Пак розрахований на вогнище ~0.5×0.5 м — більші предмети отримують більше частинок
        float area = Mathf.Clamp(wb.size.x * wb.size.z / 0.25f, 0.6f, 8f);
        // FireAnchor задає зону вогню своїм масштабом (дах: смуга вздовж гребеня, а не коробка на весь скат)
        Vector3 box = fireAnchor ? fireAnchor.lossyScale : new Vector3(wb.size.x * 0.85f, h, wb.size.z * 0.85f);
        packFire = PackFire.Create(prefab, transform, box, area);
        if (fireAnchor)
            foreach (Transform c in transform)
                if (c != fireAnchor && c.name == "FireAnchor")
                    extraFires.Add((PackFire.Create(prefab, transform, c.lossyScale, area), c));
        PlacePackFire();
    }

    void PlacePackFire()
    {
        if (packFire == null) return;
        // Похилі поверхні (скати даху) задають точку полум'я самі — верх AABB там висить над дошкою
        if (fireAnchor)
        {
            packFire.Place(fireAnchor.position);
            foreach (var (fire, at) in extraFires) fire.Place(at.position);
            return;
        }
        var wb = flammable.WorldBounds;
        // Keep-режим (Hun0FX): ефект росте від своєї основи вгору — ставимо основу на верхню поверхню.
        // Box-режим: коробка-емітер всередині верхньої третини предмета.
        float y = packFire.KeepShapes ? wb.max.y - Mathf.Min(0.05f, wb.size.y * 0.1f)
                                      : wb.max.y - wb.size.y * TopPortion * 0.5f;
        packFire.Place(new Vector3(wb.center.x, y, wb.center.z));
    }

    void UpdatePackFire(bool burning, float intensity)
    {
        if (packFire == null) return;
        PlacePackFire();
        packFire.SetIntensity(burning ? 0.35f + 0.65f * intensity : 0f);
        foreach (var (fire, _) in extraFires) fire.SetIntensity(burning ? 0.35f + 0.65f * intensity : 0f);
    }

    // ---------- Світло від вогню ----------

    void UpdateLight(bool burning, float intensity)
    {
        bool want = burning && intensity > 0.05f;
        if (want && !fireLight && activeLights < MaxActiveLights)
        {
            var go = new GameObject("FireLight");
            go.transform.SetParent(transform, false);
            fireLight = go.AddComponent<Light>();
            fireLight.type = LightType.Point;
            fireLight.color = lightColor;
            fireLight.range = lightRange * sizeScale;
            fireLight.shadows = LightShadows.None;
            fireLight.enabled = false;
        }
        if (!fireLight) return;

        if (want && !fireLight.enabled && activeLights < MaxActiveLights) { fireLight.enabled = true; activeLights++; }
        else if (!want && fireLight.enabled) { fireLight.enabled = false; activeLights--; }

        if (fireLight.enabled)
        {
            var wb = flammable.WorldBounds;
            fireLight.transform.position = wb.center + Vector3.up * wb.extents.y;
            float flicker = 0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 8f, flickerSeed);
            fireLight.intensity = lightIntensity * intensity * flicker;
        }
    }

    // ---------- Обвуглення для будь-якого шейдера ----------

    /// Для матеріалів без колірної властивості (Shader Graph з паків) не чіпаємо оригінал,
    /// а додаємо зверху напівпрозорий чорний шар — він густішає зі згорянням.
    void AddCharOverlays()
    {
        overlaysAdded = true;
        var template = FireSystem.Instance ? FireSystem.Instance.charOverlay : null;
        if (!template) return;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (colorProps[i] != -1) continue;
            var r = renderers[i];
            var inst = new Material(template);
            inst.SetColor("_BaseColor", new Color(0.02f, 0.015f, 0.01f, 0f));
            var mats = r.sharedMaterials;
            System.Array.Resize(ref mats, mats.Length + 1);
            mats[mats.Length - 1] = inst; // зайвий слот малює весь меш (останній submesh) ще раз
            r.sharedMaterials = mats;
            overlays[i] = inst;
        }
    }

    // ---------- Кіптява ----------

    void PlaceSoot(Flammable f)
    {
        if (sootPlaced) return;
        sootPlaced = true;
        var prefab = FireSystem.Instance ? FireSystem.Instance.sootDecal : null;
        if (!prefab) return;

        var wb = f.WorldBounds;
        float size = Mathf.Max(wb.size.x, wb.size.z) * 1.8f + 0.3f;

        // Пляма на поверхні під об'єктом (старт усередині власного колайдера — себе промінь не бачить)
        var start = new Vector3(wb.center.x, wb.min.y + 0.05f, wb.center.z);
        if (Physics.Raycast(start, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
            SpawnSoot(prefab, hit, size);

        // Пляма на найближчій стіні — кіптява повзе вгору
        Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
        float bestDist = float.MaxValue;
        RaycastHit best = default;
        foreach (var d in dirs)
        {
            float reach = Vector3.Scale(wb.extents, new Vector3(Mathf.Abs(d.x), 0, Mathf.Abs(d.z))).magnitude + 0.6f;
            if (Physics.Raycast(wb.center, d, out var h, reach, ~0, QueryTriggerInteraction.Ignore)
                && !h.rigidbody && !FireSystem.TryGet(h.collider, out _) && h.distance < bestDist)
            {
                bestDist = h.distance;
                best = h;
            }
        }
        if (bestDist < float.MaxValue)
        {
            best.point += Vector3.up * size * 0.35f;
            SpawnSoot(prefab, best, size * 1.4f);
        }
    }

    static void SpawnSoot(GameObject prefab, RaycastHit hit, float size)
    {
        var rot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        var go = Instantiate(prefab, hit.point + hit.normal * (0.005f + Random.value * 0.005f), rot);
        go.transform.localScale = Vector3.one * size;
    }

    /// Шукає колірну властивість, яку реально має шейдер (URP Lit, Standard, Shader Graph з паків)
    static int FindColorProp(Material mat)
    {
        if (!mat || !mat.shader) return -1;
        var sh = mat.shader;
        foreach (var name in ColorPropNames)
        {
            int idx = sh.FindPropertyIndex(name);
            if (idx >= 0 && sh.GetPropertyType(idx) == ShaderPropertyType.Color)
                return Shader.PropertyToID(name);
        }
        return -1;
    }

    void OnFireEnded(Flammable f)
    {
        smoldering = false;
        smokeUntil = Time.time + smokeAfterFire;
        // Згасло саме гасінням (а не догоріло) — фінальне "пшшш"
        var fs = FireSystem.Instance;
        if (fs) FireAudio.PlayAt(fs.extinguishClip, flammable.WorldBounds.center, 0.8f, 0.12f);
    }

    void UpdateSteamAudio()
    {
        bool want = flammable.IsSteaming;
        if (!steamAudio)
        {
            var fs = FireSystem.Instance;
            if (!want || !fs || !fs.steamLoopClip) return;
            steamAudio = gameObject.AddComponent<AudioSource>();
            steamAudio.clip = fs.steamLoopClip;
            steamAudio.loop = true;
            steamAudio.playOnAwake = false;
            steamAudio.spatialBlend = 1f;
            steamAudio.minDistance = 1.5f;
            steamAudio.maxDistance = 20f;
            steamAudio.rolloffMode = AudioRolloffMode.Linear;
            steamAudio.pitch = Random.Range(0.92f, 1.08f); // кілька предметів одночасно не зливаються в унісон
        }
        // Що гарячіше — то гучніше шипить
        float k = Mathf.InverseLerp(100f, 500f, flammable.Temperature);
        FireAudio.Drive(steamAudio, want ? 0.35f + 0.5f * k : 0f, 0.05f, 0.4f);
    }

    // Згоріле ще довго тліє — тонкі цівки диму, як у трейлері
    void OnCharred(Flammable f) { smoldering = true; smokeUntil = Time.time + smolderTime; }

    static void SetRate(ParticleSystem ps, float rate)
    {
        if (!ps) return;
        var em = ps.emission;
        em.rateOverTime = rate;
        if (rate > 0f && !ps.isPlaying) ps.Play();
    }
}
