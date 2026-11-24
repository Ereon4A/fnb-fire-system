using System.Collections.Generic;
using UnityEngine;

/// Гравець розкидає уламки ногами, а не застрягає в них.
///
/// Проблема: CharacterController — не фізичне тіло; купа дощок під ногами для нього — стіна/сходинки,
/// на яких він чіпляється. Рішення: уламки не блокують гравця (Physics.IgnoreCollision з його контролером),
/// але й не пролітають крізь нього як привиди — цей скрипт штовхає кожен уламок, у який гравець заходить,
/// у бік руху. Уламки й далі повноцінно фізичні: падають, б'ються між собою, об стіни, їх можна взяти (E).
[RequireComponent(typeof(CharacterController))]
public class DebrisPusher : MonoBehaviour
{
    public float pushStrength = 6f;
    public float kickUp = 1.5f;

    static readonly List<Rigidbody> all = new();
    CharacterController cc;
    readonly Collider[] buf = new Collider[32];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    void Awake() => cc = GetComponent<CharacterController>();

    /// Зареєструвати уламок: гравець крізь нього проходить, але штовхає його
    public static void Register(Rigidbody rb)
    {
        var player = Object.FindAnyObjectByType<SimpleFPSController>();
        if (!player) return;
        var pcc = player.GetComponent<CharacterController>();
        foreach (var c in rb.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(c, pcc, true);
        if (!player.GetComponent<DebrisPusher>()) player.gameObject.AddComponent<DebrisPusher>();
        all.Add(rb);
    }

    void FixedUpdate()
    {
        if (all.Count == 0) return;
        all.RemoveAll(r => !r);

        Vector3 c = transform.TransformPoint(cc.center);
        float half = Mathf.Max(0f, cc.height / 2f - cc.radius);
        Vector3 p0 = c + Vector3.up * half, p1 = c - Vector3.up * half;
        int n = Physics.OverlapCapsuleNonAlloc(p0, p1, cc.radius + 0.1f, buf, ~0, QueryTriggerInteraction.Ignore);

        Vector3 v = cc.velocity; v.y = 0f;
        for (int i = 0; i < n; i++)
        {
            var rb = buf[i].attachedRigidbody;
            if (!rb || rb.isKinematic || !all.Contains(rb)) continue;
            Vector3 away = rb.worldCenterOfMass - c; away.y = 0f;
            Vector3 dir = (away.normalized + v * 0.15f).normalized;
            // Прискорення (не імпульс), щоб легкі тріски й важкі дошки розліталися природно, без вибухів
            rb.AddForce(dir * pushStrength + Vector3.up * kickUp * Mathf.Clamp01(v.magnitude / 3f), ForceMode.Acceleration);
            rb.WakeUp();
        }
    }
}
