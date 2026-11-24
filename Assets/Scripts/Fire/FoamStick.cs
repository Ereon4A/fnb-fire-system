using System.Collections.Generic;
using UnityEngine;

/// Кульки піни: поки летять — маленькі й падають під гравітацією; щойно торкнулись чогось —
/// прилипають назавжди й "розбухають" на поверхні, як справжня піна. Наприкінці життя лопаються.
///
/// Чому окремий скрипт: вбудовані Gravity і Size over Lifetime діють на ВСІ частинки однаково,
/// за віком, а не за подією "влучила". Тож гравітацію й розмір ведемо самі, для кожної кульки.
/// Як дізнаємось, що кулька влучила: у системі Collision з Dampen = 1 — при зіткненні частинка
/// втрачає всю швидкість. Різкий стрибок з "летить" до "майже 0" за кадр = зіткнення
/// (у вершині дуги швидкість падає плавно, тож у повітрі кулька не прилипне).
[RequireComponent(typeof(ParticleSystem))]
public class FoamStick : MonoBehaviour
{
    public float gravity = 3.4f;          // м/с², слабша за справжню — піна легка
    public float flyingSpeed = 0.6f;      // швидше за це — кулька вважається в польоті
    public float stoppedSpeed = 0.15f;    // повільніше за це одразу після польоту — влучила
    [Tooltip("У скільки разів кулька розбухає після контакту")]
    public float growOnContact = 2.2f;
    [Tooltip("За скільки секунд розбухає")]
    public float growTime = 0.35f;
    [Tooltip("Розмір у польоті відносно стартового")]
    public float flyingScale = 0.8f;

    class State { public float baseSize; public float lastSpeed; public float stickAge = -1f; }

    ParticleSystem ps;
    ParticleSystem.Particle[] buf;
    readonly Dictionary<uint, State> states = new();
    readonly HashSet<uint> alive = new();
    readonly List<uint> toRemove = new();

    void Awake()
    {
        ps = GetComponent<ParticleSystem>();
        var main = ps.main;
        main.gravityModifier = 0f;
        var size = ps.sizeOverLifetime;
        size.enabled = false;
    }

    void LateUpdate()
    {
        int max = ps.main.maxParticles;
        if (buf == null || buf.Length < max) buf = new ParticleSystem.Particle[max];
        int n = ps.GetParticles(buf);
        if (n == 0 && states.Count == 0) return;

        float dt = Time.deltaTime;
        Vector3 g = Vector3.down * gravity * dt;
        alive.Clear();

        for (int i = 0; i < n; i++)
        {
            ref var p = ref buf[i];
            uint id = p.randomSeed;
            alive.Add(id);
            if (!states.TryGetValue(id, out var s))
            {
                s = new State { baseSize = p.startSize, lastSpeed = p.velocity.magnitude };
                states[id] = s;
            }

            float life = Mathf.Max(0.01f, p.startLifetime);
            float age = life - p.remainingLifetime;

            if (s.stickAge < 0f)
            {
                float speed = p.velocity.magnitude;
                if (s.lastSpeed > flyingSpeed && speed < stoppedSpeed)
                {
                    s.stickAge = age; // влучила — прилипла
                    p.velocity = Vector3.zero;
                }
                else
                {
                    p.velocity += g;
                    s.lastSpeed = p.velocity.magnitude;
                }
            }
            else p.velocity = Vector3.zero;

            // Розмір: швидка поява → у польоті маленька → після контакту розбухає → наприкінці лопається
            float appear = Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(age / 0.08f));
            float grow = 1f;
            if (s.stickAge >= 0f)
            {
                float k = Mathf.Clamp01((age - s.stickAge) / growTime);
                k = 1f - (1f - k) * (1f - k) * (1f - k); // ease-out: швидко пухне, м'яко зупиняється
                grow = Mathf.Lerp(1f, growOnContact / flyingScale, k);
            }
            float t = age / life;
            float pop = t > 0.85f ? Mathf.Clamp01((1f - t) / 0.15f) : 1f;
            p.startSize = s.baseSize * flyingScale * appear * grow * pop;
        }
        ps.SetParticles(buf, n);

        // Прибираємо записи про частинки, що вже зникли
        toRemove.Clear();
        foreach (var k in states.Keys) if (!alive.Contains(k)) toRemove.Add(k);
        foreach (var k in toRemove) states.Remove(k);
    }
}
