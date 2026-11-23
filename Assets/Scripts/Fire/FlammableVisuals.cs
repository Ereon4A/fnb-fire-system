using UnityEngine;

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

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"); // URP Lit

    Flammable flammable;
    MaterialPropertyBlock mpb;
    Color[] originalColors;
    float lastChar = -1f;
    float sizeScale = 1f;
    float smokeUntil;
    bool ready;

    void Awake()
    {
        flammable = GetComponent<Flammable>();
        mpb = new MaterialPropertyBlock();

        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<MeshRenderer>();

        originalColors = new Color[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            var mat = renderers[i].sharedMaterial;
            originalColors[i] = mat && mat.HasProperty(BaseColor) ? mat.GetColor(BaseColor) : Color.white;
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
        var mf = GetComponent<MeshFilter>();
        var mr = GetComponent<MeshRenderer>();
        ps.transform.localPosition = Vector3.zero;

        if (mr && mf && mf.sharedMesh && mf.sharedMesh.isReadable)
        {
            // Частинки народжуються на поверхні меша, а не всередині (де їх не видно)
            shape.shapeType = ParticleSystemShapeType.MeshRenderer;
            shape.meshRenderer = mr;
            shape.normalOffset = 0.05f;
        }
        else if (mf && mf.sharedMesh)
        {
            // Імпортована модель без Read/Write — запасний варіант: коробка по bounds
            var b = mf.sharedMesh.bounds;
            ps.transform.localPosition = b.center;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = b.size;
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

        float c = flammable.CharAmount;
        if (Mathf.Abs(c - lastChar) > 0.01f)
        {
            lastChar = c;
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].GetPropertyBlock(mpb);
                mpb.SetColor(BaseColor, Color.Lerp(originalColors[i], flammable.material.charredColor, c));
                renderers[i].SetPropertyBlock(mpb);
            }
        }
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
