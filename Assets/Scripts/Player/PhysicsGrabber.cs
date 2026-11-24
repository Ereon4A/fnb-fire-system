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

    string prompt;
    FireExtinguisher extinguisher;
    float refilledUntil;
    string flashText;

    void Flash(string text) { if (string.IsNullOrEmpty(text)) return; flashText = text; refilledUntil = Time.time + 1.5f; }

    void Awake() => extinguisher = GetComponent<FireExtinguisher>();

    bool oldGravity;
    RigidbodyInterpolation oldInterpolation;

    Vector3 HoldPoint => transform.position + transform.forward * holdDistance;

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (Held && !Held.gameObject.activeInHierarchy) { Held = null; return; } // вибухнув у руках

        UpdatePrompt();
        if (HandleHydrant(kb)) return;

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

    // ---------- Гідрант: E на муфті — під'єднати; швидко жати E / Q на гідранті — вентиль ----------

    bool LookHydrant(out Hydrant hyd, out bool onLooseEnd, out bool onOutlet)
    {
        hyd = null; onLooseEnd = false; onOutlet = false;
        if (Held) return false;
        if (!Physics.Raycast(transform.position, transform.forward, out var hit, reach, grabMask, QueryTriggerInteraction.Ignore)) return false;
        hyd = hit.collider.GetComponentInParent<Hydrant>();
        if (!hyd) return false;
        onLooseEnd = hyd.IsLooseEnd(hit.collider);
        onOutlet = hyd.IsOutlet(hit.collider);
        return true;
    }

    bool HandleHydrant(Keyboard kb)
    {
        bool e = kb.eKey.wasPressedThisFrame, q = kb.qKey.wasPressedThisFrame;
        if (!(e || q) || !LookHydrant(out var hyd, out bool onEnd, out bool onOutlet)) return false;
        if (onEnd) { if (e) Flash(hyd.Connect()); return e; }
        if (onOutlet) { if (e) Flash(hyd.Disconnect()); return e; }
        if (e) hyd.Press(1f);
        if (q) hyd.Press(-1f);
        return true;
    }

    void UpdatePrompt()
    {
        prompt = null;
        if (Held) { prompt = "E — покласти    Q — кинути"; return; }
        if (!Physics.Raycast(transform.position, transform.forward, out var hit, reach, grabMask, QueryTriggerInteraction.Ignore)) return;
        var rb = hit.rigidbody;
        if (rb && !rb.isKinematic && rb.mass <= maxMass) { prompt = "E — взяти"; return; }
        var stove = hit.collider.GetComponentInParent<StoveBurner>();
        if (stove) { prompt = stove.isOn ? "E — вимкнути плиту" : "E — увімкнути плиту"; return; }
        var hydrant = hit.collider.GetComponentInParent<Hydrant>();
        if (hydrant)
        {
            prompt = hydrant.IsLooseEnd(hit.collider)
                     ? (hydrant.Valve > hydrant.maxConnectValve ? "Тиск занадто сильний — спершу прикрути вентиль (Q на гідранті)" : "E — під'єднати шланг до гідранта")
                   : hydrant.IsOutlet(hit.collider) ? "E — від'єднати шланг"
                   : hydrant.Prompt();
            return;
        }
        var station = hit.collider.GetComponentInParent<RefillStation>();
        // Підказка — лише коли вогнегасник у руках і є що заправляти
        if (station && extinguisher && extinguisher.enabled && !extinguisher.IsFull) prompt = "E — заправити вогнегасник";
    }

    void OnGUI()
    {
        if (GameHUD.ResultShown) return; // підказки взаємодії не лізуть на екран результату
        if (Time.time < refilledUntil)
        {
            var ok = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(Screen.height * 0.026f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.Label(new Rect(0, Screen.height * 0.6f, Screen.width, 50), flashText, ok);
        }
        if (string.IsNullOrEmpty(prompt)) return;
        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(Screen.height * 0.022f),
            alignment = TextAnchor.UpperCenter
        };
        GUI.Label(new Rect(0, Screen.height * 0.54f, Screen.width, 40), prompt, style);
    }

    void TryGrab()
    {
        if (!Physics.Raycast(transform.position, transform.forward, out var hit, reach, grabMask, QueryTriggerInteraction.Ignore))
            return;

        // Спершу — взаємодія з плитою (кинетичні об'єкти не підбираються)
        var stove = hit.collider.GetComponentInParent<StoveBurner>();
        if (stove && (!hit.rigidbody || hit.rigidbody.isKinematic)) { stove.Toggle(); return; }

        var station = hit.collider.GetComponentInParent<RefillStation>();
        if (station)
        {
            // Заправка — тільки з вогнегасником у руках; повний — коротко кажемо про це
            if (extinguisher && extinguisher.enabled)
            {
                if (extinguisher.IsFull) Flash("Вогнегасник повний");
                else { station.Refill(extinguisher); Flash("Вогнегасник заправлено!"); }
            }
            return;
        }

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
