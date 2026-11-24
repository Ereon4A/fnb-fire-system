using System;
using UnityEngine;

public enum FireState { Cold, Heating, Burning, Charred }

/// Стан одного об'єкта: температура, вологість, паливо.
/// Сам нічого не шукає — тепло приносить FireSystem, тут лише реакція на нього.
[DisallowMultipleComponent]
public class Flammable : MonoBehaviour
{
    public FireMaterial material;
    [SerializeField] bool startBurning;

    public FireState State { get; private set; } = FireState.Cold;
    public float Temperature { get; private set; } = FireSystem.AmbientTemperature;
    public float Wetness { get; private set; }
    public float FuelLeft { get; private set; }
    public bool IsBurning => State == FireState.Burning;
    public bool IsSteaming => Time.time < steamUntil;
    public Collider[] Colliders { get; private set; }

    /// 0.2..1 під час горіння, 0 — інакше
    public float Intensity => IsBurning
        ? 0.2f + 0.8f * Mathf.InverseLerp(material.ignitionTemperature, material.maxTemperature, Temperature)
        : 0f;

    /// Найвища температура, до якої об'єкт колись нагрівся
    public float PeakTemperature { get; private set; } = FireSystem.AmbientTemperature;

    /// 0 = цілий, 1 = повністю обвуглений.
    /// Негорючі (метал) не згорають, але вкриваються кіптявою від сильного нагріву.
    public float CharAmount => material.CanBurn
        ? 1f - FuelLeft / material.fuel
        : Mathf.InverseLerp(60f, 350f, PeakTemperature) * 0.8f; // кіптява сідає вже від помірного жару сусіднього вогню

    public event Action<Flammable> Ignited, Extinguished, Charred, Exploded;

    float pendingHeat;
    OutdoorProp outdoor;
    float steamUntil;

    void Awake()
    {
        if (!material)
        {
            Debug.LogError($"{name}: Flammable без FireMaterial", this);
            enabled = false;
            return;
        }
        Colliders = GetComponentsInChildren<Collider>();
        FuelLeft = material.fuel;
        outdoor = GetComponent<OutdoorProp>();
    }

    void OnEnable() { if (material) FireSystem.Register(this); }
    void OnDisable() => FireSystem.Unregister(this);

    void Start()
    {
        if (startBurning) Ignite();
    }

    public Bounds WorldBounds
    {
        get
        {
            if (Colliders.Length == 0) return new Bounds(transform.position, Vector3.zero);
            var b = Colliders[0].bounds;
            for (int i = 1; i < Colliders.Length; i++) b.Encapsulate(Colliders[i].bounds);
            return b;
        }
    }

    // ---------- Зовнішні впливи ----------

    public void AddHeat(float amount)
    {
        if (outdoor && outdoor.Locked) return; // сусідній будинок / завод — ще не час
        if (State != FireState.Charred) pendingHeat += amount;
    }

    public void ApplyWater(float amount)
    {
        if (State == FireState.Charred || amount <= 0f) return;

        // Олія: вода розбризкує вогонь замість гасіння
        if (IsBurning && material.waterCausesFlare)
        {
            FireSystem.EmitHeat(WorldBounds, material.spreadRadius * 2f, material.heatOutput * 3f * amount, this);
            Temperature = Mathf.Min(material.maxTemperature, Temperature + 150f * amount);
            return;
        }

        if (Temperature > 100f) steamUntil = Time.time + 0.5f;
        Wetness = Mathf.Min(material.maxWetness, Wetness + amount);
        Temperature = Mathf.Max(FireSystem.AmbientTemperature, Temperature - material.waterCooling * amount);
    }

    /// Піна вогнегасника: сильно охолоджує і вкриває плівкою (не дає зайнятися знову).
    /// На відміну від води, на олії НЕ дає спалаху — тому для олії потрібен саме вогнегасник.
    public void ApplyFoam(float amount)
    {
        if (State == FireState.Charred || amount <= 0f) return;
        if (Temperature > 100f) steamUntil = Time.time + 0.5f; // піна на гарячому теж шипить і парує
        Temperature = Mathf.Max(FireSystem.AmbientTemperature, Temperature - material.waterCooling * 2f * amount);
        Wetness = Mathf.Min(material.maxWetness, Wetness + amount * 0.5f);
    }

