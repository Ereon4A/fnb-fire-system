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

        var fs = FireSystem.Instance;
        stream = fs && fs.packWaterPrefab
            ? PackWater.BuildStream(waterPrefab, fs.packWaterPrefab, fs.packWaterDroplets, fs.packWaterSize, transform, fs.packWaterTrail,
                                    transform, fs.packWaterStiffness) // простір — від камери: і позиція, і (з затримкою) поворот
            : Instantiate(waterPrefab, transform);
        stream.transform.localPosition = muzzleOffset;
        stream.transform.localRotation = Quaternion.identity;

        var col = stream.collision;
        col.collidesWith = hitMask;
        col.sendCollisionMessages = true;

        var ws = stream.gameObject.AddComponent<WaterStream>();
        ws.waterPerParticle = waterPerParticle;
        ws.pushForce = pushForce;
        ws.ignoreRoot = controller ? controller.transform : transform.root;
        if (fs && fs.packSplashPrefab)
        {
            ws.splashPrefab = fs.packSplashPrefab;
            ws.splashScale = fs.packSplashScale;
        }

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
            // Матеріал з паку (напр. M_WaterTrail) розрахований на розтягнуту текстуру вздовж сліду,
            // наш власний — на повторювану плитку
            if (!lr.sharedMaterial.name.StartsWith("M_WaterRibbon")) lr.textureMode = LineTextureMode.Stretch;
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

        baseSpeed = stream.main.startSpeed;
        SetRate(0f);
    }

    ParticleSystem.MinMaxCurve baseSpeed;
    float noWaterUntil;

    void OnGUI()
    {
        if (Time.time > noWaterUntil) return;
        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(Screen.height * 0.026f),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            richText = true
        };
        var h = Hydrant.Instance;
        string msg = h && !h.Connected ? "Немає води! Під'єднай шланг: E на муфті біля гідранта" : "Немає води! Відкрий вентиль: швидко жми E на гідранті";
        GUI.Label(new Rect(0, Screen.height * 0.62f, Screen.width, 50), $"<color=#7FD4FF>{msg}</color>", style);
    }

    void OnDisable()
    {
        IsSpraying = false;
        SetRate(0f);
        if (loop) loop.Stop(); // інструмент сховали — шум не має висіти в повітрі
        if (ribbon) ribbon.SetSpraying(false);
    }

    void Update()
    {
        var mouse = Mouse.current;
        bool trigger = mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
        // Тиск — від гідранта: не під'єднано / вентиль закритий — води немає; відкриваєш — струмінь розкочується
        float pressure = Hydrant.Instance ? Hydrant.Instance.Pressure : 1f;
        IsSpraying = trigger && pressure > 0.05f;
        if (trigger && pressure <= 0.05f) noWaterUntil = Time.time + 1.5f;

        SetRate(IsSpraying ? particlesPerSecond * pressure : 0f);
        if (stream)
        {
            var main = stream.main;
            main.startSpeed = PackWater.ScaleCurve(baseSpeed, 0.35f + 0.65f * pressure);
        }
        if (ribbon) ribbon.SetSpraying(IsSpraying);
        if (loop)
        {
            // Шум струменя залежить від тиску: прикрутив вентиль — тихіше й нижче
            FireAudio.Drive(loop, IsSpraying ? 0.6f * (0.4f + 0.6f * pressure) : 0f, 0.08f, 0.4f);
            loop.pitch = 0.85f + 0.15f * pressure;
        }

        if (IsSpraying && controller)
        {
            Vector3 back = -controller.transform.forward;
            controller.AddImpulse(back * recoil * pressure * Time.deltaTime);
        }
    }

    void SetRate(float rate)
    {
        if (!stream) return;
        var em = stream.emission;
        em.rateOverTime = rate;
        if (rate > 0f && !stream.isPlaying) stream.Play();
    }
}
