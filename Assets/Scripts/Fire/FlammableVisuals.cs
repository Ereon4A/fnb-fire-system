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
    [SerializeField] float steamRate = 25f;
    [Tooltip("Скільки секунд димить після згасання")]
    [SerializeField] float smokeAfterFire = 4f;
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
    bool ready;
    AudioSource fireAudio;

    void Awake()
    {
        flammable = GetComponent<Flammable>();
        mpb = new MaterialPropertyBlock();

        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<MeshRenderer>();

        originalColors = new Color[renderers.Length];
        colorProps = new int[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            var mat = renderers[i].sharedMaterial;
            colorProps[i] = FindColorProp(mat);
            originalColors[i] = colorProps[i] != -1 ? mat.GetColor(colorProps[i]) : Color.white;
        }

        flammable.Extinguished += OnFireEnded;
        flammable.Charred += OnFireEnded;
    }

    void Start()
    {
        var fs = FireSystem.Instance;
        fire = Setup(fire, fs ? fs.fireVfx : null);
        smoke = Setup(smoke, fs ? fs.smokeVfx : null);
        steam = Setup(steam, fs ? fs.steamVfx : null);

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
        flammable.Charred -= OnFireEnded;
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

    void Update()
    {
        if (!ready) return;

        bool burning = flammable.IsBurning;
        float intensity = flammable.Intensity;

        SetRate(fire, burning ? fireRate * intensity * sizeScale : 0f);

        float smokeTarget = 0f;
        if (burning) smokeTarget = smokeRate * (0.5f + intensity) * sizeScale;
        else if (Time.time < smokeUntil) smokeTarget = smokeRate * 0.6f * sizeScale;
        SetRate(smoke, smokeTarget);

        SetRate(steam, flammable.IsSteaming ? steamRate * sizeScale : 0f);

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

        float c = flammable.CharAmount;
        if (Mathf.Abs(c - lastChar) > 0.01f)
        {
            lastChar = c;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (colorProps[i] == -1) continue; // шейдер без колірної властивості — не обвуглюємо
                renderers[i].GetPropertyBlock(mpb);
                mpb.SetColor(colorProps[i], Color.Lerp(originalColors[i], flammable.material.charredColor, c));
                renderers[i].SetPropertyBlock(mpb);
            }
        }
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

    void OnFireEnded(Flammable f) => smokeUntil = Time.time + smokeAfterFire;

    static void SetRate(ParticleSystem ps, float rate)
    {
        if (!ps) return;
        var em = ps.emission;
        em.rateOverTime = rate;
        if (rate > 0f && !ps.isPlaying) ps.Play();
    }
}
