using UnityEngine;

/// Мультяшний струмінь як у трейлері: суцільна блакитна стрічка по балістичній дузі
/// від брандспойта до першої перешкоди. Чисто візуальна — гасять, як і раніше, частинки.
/// Струмінь "вилітає" з брандспойта при натисканні й "відривається" при відпусканні.
[RequireComponent(typeof(LineRenderer))]
public class WaterRibbon : MonoBehaviour
{
    public Transform muzzle;
    public float speed = 15f;
    public LayerMask hitMask = ~0;
    public float startWidth = 0.05f, endWidth = 0.2f;

    const int Samples = 24;
    const float MaxTime = 2f, Step = 0.02f;

    LineRenderer lr;
    readonly Vector3[] pts = new Vector3[Samples];
    bool spraying;
    float sprayTime, releaseTime;
    Vector3 p0, v0;
    float flow;

    void Awake()
    {
        lr = GetComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 0;
        lr.alignment = LineAlignment.View;
        lr.textureMode = LineTextureMode.Tile;
        lr.numCapVertices = 4;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.widthCurve = new AnimationCurve(new Keyframe(0f, startWidth), new Keyframe(0.35f, endWidth * 0.75f), new Keyframe(1f, endWidth));
    }

    public void SetSpraying(bool on)
    {
        if (on && !spraying) sprayTime = 0f;
        if (!on && spraying) releaseTime = 0f;
        spraying = on;
    }

    void LateUpdate()
    {
        if (!muzzle) return;
        float dt = Time.deltaTime;

        if (spraying)
        {
            sprayTime += dt;
            p0 = muzzle.position;
            v0 = muzzle.forward * speed;
        }
        else releaseTime += dt;

        // Де дуга вперше вдаряється в перешкоду
        float hitT = MaxTime;
        Vector3 prev = p0;
        for (float t = Step; t <= MaxTime; t += Step)
        {
            Vector3 p = At(t);
            if (Physics.Linecast(prev, p, out var hit, hitMask, QueryTriggerInteraction.Ignore))
            {
                hitT = t - Step + Step * (hit.distance / Mathf.Max(1e-4f, Vector3.Distance(prev, p)));
                break;
            }
            prev = p;
        }

        // Голова струменя летить зі швидкістю води; після відпускання хвіст наздоганяє голову
        float tStart = spraying ? 0f : releaseTime;
        float tEnd = Mathf.Min(hitT, spraying ? sprayTime : sprayTime + releaseTime);
        if (tEnd - tStart < 0.01f)
        {
            lr.positionCount = 0;
            return;
        }

        lr.positionCount = Samples;
        for (int i = 0; i < Samples; i++)
            pts[i] = At(Mathf.Lerp(tStart, tEnd, i / (float)(Samples - 1)));
        lr.SetPositions(pts);

        flow += dt * 4f; // текстура "тече" від брандспойта
        if (lr.sharedMaterial) lr.material.mainTextureOffset = new Vector2(-flow, 0f);
    }

    Vector3 At(float t) => p0 + v0 * t + 0.5f * Physics.gravity * t * t;
}
