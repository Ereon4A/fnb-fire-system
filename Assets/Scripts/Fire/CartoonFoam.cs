using UnityEngine;

/// Піна як у трейлері Flame and Blame: непрозорі білі low-poly кульки, що вилітають з вогнегасника,
/// розбухають, налипають на все, у що влучили, і нагромаджуються в пухку "вату" (у трейлері нею
/// замуровують дверний проріз). Через кілька секунд кульки зменшуються й зникають.
///
/// Чому так, а не прозорим димом: піна в трейлері — це об'єм, а не туман; і саме налиплі кульки
/// показують гравцеві, що предмет уже вкритий плівкою піни й знову не займеться (це є в симуляції).
public static class CartoonFoam
{
    static Mesh sphere;
    static Material mat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { sphere = null; mat = null; }

    public static void Apply(ParticleSystem ps)
    {
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(6f, 8f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.2f);
        m.startRotation3D = true;
        m.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = Color.white;
        // Гравітацію дає FoamStick — лише кулькам у польоті; налиплі лишаються на місці.
        // Вбудовану гравітацію й силу вимикаємо, щоб налипле не сповзало.
        m.gravityModifier = 0f;
        var force = ps.forceOverLifetime; force.enabled = false;
        if (!ps.GetComponent<FoamStick>()) ps.gameObject.AddComponent<FoamStick>();
        // Світовий простір: налипла піна лишається там, куди влучила, навіть коли гравець пішов
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 1500;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 9f;
        shape.radius = 0.04f;

        // Опір повітря: струмінь б'є недалеко, а те, що ні в що не влучило, зависає хмарою
        var lim = ps.limitVelocityOverLifetime;
        lim.enabled = true;
        lim.limit = 100f;
        lim.drag = 1.1f;
        lim.multiplyDragByParticleSize = false;
        lim.multiplyDragByParticleVelocity = false;

        // Розмір веде FoamStick: у польоті маленька, розбухає лише після контакту з поверхнею
        var size = ps.sizeOverLifetime; size.enabled = false;

        var col = ps.colorOverLifetime; col.enabled = false;
        var noise = ps.noise; noise.enabled = false;

        // Влучила — прилипла
        var c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.dampen = 1f;
        c.bounce = 0f;
        c.lifetimeLoss = 0f;
        c.radiusScale = 0.5f;
        c.sendCollisionMessages = true;

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = Sphere();
        r.sharedMaterial = Material();
        r.alignment = ParticleSystemRenderSpace.World;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = true;
    }

    static Material Material()
    {
        if (mat) return mat;
        // URP Lit точно є в білді (ним намальована вся сцена), тож Shader.Find безпечний
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Universal Render Pipeline/Simple Lit");
        mat = new Material(sh) { name = "M_CartoonFoam" };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.97f, 0.97f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        if (mat.HasProperty("_EmissionColor"))
        {
            // Трохи власного світла: у тіні кухні піна лишається сніжно-білою, як у трейлері
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.18f, 0.18f, 0.2f));
        }
        return mat;
    }

    /// Ікосфера з одним поділом і пласкими нормалями — гранована "low-poly" кулька
    static Mesh Sphere()
    {
        if (sphere) return sphere;
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var v = new System.Collections.Generic.List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
        int[] f =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
        };
        // Один поділ: кожен трикутник → 4
        var cache = new System.Collections.Generic.Dictionary<long, int>();
        int Mid(int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out int idx)) return idx;
            v.Add(((v[a] + v[b]) * 0.5f).normalized);
            cache[key] = v.Count - 1;
            return v.Count - 1;
        }
        var tris = new System.Collections.Generic.List<int>();
        for (int i = 0; i < f.Length; i += 3)
        {
            int a = f[i], b = f[i + 1], c = f[i + 2];
            int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }
        // Пласкі нормалі: кожен трикутник — свої вершини
        var verts = new Vector3[tris.Count];
        var idxs = new int[tris.Count];
        for (int i = 0; i < tris.Count; i += 3)
        {
            Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
            // Лицьовий бік назовні: нормаль Unity = Cross(b-a, c-a); якщо дивиться всередину — міняємо порядок
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (b, c) = (c, b);
            verts[i] = a * 0.5f; verts[i + 1] = b * 0.5f; verts[i + 2] = c * 0.5f;
            idxs[i] = i; idxs[i + 1] = i + 1; idxs[i + 2] = i + 2;
        }
        sphere = new Mesh { name = "FoamIcosphere", vertices = verts, triangles = idxs };
        sphere.RecalculateNormals();
        sphere.RecalculateBounds();
        return sphere;
    }
}
