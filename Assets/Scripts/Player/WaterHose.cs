using UnityEngine;
using UnityEngine.InputSystem;

/// Пожежний шланг гравця. Вішається на камеру.
/// ЛКМ (утримувати) — струмінь. Тиск води відштовхує гравця назад —
/// дрібниця, яка дає комедію в кооп-хаосі.
public class WaterHose : MonoBehaviour
{
    [Tooltip("Порожньо = дефолтний VFX_Water з FireSystem")]
    [SerializeField] ParticleSystem waterPrefab;
    [SerializeField] Vector3 muzzleOffset = new Vector3(0.25f, -0.25f, 0.6f);
    [SerializeField] float particlesPerSecond = 150f;
    [SerializeField] float waterPerParticle = 0.03f;
    [SerializeField] float pushForce = 0.06f;
    [Tooltip("Віддача: наскільки сильно струмінь штовхає гравця назад")]
    [SerializeField] float recoil = 3f;
    [Tooltip("З чим стикається вода. Зніми шар Player, щоб вода не билася об гравця")]
    [SerializeField] LayerMask hitMask = ~0;

    public bool IsSpraying { get; private set; }

    SimpleFPSController controller;
    ParticleSystem stream;
    AudioSource loop;
    WaterRibbon ribbon;

    void Start()
    {
        controller = GetComponentInParent<SimpleFPSController>();
        if (!waterPrefab && FireSystem.Instance) waterPrefab = FireSystem.Instance.waterVfx;
        if (!waterPrefab)
        {
            Debug.LogError("WaterHose: немає префаба води. Запусти Tools/Fire/Create VFX Prefabs", this);
            enabled = false;
            return;
        }

        stream = Instantiate(waterPrefab, transform);
        stream.transform.localPosition = muzzleOffset;
        stream.transform.localRotation = Quaternion.identity;

        var col = stream.collision;
        col.collidesWith = hitMask;
        col.sendCollisionMessages = true;

        var ws = stream.gameObject.AddComponent<WaterStream>();
        ws.waterPerParticle = waterPerParticle;
        ws.pushForce = pushForce;
        ws.ignoreRoot = controller ? controller.transform : transform.root;

        // Мультяшна стрічка води поверх крапель
        if (FireSystem.Instance && FireSystem.Instance.waterRibbonMat)
        {
            var rgo = new GameObject("WaterRibbon");
            rgo.transform.SetParent(transform, false);
            int pl = LayerMask.NameToLayer("Player"); // дзеркало шар Player не бачить
            if (pl >= 0) rgo.layer = pl;
            var lr = rgo.AddComponent<LineRenderer>();
            lr.sharedMaterial = FireSystem.Instance.waterRibbonMat;
            ribbon = rgo.AddComponent<WaterRibbon>();
            ribbon.muzzle = stream.transform;
            ribbon.hitMask = hitMask;
        }

        if (FireSystem.Instance && FireSystem.Instance.hoseLoopClip)
        {
            loop = stream.gameObject.AddComponent<AudioSource>();
            loop.clip = FireSystem.Instance.hoseLoopClip;
            loop.loop = true;
            loop.playOnAwake = false;
            loop.volume = 0.6f;
        }

        SetRate(0f);
    }

    void OnDisable()
    {
        IsSpraying = false;
        SetRate(0f);
        if (ribbon) ribbon.SetSpraying(false);
    }

    void Update()
    {
        var mouse = Mouse.current;
        IsSpraying = mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
        SetRate(IsSpraying ? particlesPerSecond : 0f);
        if (ribbon) ribbon.SetSpraying(IsSpraying);

        if (IsSpraying && controller)
        {
            Vector3 back = -controller.transform.forward;
            controller.AddImpulse(back * recoil * Time.deltaTime);
        }
    }

    void SetRate(float rate)
    {
        if (loop)
        {
            if (rate > 0f && !loop.isPlaying) loop.Play();
            else if (rate <= 0f && loop.isPlaying) loop.Stop();
        }
        if (!stream) return;
        var em = stream.emission;
        em.rateOverTime = rate;
        if (rate > 0f && !stream.isPlaying) stream.Play();
    }
}
