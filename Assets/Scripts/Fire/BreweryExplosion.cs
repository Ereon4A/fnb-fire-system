using System.Collections.Generic;
using UnityEngine;

/// Пивзавод: якщо він горить довго і його не гасять — бродильні чани не витримують і завод вибухає.
/// Перед вибухом чани трусяться (останні секунди) — є шанс встигнути полити.
/// Після вибуху чани й вивіска злітають у повітря фізичними уламками, вибухова хвиля
/// штовхає пожежника й підпалює все довкола. Сам корпус лишається і догоряє.
[RequireComponent(typeof(Flammable))]
public class BreweryExplosion : MonoBehaviour
{
    [Tooltip("Скільки секунд завод має горіти без гасіння до вибуху")]
    public float fuse = 12f;
    [Tooltip("Останні секунди перед вибухом чани трусяться — попередження")]
    public float warning = 3.5f;
    public float radius = 14f;
    public float force = 35f;
    public float heat = 900f;
    public float vfxScale = 4f;
    [Tooltip("Частини, що злітають у повітря (чани, вивіска). Заповнюється інструментом, можна правити вручну")]
    public Transform[] flingParts;
    [Tooltip("Модель суцільна і відривати нічого — замість частин вилітають уламки-брили")]
    public int debrisCount = 16;

    Flammable flammable;
    float burnTime;
    bool exploded;
    readonly List<Vector3> basePos = new List<Vector3>();

    void Awake()
    {
        flammable = GetComponent<Flammable>();
        if (flingParts == null) flingParts = new Transform[0];
        foreach (var p in flingParts) basePos.Add(p ? p.localPosition : Vector3.zero);
    }

    void Update()
    {
        if (exploded) return;
        // Горить — "запал" тліє; загасили — поволі холоне назад
        burnTime = flammable.IsBurning ? burnTime + Time.deltaTime : Mathf.Max(0f, burnTime - Time.deltaTime * 0.5f);

        float k = Mathf.InverseLerp(fuse - warning, fuse, burnTime);
        for (int i = 0; i < flingParts.Length; i++)
            if (flingParts[i]) flingParts[i].localPosition = basePos[i] + (k > 0f ? Random.insideUnitSphere * 0.06f * k : Vector3.zero);

        if (burnTime >= fuse) Explode();
    }

    void Explode()
    {
        exploded = true;
        var b = flammable.WorldBounds;
        Vector3 center = b.center;

        // Ударна хвиля: штовхає фізику й пожежника, підпалює сусідів, трясе камеру (FireSystem.Explode)
        var m = ScriptableObject.CreateInstance<FireMaterial>();
        m.explosionRadius = radius;
        m.explosionForce = force;
        m.explosionHeat = heat;
        FireSystem.Explode(center, m, flammable);

        var fs = FireSystem.Instance;
        if (fs && fs.explosionVfx)
        {
            Spawn(fs.explosionVfx, center, vfxScale);
            foreach (var p in flingParts) if (p) Spawn(fs.explosionVfx, p.position, vfxScale * 0.6f);
        }
        if (fs && fs.explosionClip) Boom(fs.explosionClip, center);

        // Спершу відриваємо частини від заводу і перезбираємо його колайдери — інакше "завод" (вогонь на ньому,
        // його габарити) тягнувся б за уламками по всій вулиці
        foreach (var p in flingParts) if (p) p.SetParent(null, true);
        flammable.RefreshColliders();
        foreach (var p in flingParts) if (p) Fling(p, center);
        if (flingParts.Length == 0) SpawnDebris(b);
    }

