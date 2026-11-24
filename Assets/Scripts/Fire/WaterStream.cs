using System.Collections.Generic;
using UnityEngine;

/// Висить на системі частинок води. Кожна частинка, що влучила в колайдер,
/// мочить/охолоджує Flammable і штовхає Rigidbody.
[RequireComponent(typeof(ParticleSystem))]
public class WaterStream : MonoBehaviour
{
    public enum StreamType { Water, Foam }
    public StreamType type = StreamType.Water;
    public float waterPerParticle = 0.03f;
    public float pushForce = 0.06f;
    [Tooltip("Ігнорувати колізії з цим об'єктом і дочірніми (гравець)")]
    public Transform ignoreRoot;
    [Tooltip("Бризки з паку в точці влучання (порожньо — без бризок)")]
    public GameObject splashPrefab;
    public float splashScale = 0.3f;
    [Tooltip("Не частіше ніж раз на стільки секунд — 150 крапель/с інакше дали б 150 бризок")]
    public float splashInterval = 0.07f;
    [Tooltip("Ігнорувати дотики, повільніші за це (м/с): частинка, що лежить на поверхні, не мочить її щокадру")]
    public float minImpactSpeed = 0f;
    float nextSplash;

    ParticleSystem ps;
    readonly List<ParticleCollisionEvent> events = new();

    void Awake() => ps = GetComponent<ParticleSystem>();

    void OnParticleCollision(GameObject other)
    {
        if (ignoreRoot && other.transform.IsChildOf(ignoreRoot)) return;

        int n = ps.GetCollisionEvents(other, events);
        for (int i = 0; i < n; i++)
        {
            var e = events[i];
            if (minImpactSpeed > 0f && e.velocity.sqrMagnitude < minImpactSpeed * minImpactSpeed) continue;
            var col = e.colliderComponent as Collider;

            if (splashPrefab && Time.time >= nextSplash)
            {
                nextSplash = Time.time + splashInterval;
                PackWater.Splash(splashPrefab, e.intersection, e.normal, splashScale);
            }

            if (col && FireSystem.TryGet(col, out var f))
            {
                if (type == StreamType.Water) f.ApplyWater(waterPerParticle);
                else f.ApplyFoam(waterPerParticle);
            }

            var rb = col ? col.attachedRigidbody : other.GetComponent<Rigidbody>();
            if (rb && !rb.isKinematic)
                rb.AddForceAtPosition(e.velocity * pushForce, e.intersection, ForceMode.Impulse);
        }
    }
}
