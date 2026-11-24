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

    /// Хвіст брандспойта в руці — сюди під'єднується рукав від гідранта
    public Transform HoseTail { get; private set; }
    float speed;
    Vector3 bodyCenterOffset;

    void Awake()
    {
        anim = GetComponentInChildren<Animator>();
        cc = GetComponentInParent<CharacterController>();
        flammable = GetComponentInParent<Flammable>();
        var player = GetComponentInParent<SimpleFPSController>();
        if (player) switcher = player.GetComponentInChildren<ToolSwitcher>();
        if (player) axe = player.GetComponentInChildren<FireAxe>(true);
        if (hoseProp)
        {
            HoseTail = new GameObject("HoseTail").transform;
            HoseTail.SetParent(hoseProp.transform, false);
            HoseTail.localPosition = new Vector3(0f, 0f, -0.08f);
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

    void Update()
    {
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
