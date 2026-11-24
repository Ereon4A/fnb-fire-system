using UnityEngine;

/// Тіло гравця (модель пожежника). Видно лише в дзеркалі й по тіні:
/// головна камера не рендерить шар PlayerBody.
/// Анімацію ходьби/бігу веде швидкість CharacterController, а коли гравець горить —
/// на тілі з'являється вогонь (у дзеркалі видно, що ти палаєш).
[DefaultExecutionOrder(-50)]
public class PlayerBody : MonoBehaviour
{
    [SerializeField] float fireRate = 50f;

    [Header("Інструменти в руці (видно в дзеркалі)")]
    public Transform hand;
    public GameObject hoseProp;
    public GameObject extinguisherProp;
    public GameObject axeProp;
    [SerializeField] Vector3 propOffset = new Vector3(0f, 0f, 0.06f);
    [SerializeField] float propPitch = 10f;
    [Header("Сокира в дзеркалі")]
    [SerializeField] float axeTilt = 25f;
    [SerializeField] float axeRoll = 12f;
    [SerializeField] Vector3 axeOffset = new Vector3(0.02f, 0f, 0.16f);

    static readonly int SpeedId = Animator.StringToHash("Speed");

    Animator anim;
    CharacterController cc;
    Flammable flammable;
    ParticleSystem fire;
    PackFire packFire;
    ToolSwitcher switcher;
    FireAxe axe;
    Transform aimCam;
    LineRenderer connector;
    [SerializeField] Vector3 hoseHip = new Vector3(0.18f, 0.85f, 0.06f);
    bool IkMode => anim && anim.isHuman;

    /// Хвіст брандспойта в руці — сюди під'єднується рукав від гідранта
    public Transform HoseTail { get; private set; }
    float speed;
    Vector3 bodyCenterOffset;