    /// Охолодити без намокання (перекат)
    public void Cool(float degrees)
    {
        if (State == FireState.Charred || degrees <= 0f) return;
        Temperature = Mathf.Max(FireSystem.AmbientTemperature, Temperature - degrees);
    }

    /// Перезібрати колайдери (частину об'єкта відірвало вибухом — вона більше не "він")
    public void RefreshColliders()
    {
        FireSystem.Unregister(this);
        Colliders = GetComponentsInChildren<Collider>();
        if (isActiveAndEnabled && material) FireSystem.Register(this);
    }

    public void Ignite()
    {
        if (!material.CanBurn || State == FireState.Charred || IsBurning) return;
        Wetness = 0f;
        Temperature = Mathf.Max(Temperature, material.ignitionTemperature);
        State = FireState.Burning;
        Ignited?.Invoke(this);
    }

    // ---------- Симуляція (викликає FireSystem з фіксованим кроком) ----------

    internal void Simulate(float dt)
    {
        if (State == FireState.Charred) { pendingHeat = 0f; return; }

        float heat = pendingHeat;
        pendingHeat = 0f;

        // Мокрий об'єкт не гріється: тепло йде на випаровування
        if (Wetness > 0f)
        {
            if (heat > 0.01f) steamUntil = Time.time + 0.3f;
            Wetness = Mathf.Max(0f, Wetness - material.dryingRate * dt - heat * 0.0007f);
            heat = 0f;
            // Випаровувальне охолодження: мокрий предмет швидко остигає до кімнатної
            Temperature -= (Temperature - FireSystem.AmbientTemperature) * Mathf.Clamp01(1.5f * dt);
        }

        Temperature = Mathf.Min(material.maxTemperature, Temperature + heat * material.heatAbsorption);
        if (Temperature > PeakTemperature) PeakTemperature = Temperature;

        if (IsBurning)
        {
            Temperature = Mathf.Min(material.maxTemperature, Temperature + material.selfHeating * dt);
            FuelLeft -= dt * (0.5f + Intensity) / FireSystem.BurnDurationScale;
        }
        else
        {
            // Охолодження пропорційне різниці температур: гаряче остигає швидко, тепле — повільно.
            // Тому об'єкт поруч із вогнем поступово накопичує тепло, а не "з'їдає" його фіксованим охолодженням.
            Temperature -= (Temperature - FireSystem.AmbientTemperature) * Mathf.Clamp01(material.coolingFactor * dt);
        }

        if (material.explosive && Temperature >= material.explosionTemperature)
        {
            Explode();
            return;
        }

        if (IsBurning)
        {
            if (FuelLeft <= 0f)
            {
                FuelLeft = 0f;
                State = FireState.Charred;
                Charred?.Invoke(this);
            }
            else if (Temperature < material.ignitionTemperature)
            {
                State = FireState.Heating;
                Extinguished?.Invoke(this);
            }
        }
        else if (material.CanBurn && Wetness <= 0f && Temperature >= material.ignitionTemperature)
        {
            Ignite();
        }
        else
        {
            State = Temperature > FireSystem.AmbientTemperature + 1f ? FireState.Heating : FireState.Cold;
        }
    }

    void Explode()
    {
        Exploded?.Invoke(this);
        FireSystem.Explode(WorldBounds.center, material, this);
        gameObject.SetActive(false);
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !material) return;
        Gizmos.color = State switch
        {
            FireState.Burning => Color.Lerp(Color.yellow, Color.red, Intensity),
            FireState.Charred => Color.black,
            _ => Wetness > 0f
                ? Color.blue
                : Color.Lerp(Color.cyan, new Color(1f, 0.5f, 0f),
                    Mathf.InverseLerp(FireSystem.AmbientTemperature, material.ignitionTemperature, Temperature))
        };
        var b = WorldBounds;
        Gizmos.DrawWireCube(b.center, b.size);
    }
#endif
}
