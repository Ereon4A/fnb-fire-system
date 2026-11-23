using UnityEngine;
using UnityEngine.InputSystem;

/// Гравець, що горить. Вішається на Player разом із Flammable (матеріал FM_Player).
/// Гравець загоряється тим самим теплом, що й будь-який об'єкт: від предмета в руках,
/// від сусіднього вогню, від вибуху. Окремої логіки "підпалити гравця" немає.
///
/// Поки горить: бігає швидше, випускає предмет із рук, сам підпалює все поруч.
/// Загасити: вода (напарник), "stop, drop & roll" (утримувати Ctrl) або само згасне через maxBurnTime.
[RequireComponent(typeof(Flammable))]
public class PlayerFire : MonoBehaviour
{
    [SerializeField] float burningSpeedMultiplier = 1.4f;
    [Tooltip("Страховка: через стільки секунд вогонь на гравці гасне сам")]
    [SerializeField] float maxBurnTime = 10f;

    [Header("Stop, drop & roll (Ctrl)")]
    [SerializeField] float rollCooling = 300f;
    [SerializeField] float rollCameraDrop = 0.9f;
    [SerializeField] float rollAngle = 35f;
    [SerializeField] float rollFrequency = 1.5f;

    [Header("First-person flames")]
    [SerializeField] Vector3 flamesOffset = new Vector3(0f, -0.7f, 0.7f);
    [SerializeField] float flamesRate = 60f;

    public bool IsRolling { get; private set; }

    Flammable flammable;
    SimpleFPSController controller;
    PhysicsGrabber grabber;
    Transform cam;
    ParticleSystem flames;
    PackFire packFlames;
    float burnTime;
    float rollWeight;
    float rollPhase;

    void Awake()
    {
        flammable = GetComponent<Flammable>();
        controller = GetComponent<SimpleFPSController>();
        grabber = GetComponentInChildren<PhysicsGrabber>();
        var c = GetComponentInChildren<Camera>();
        cam = c ? c.transform : null;
        flammable.Ignited += OnIgnited;
    }

    void OnDestroy()
    {
        if (flammable) flammable.Ignited -= OnIgnited;
    }

    void Start()
    {
        // Полум'я внизу екрана — гравець бачить, що горить, навіть не дивлячись на себе
        var fs = FireSystem.Instance;
        int playerLayer = LayerMask.NameToLayer("Player"); // дзеркало цей шар не бачить
        if (fs && fs.fireVfxPrefab && cam)
        {
            packFlames = PackFire.Create(fs.fireVfxPrefab, cam, new Vector3(1.2f, 0.15f, 0.3f), 2f, 0.5f, false, playerLayer);
            packFlames.Root.localPosition = flamesOffset + Vector3.down * 0.1f;
            packFlames.Root.localRotation = Quaternion.identity;
        }
        else if (fs && fs.fireVfx && cam)
        {
            flames = Instantiate(fs.fireVfx, cam);
            flames.transform.localPosition = flamesOffset;
            flames.transform.localRotation = Quaternion.identity;
            var shape = flames.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.2f, 0.2f, 0.3f);
            SetRate(0f);
        }
    }

    void OnIgnited(Flammable f)
    {
        burnTime = 0f;
        if (grabber) grabber.Drop();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        bool burning = flammable.IsBurning;
        var kb = Keyboard.current;

        IsRolling = burning && kb != null && kb.leftCtrlKey.isPressed;

        if (burning)
        {
            burnTime += dt;
            if (IsRolling) flammable.Cool(rollCooling * dt);
            if (burnTime > maxBurnTime) flammable.Cool(10000f);
        }

        if (controller)
        {
            controller.SpeedMultiplier = IsRolling ? 0f : burning ? burningSpeedMultiplier : 1f;

            rollWeight = Mathf.MoveTowards(rollWeight, IsRolling ? 1f : 0f, dt * 4f);
            if (IsRolling) rollPhase += dt * rollFrequency * Mathf.PI * 2f;
            controller.CameraRoll = Mathf.Sin(rollPhase) * rollAngle * rollWeight;
            controller.CameraHeightOffset = -rollCameraDrop * rollWeight;
        }

        SetRate(burning ? flamesRate * (0.3f + flammable.Intensity) : 0f);
        packFlames?.SetIntensity(burning ? 0.4f + 0.6f * flammable.Intensity : 0f);
    }

    void SetRate(float rate)
    {
        if (!flames) return;
        var em = flames.emission;
        em.rateOverTime = rate;
        if (rate > 0f && !flames.isPlaying) flames.Play();
    }

    void OnGUI()
    {
        if (!flammable.IsBurning) return;

        float a = 0.12f + 0.12f * Mathf.PingPong(Time.time * 4f, 1f);
        GUI.color = new Color(1f, 0.3f, 0f, a);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(Screen.height * 0.035f),
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold
        };
        string text = IsRolling ? "КОТИСЯ!" : "ТИ ГОРИШ!  Тримай Ctrl — впади й покотися";
        GUI.Label(new Rect(0, Screen.height * 0.75f, Screen.width, Screen.height * 0.1f), text, style);
    }
}
