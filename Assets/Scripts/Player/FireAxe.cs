using UnityEngine;
using UnityEngine.InputSystem;

/// Пожежна сокира. Вішається на камеру поруч зі шлангом і вогнегасником (інструмент 3).
/// ЛКМ — замах і удар. Удар — промінь з центру екрана в момент, коли лезо "доходить":
///  - двері (BreakableDoor) — пошкодити шматки навколо точки удару;
///  - фізичний предмет — відкинути (сокирою можна збивати речі зі столу — хаос як годиться);
/// Утримання ЛКМ — б'є раз за разом.
public class FireAxe : MonoBehaviour
{
    [SerializeField] float reach = 2.4f;
    [Tooltip("Тривалість одного удару (замах + удар + повернення)")]
    [SerializeField] float swingTime = 0.6f;
    [Tooltip("Частка swingTime, на якій лезо влучає")]
    [SerializeField, Range(0f, 1f)] float impactAt = 0.4f;
    [SerializeField] float damage = 1f;
    [SerializeField] float pushForce = 5f;
    [SerializeField] LayerMask hitMask = ~0;

    /// 0..1 — фаза поточного удару; 1 — сокира в спокої (для анімації рук)
    public float SwingPhase => swinging ? Mathf.Clamp01(swingClock / swingTime) : 1f;
    /// Момент влучання (для тряски камери / звуку)
    public event System.Action<Vector3, bool> Impact;

    bool swinging, impactDone;
    float swingClock;
    Transform playerRoot;
    readonly RaycastHit[] hits = new RaycastHit[16];

    void Awake()
    {
        var c = GetComponentInParent<CharacterController>();
        playerRoot = c ? c.transform : transform.root;
    }

    void OnDisable() { swinging = false; }

    void Update()
    {
        var mouse = Mouse.current;
        bool held = mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;

        if (!swinging && held)
        {
            swinging = true; impactDone = false; swingClock = 0f;
            var fs = FireSystem.Instance;
            if (fs) FireAudio.PlayAt(fs.axeSwingClip, transform.position + transform.forward * 0.5f, 0.5f, 0.15f);
        }
        if (!swinging) return;

        swingClock += Time.deltaTime;
        if (!impactDone && swingClock >= swingTime * impactAt) { impactDone = true; DoHit(); }
        if (swingClock >= swingTime) swinging = false;
    }

    void DoHit()
    {
        var ray = new Ray(transform.position, transform.forward);
        int n = Physics.RaycastNonAlloc(ray, hits, reach, hitMask, QueryTriggerInteraction.Ignore);
        // Найближче влучання, що не належить самому гравцю
        int best = -1;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].collider.transform.IsChildOf(playerRoot)) continue;
            if (best < 0 || hits[i].distance < hits[best].distance) best = i;
        }
        if (best < 0) { Impact?.Invoke(Vector3.zero, false); return; }

        var h = hits[best];
        var door = h.collider.GetComponentInParent<BreakableDoor>();
        if (door) door.Hit(h.point, transform.forward, damage);
        else if (h.rigidbody && !h.rigidbody.isKinematic)
            h.rigidbody.AddForceAtPosition(transform.forward * pushForce, h.point, ForceMode.Impulse);

        var fs = FireSystem.Instance;
        if (fs) FireAudio.PlayAt(fs.axeHitClip, h.point, 0.9f, 0.12f);
        Impact?.Invoke(h.point, true);
    }
}
