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
            var col = e.colliderComponent as Collider;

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
