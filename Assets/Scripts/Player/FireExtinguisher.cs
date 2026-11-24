using UnityEngine;
using UnityEngine.InputSystem;

/// Вогнегасник. Вішається на камеру поруч із WaterHose, перемикається ToolSwitcher'ом.
/// Відмінності від шланга (саме вони створюють вибір для гравця):
///  - піна не дає спалаху на олії — це правильний інструмент для олії;
///  - охолоджує сильніше і вкриває плівкою, що не дає зайнятися знову;
///  - але має обмежений заряд, який повільно відновлюється, і б'є недалеко.
public class FireExtinguisher : MonoBehaviour
{
    [Tooltip("Порожньо = дефолтний VFX_Foam з FireSystem")]
    [SerializeField] ParticleSystem foamPrefab;
    [SerializeField] Vector3 muzzleOffset = new Vector3(0.25f, -0.3f, 0.6f);
    [SerializeField] float particlesPerSecond = 120f;
    [SerializeField] float foamPerParticle = 0.04f;
    [SerializeField] float pushForce = 0.02f;
    [Tooltip("Секунд безперервного розпилення")]
    [SerializeField] float capacity = 6f;
    [Tooltip("Природне відновлення — повільне; повний заряд — біля пожежної машини (E)")]
    [SerializeField] float rechargePerSecond = 0.2f;
    [SerializeField] LayerMask hitMask = ~0;

    public bool IsSpraying { get; private set; }
    public float Charge { get; private set; }
    public float Charge01 => capacity > 0f ? Charge / capacity : 0f;

    ParticleSystem stream;
    AudioSource loop;
    bool empty;

    void Awake() => Charge = capacity;

    public bool IsFull => Charge >= capacity - 0.01f;

    public void Refill()
    {
        Charge = capacity;
        empty = false;
    }

    void Start()
    {
        if (!foamPrefab && FireSystem.Instance) foamPrefab = FireSystem.Instance.foamVfx;
        if (!foamPrefab)
        {
            Debug.LogError("FireExtinguisher: немає префаба піни. Запусти Tools/Fire/Create VFX Prefabs", this);
            enabled = false;
            return;
        }

        stream = Instantiate(foamPrefab, transform);
        stream.transform.localPosition = muzzleOffset;
        stream.transform.localRotation = Quaternion.identity;

        var col = stream.collision;
        col.collidesWith = hitMask;
        col.sendCollisionMessages = true;

        var fs = FireSystem.Instance;
        if (fs && fs.cartoonFoam) CartoonFoam.Apply(stream);
        else if (fs && fs.packFoamMaterial)
        {
            // Піна = ті самі мультяшні клуби, що й дим вогню, тільки білі — одна стилістика на всю сцену
            FlammableVisuals.Restyle(stream, fs.packFoamMaterial, fs.packSmokeTiles);
            // Як і струмінь води: хмара піни їде з гравцем і повертається з прицілом
            PackWater.AttachFollowSpace(stream, transform, fs.packWaterStiffness);
        }

        var controller = GetComponentInParent<SimpleFPSController>();
        var ws = stream.gameObject.AddComponent<WaterStream>();
        ws.type = WaterStream.StreamType.Foam;
        ws.waterPerParticle = foamPerParticle;
        ws.pushForce = pushForce;
        ws.ignoreRoot = controller ? controller.transform : transform.root;
        // minImpactSpeed для піни НЕ ставимо: з Dampen = 1 Unity повідомляє швидкість уже ПІСЛЯ удару (≈0),
        // і фільтр відкидав би всі влучання. Повторних дотиків і так немає — FoamStick обнуляє швидкість налиплих.
        if (fs && fs.packFoamSplashPrefab && !fs.cartoonFoam)
        {
            ws.splashPrefab = fs.packFoamSplashPrefab;
            ws.splashScale = fs.packFoamSplashScale;
        }

        if (FireSystem.Instance && FireSystem.Instance.foamLoopClip)
        {
            loop = stream.gameObject.AddComponent<AudioSource>();
            loop.clip = FireSystem.Instance.foamLoopClip;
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
        bool wants = mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;

        // Порожній — мовчить, доки не набереться 30% і гравець не відпустить кнопку
        if (Charge <= 0f) empty = true;
        if (empty && !wants && Charge >= capacity * 0.3f) empty = false;
        IsSpraying = wants && !empty;

        if (IsSpraying) Charge = Mathf.Max(0f, Charge - Time.deltaTime);
        else Charge = Mathf.Min(capacity, Charge + rechargePerSecond * Time.deltaTime);

        SetRate(IsSpraying ? particlesPerSecond : 0f);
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

    void OnGUI()
    {
        // Шкала заряду внизу по центру
        float w = Screen.width * 0.2f, h = Screen.height * 0.015f;
        var r = new Rect((Screen.width - w) / 2f, Screen.height * 0.92f, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.5f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Charge01 > 0.25f ? new Color(0.9f, 0.95f, 1f, 0.9f) : new Color(1f, 0.35f, 0.2f, 0.9f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width * Charge01, r.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
        if (empty)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(Screen.height * 0.02f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.LowerCenter
            };
            GUI.Label(new Rect(0, r.y - Screen.height * 0.04f, Screen.width, Screen.height * 0.035f), "ПОРОЖНІЙ", style);
        }
    }
}