    void Awake()
    {
        anim = GetComponentInChildren<Animator>();
        if (anim)
        {
            anim.applyRootMotion = false; // гуманоїдні кліпи інакше зсували б модель
            if (anim.isHuman)
            {
                var ik = anim.GetComponent<BodyIK>();
                if (!ik) ik = anim.gameObject.AddComponent<BodyIK>();
                ik.body = this;
            }
        }
        cc = GetComponentInParent<CharacterController>();
        flammable = GetComponentInParent<Flammable>();
        var player = GetComponentInParent<SimpleFPSController>();
        if (player) switcher = player.GetComponentInChildren<ToolSwitcher>();
        if (player) axe = player.GetComponentInChildren<FireAxe>(true);
        if (switcher) aimCam = switcher.transform; // камера гравця — звідти нахил погляду
        if (hoseProp)
        {
            HoseTail = new GameObject("HoseTail").transform;
            if (IkMode)
            {
                // У режимі IK брандспойт перед грудьми. Якщо рукав кріпити прямо до нього, то, дивлячись униз,
                // бачиш широку стрічку просто під камерою. Тому рукав від гідранта закінчується на стегні,
                // а відрізок "брандспойт → стегно" малює окрема лінія на шарі тіла — її видно лише в дзеркалі.
                HoseTail.SetParent(transform, false);
                var go = new GameObject("HoseConnector");
                go.transform.SetParent(transform, false);
                go.layer = gameObject.layer;
                connector = go.AddComponent<LineRenderer>();
                connector.positionCount = 3;
                connector.useWorldSpace = true;
                connector.widthMultiplier = 0.07f;
                connector.numCornerVertices = 3;
                connector.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else
            {
                HoseTail.SetParent(hoseProp.transform, false);
                HoseTail.localPosition = new Vector3(0f, 0f, -0.08f);
            }
        }
    }

    void Start()
    {
        var fs = FireSystem.Instance;
        if (fs && fs.fireVfxPrefab && transform.parent)
        {
            var bb = BodyBounds();
            packFire = PackFire.Create(fs.fireVfxPrefab, transform.parent,
                new Vector3(bb.size.x * 0.6f, bb.size.y * 0.8f, bb.size.z * 0.6f), 1.5f, 1f, true, gameObject.layer);
            bodyCenterOffset = bb.center - transform.parent.position;
            // Авторський ефект росте від основи — ставимо її на рівень стегон, щоб язики охоплювали тулуб
            if (packFire.KeepShapes) bodyCenterOffset.y -= bb.size.y * 0.25f;
            return;
        }
        if (!fs || !fs.fireVfx || !transform.parent) return;

        // Вогонь — на корені гравця (масштаб 1), розміром з тіло
        var b = BodyBounds();
        fire = Instantiate(fs.fireVfx, transform.parent);
        fire.transform.position = b.center;
        fire.transform.rotation = Quaternion.identity;
        var shape = fire.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(b.size.x * 0.7f, b.size.y * 0.9f, b.size.z * 0.7f);
        foreach (var t in fire.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
        var em = fire.emission;
        em.rateOverTime = 0f;
    }

    void LateUpdate()
    {
        if (IkMode) return; // у режимі IK інструменти ставить PlaceProps() в Update — до анімації
        int tool = switcher ? switcher.Current : 0;
        if (hoseProp) hoseProp.SetActive(tool == 0);
        if (extinguisherProp) extinguisherProp.SetActive(tool == 1);

        // Обидва інструменти позиціонуємо завжди — рукав тримається за хвіст брандспойта навіть коли він схований
        Vector3 fwd = transform.forward;
        var rot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(propPitch, 0f, 0f);
        Vector3 anchor = hand ? hand.position : transform.position + Vector3.up * 1.0f + transform.right * 0.25f;
        Vector3 p = anchor + rot * propOffset;
        if (hoseProp) hoseProp.transform.SetPositionAndRotation(p, rot);
        if (extinguisherProp) extinguisherProp.transform.SetPositionAndRotation(p, rot);

        // Сокира в дзеркалі: та сама модель, що в руках від першої особи, і той самий удар
        if (axeProp)
        {
            axeProp.SetActive(tool == 2);
            float ph = axe ? axe.SwingPhase : 1f, angle;
            if (ph < 0.3f) angle = Mathf.Lerp(0f, -40f, ph / 0.3f);
            else if (ph < 0.42f) angle = Mathf.Lerp(-40f, 65f, (ph - 0.3f) / 0.12f);
            else angle = Mathf.Lerp(65f, 0f, (ph - 0.42f) / 0.58f);
            // Нахил уперед (вершина сокири перед обличчям, а не за спиною) + трохи вбік від тіла
            var arot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(axeTilt + angle, 0f, -axeRoll);
            axeProp.transform.SetPositionAndRotation(anchor + rot * axeOffset, arot);
        }
    }

    Bounds BodyBounds()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position + Vector3.up, new Vector3(0.5f, 1.8f, 0.4f));
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // ---------- Режим IK (гуманоїд): інструмент перед тілом, руки тягнуться до нього ----------

    // Точки хвату в локальних координатах інструментів
    static readonly Vector3 HoseGripR = new Vector3(0f, -0.02f, -0.03f), HoseGripL = new Vector3(0f, -0.02f, 0.13f);
    static readonly Vector3 ExtGripR = new Vector3(0f, 0f, 0f), ExtGripL = new Vector3(0f, -0.02f, 0.2f);
    static readonly Vector3 AxeGripR = new Vector3(0f, 0f, 0f), AxeGripL = new Vector3(0f, 0.28f, 0f);

    [Header("IK: де тримати інструмент (відносно ніг, у метрах)")]
    [SerializeField] Vector3 hoseHold = new Vector3(0.1f, 1.18f, 0.38f);
    [SerializeField] Vector3 extHold = new Vector3(0.2f, 1.02f, 0.32f);
    [SerializeField] Vector3 axeHold = new Vector3(0.16f, 1.0f, 0.34f);
    [SerializeField] Vector3 hosePark = new Vector3(0.22f, 0.85f, -0.18f);

    Vector3 Feet => cc ? new Vector3(transform.position.x, cc.bounds.min.y, transform.position.z) : transform.position;
    Quaternion Yaw => Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized, Vector3.up);

