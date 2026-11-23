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
    }

    void Update()
    {
        var mouse = Mouse.current;
        IsSpraying = mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
        SetRate(IsSpraying ? particlesPerSecond : 0f);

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