    /// Суцільна модель (корпус, чани й кухоль — один меш): відірвати шматок не можна,
    /// тож вибух "виносить" уламки — обгорілі, цегляні й сталеві брили з верхньої частини заводу
    void SpawnDebris(Bounds b)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit"); // точно є в білді — ним намальована вся сцена
        if (!sh) return;
        Color[] colors = { new Color(0.12f, 0.1f, 0.09f), new Color(0.75f, 0.38f, 0.2f), new Color(0.6f, 0.62f, 0.64f) };
        var mats = new Material[colors.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            mats[i] = new Material(sh);
            mats[i].SetColor("_BaseColor", colors[i]);
        }
        for (int i = 0; i < debrisCount; i++)
        {
            var go = GameObject.CreatePrimitive(i % 4 == 3 ? PrimitiveType.Cylinder : PrimitiveType.Cube);
            go.name = "BreweryDebris";
            Destroy(go.GetComponent<Collider>());
            go.AddComponent<BoxCollider>();
            go.GetComponent<MeshRenderer>().sharedMaterial = mats[i % 2 == 0 ? 0 : (i % 3 == 0 ? 2 : 1)]; // більшість — обгоріле
            float size = Random.Range(0.3f, 1.1f);
            go.transform.localScale = new Vector3(size, size * Random.Range(0.4f, 1f), size * Random.Range(0.5f, 1.2f));
            go.transform.SetPositionAndRotation(
                new Vector3(Random.Range(b.min.x, b.max.x) * 0.5f + b.center.x * 0.5f, Mathf.Lerp(b.center.y, b.max.y, Random.value), Random.Range(b.min.z, b.max.z) * 0.5f + b.center.z * 0.5f),
                Random.rotation);
            var body = go.AddComponent<Rigidbody>();
            body.mass = 30f * size;
            Vector3 dir = go.transform.position - b.center; dir.y = 0f;
            dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Random.insideUnitSphere;
            body.linearVelocity = dir * Random.Range(5f, 11f) + Vector3.up * Random.Range(8f, 16f);
            body.angularVelocity = Random.insideUnitSphere * 6f;
            DebrisPusher.Register(body);
        }
    }

    static void Spawn(GameObject vfx, Vector3 at, float scale)
    {
        var go = Instantiate(vfx, at, Quaternion.identity);
        go.transform.localScale *= scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy; // інакше масштаб префаба ігнорується
        }
        Destroy(go, 8f);
    }

    /// Вибух заводу — нижчий і гучніший за звичайний, і чути його далеко
    static void Boom(AudioClip clip, Vector3 at)
    {
        var go = new GameObject("SFX_BreweryBoom");
        go.transform.position = at;
        var a = go.AddComponent<AudioSource>();
        a.clip = clip;
        a.pitch = 0.6f;
        a.volume = 1f;
        a.spatialBlend = 0.6f; // частково "в голові" — щоб гупнуло, навіть якщо стоїш далеко
        a.minDistance = 10f;
        a.maxDistance = 120f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.Play();
        Destroy(go, clip.length / a.pitch + 0.2f);
    }

    void Fling(Transform part, Vector3 center)
    {
        // Свої (неопуклі) колайдери в польоті не годяться — ставимо коробку по габаритах частини
        var rs = part.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds rb = rs[0].bounds;
        foreach (var r in rs) rb.Encapsulate(r.bounds);
        foreach (var c in part.GetComponentsInChildren<Collider>()) Destroy(c);
        var box = part.gameObject.AddComponent<BoxCollider>();
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? rb.min.x : rb.max.x, (i & 2) == 0 ? rb.min.y : rb.max.y, (i & 4) == 0 ? rb.min.z : rb.max.z);
            var lp = part.InverseTransformPoint(corner);
            min = Vector3.Min(min, lp); max = Vector3.Max(max, lp);
        }
        box.center = (min + max) * 0.5f;
        box.size = max - min;

        var body = part.gameObject.AddComponent<Rigidbody>();
        body.mass = 80f;
        body.linearDamping = 0.05f;
        Vector3 dir = rb.center - center; dir.y = 0f;
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Random.insideUnitSphere;
        body.linearVelocity = dir * Random.Range(4f, 8f) + Vector3.up * Random.Range(12f, 17f);
        body.angularVelocity = Random.insideUnitSphere * 3f;
        DebrisPusher.Register(body); // уламок, що впав на пожежника, не замурує його
    }
}