    float AimPitch()
    {
        if (!aimCam) return 0f;
        float p = Mathf.Asin(Mathf.Clamp(-aimCam.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        return Mathf.Clamp(p, -40f, 40f);
    }

    float AxeSwingAngle()
    {
        float ph = axe ? axe.SwingPhase : 1f;
        if (ph < 0.3f) return Mathf.Lerp(0f, -40f, ph / 0.3f);
        if (ph < 0.42f) return Mathf.Lerp(-40f, 65f, (ph - 0.3f) / 0.12f);
        return Mathf.Lerp(65f, 0f, (ph - 0.42f) / 0.58f);
    }

    void PlaceProps()
    {
        int tool = switcher ? switcher.Current : 0;
        if (hoseProp) hoseProp.SetActive(tool == 0);
        if (extinguisherProp) extinguisherProp.SetActive(tool == 1);
        if (axeProp) axeProp.SetActive(tool == 2);

        Vector3 feet = Feet;
        var yaw = Yaw;
        var aim = yaw * Quaternion.Euler(AimPitch(), 0f, 0f);
        // Брандспойт ставимо завжди — рукав тримається за його хвіст, навіть коли в руках інше.
        // Коли в руках не шланг — брандспойт "закинутий" за праве стегно, наконечником униз:
        // інакше кінець рукава висів би перед грудьми й лізь у кадр, коли дивишся вниз
        if (hoseProp)
        {
            if (tool == 0) hoseProp.transform.SetPositionAndRotation(feet + yaw * hoseHold, aim);
            else hoseProp.transform.SetPositionAndRotation(feet + yaw * hosePark, yaw * Quaternion.Euler(75f, 0f, 0f));

            Vector3 tail = hoseProp.transform.TransformPoint(new Vector3(0f, 0f, -0.08f));
            if (HoseTail) HoseTail.position = tool == 0 ? feet + yaw * hoseHip : tail;
            if (connector)
            {
                connector.enabled = tool == 0;
                if (tool == 0)
                {
                    if (!connector.sharedMaterial)
                    {
                        var rope = FindAnyObjectByType<HoseRope>();
                        var rl = rope ? rope.GetComponent<LineRenderer>() : null;
                        if (rl) connector.sharedMaterial = rl.sharedMaterial;
                    }
                    Vector3 hip = HoseTail.position;
                    connector.SetPosition(0, tail);
                    connector.SetPosition(1, Vector3.Lerp(tail, hip, 0.5f) + Vector3.down * 0.12f); // невелике провисання
                    connector.SetPosition(2, hip);
                }
            }
        }
        if (extinguisherProp) extinguisherProp.transform.SetPositionAndRotation(feet + yaw * extHold, aim);
        if (axeProp)
            axeProp.transform.SetPositionAndRotation(feet + yaw * axeHold,
                yaw * Quaternion.Euler(30f + AimPitch() * 0.5f + AxeSwingAngle(), 0f, 25f)); // по діагоналі через груди
    }

    /// Для BodyIK: куди тягнути руки. false — інструмента в руках немає
    public bool GetGrips(out Vector3 right, out Vector3 left, out Vector3 rElbow, out Vector3 lElbow)
    {
        Vector3 feet = Feet;
        var yaw = Yaw;
        rElbow = feet + yaw * new Vector3(0.45f, 1.05f, -0.05f);
        lElbow = feet + yaw * new Vector3(-0.45f, 1.05f, -0.05f);
        right = left = feet + Vector3.up;
        int tool = switcher ? switcher.Current : 0;
        Transform t = tool == 0 && hoseProp ? hoseProp.transform : tool == 1 && extinguisherProp ? extinguisherProp.transform : tool == 2 && axeProp ? axeProp.transform : null;
        if (!t) return false;
        Vector3 r = tool == 0 ? HoseGripR : tool == 1 ? ExtGripR : AxeGripR;
        Vector3 l = tool == 0 ? HoseGripL : tool == 1 ? ExtGripL : AxeGripL;
        right = t.TransformPoint(r);
        left = t.TransformPoint(l);
        return true;
    }

    void Update()
    {
        if (IkMode) PlaceProps();
        Vector3 v = cc ? cc.velocity : Vector3.zero;
        float target = new Vector2(v.x, v.z).magnitude;
        speed = Mathf.Lerp(speed, target, Time.deltaTime * 10f);
        if (anim && anim.runtimeAnimatorController) anim.SetFloat(SpeedId, speed);

        if (packFire != null)
        {
            bool b = flammable && flammable.IsBurning;
            packFire.Place(transform.parent.position + bodyCenterOffset);
            packFire.SetIntensity(b ? 0.4f + 0.6f * flammable.Intensity : 0f);
        }

        if (fire)
        {
            bool burning = flammable && flammable.IsBurning;
            var em = fire.emission;
            em.rateOverTime = burning ? fireRate * (0.3f + flammable.Intensity) : 0f;
            if (burning && !fire.isPlaying) fire.Play();
        }
    }
}
