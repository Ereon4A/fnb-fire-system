using UnityEngine;
using UnityEngine.InputSystem;

/// Підняти / кинути фізичний предмет. Вішається на камеру.
/// E — взяти/покласти, Q — кинути.
/// Предмет тримається через швидкість Rigidbody, а не через parent:
/// він і далі б'ється об стіни й штовхає інші об'єкти, а не проходить крізь них.
public class PhysicsGrabber : MonoBehaviour
{
    [SerializeField] float reach = 3f;
    [SerializeField] float holdDistance = 1.8f;
    [SerializeField] float maxMass = 20f;
    [SerializeField] float followSpeed = 12f;
    [Tooltip("Імпульс кидка. Легкі предмети летять далі, важкі — ближче")]
    [SerializeField] float throwImpulse = 12f;
    [SerializeField] LayerMask grabMask = ~0;

    public Rigidbody Held { get; private set; }

    bool oldGravity;
    RigidbodyInterpolation oldInterpolation;

    Vector3 HoldPoint => transform.position + transform.forward * holdDistance;

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (Held && !Held.gameObject.activeInHierarchy) { Held = null; return; } // вибухнув у руках

        if (kb.eKey.wasPressedThisFrame)
        {
            if (Held) Drop();
            else TryGrab();
        }

        if (Held && kb.qKey.wasPressedThisFrame) Throw();

        // Застряг за перешкодою — відпускаємо
        if (Held && Vector3.Distance(Held.worldCenterOfMass, HoldPoint) > reach) Drop();
    }

    void FixedUpdate()
    {
        if (!Held) return;
        Vector3 toTarget = HoldPoint - Held.worldCenterOfMass;
        Held.linearVelocity = toTarget * followSpeed;
        Held.angularVelocity = Vector3.Lerp(Held.angularVelocity, Vector3.zero, 0.2f);
    }

    void TryGrab()
    {
        if (!Physics.Raycast(transform.position, transform.forward, out var hit, reach, grabMask, QueryTriggerInteraction.Ignore))
            return;

        var rb = hit.rigidbody;
        if (!rb || rb.isKinematic || rb.mass > maxMass) return;

        Held = rb;
        oldGravity = rb.useGravity;
        oldInterpolation = rb.interpolation;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    public void Drop()
    {
        if (!Held) return;
        Held.useGravity = oldGravity;
        Held.interpolation = oldInterpolation;
        Held = null;
    }

    void Throw()
    {
        var rb = Held;
        Drop();
        rb.AddForce(transform.forward * throwImpulse, ForceMode.Impulse);
        rb.AddTorque(Random.insideUnitSphere * throwImpulse * 0.3f, ForceMode.Impulse);
    }
}
