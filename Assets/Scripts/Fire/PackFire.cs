using UnityEngine;

/// Обгортка над префабом вогню з паку (кілька систем частинок).
/// Масштабує частоту кожної системи від її власної базової — щоб вогонь розгорався й згасав
/// разом з температурою, — і розтягує емітери на потрібну площу.
public class PackFire
{
    public Transform Root { get; private set; }
    ParticleSystem[] systems;
    float[] baseRates;
    float area;

    public static PackFire Create(GameObject prefab, Transform parent, Vector3 boxSize, float area,
                                  float scale = 1f, bool worldSpace = true, int layer = -1)
    {
        var pf = new PackFire();
        pf.Root = Object.Instantiate(prefab, parent).transform;
        pf.Root.name = "PackFire";
        pf.Root.localScale = Vector3.one * scale;
        pf.area = area;
        pf.systems = pf.Root.GetComponentsInChildren<ParticleSystem>(true);
        pf.baseRates = new float[pf.systems.Length];

        for (int i = 0; i < pf.systems.Length; i++)
        {
            var ps = pf.systems[i];
            var em = ps.emission;
            pf.baseRates[i] = em.rateOverTimeMultiplier;
            em.rateOverTimeMultiplier = 0f;

            var main = ps.main;
            main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.maxParticles = Mathf.CeilToInt(main.maxParticles * Mathf.Max(1f, area) * 1.5f);

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = Vector3.zero;
            shape.rotation = Vector3.zero;
            shape.scale = boxSize / Mathf.Max(0.01f, scale);
        }

        if (layer >= 0)
            foreach (var t in pf.Root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        return pf;
    }

    /// k: 0 — не горить, 1 — повна інтенсивність
    public void SetIntensity(float k)
    {
        float m = k * area;
        for (int i = 0; i < systems.Length; i++)
        {
            var em = systems[i].emission;
            em.rateOverTimeMultiplier = baseRates[i] * m;
            if (m > 0f && !systems[i].isPlaying) systems[i].Play();
        }
    }

    /// Ставить у світову позицію; язики завжди вгору
    public void Place(Vector3 worldPos)
    {
        if (Root) Root.SetPositionAndRotation(worldPos, Quaternion.identity);
    }
}
