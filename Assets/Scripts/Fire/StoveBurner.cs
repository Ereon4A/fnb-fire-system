using UnityEngine;

/// Увімкнена плита — джерело тепла в тій самій системі вогню.
/// Нічого не "підпалює за скриптом": просто гріє те, що стоїть на конфорці.
/// Сковорідка з олією поступово нагрівається і спалахує (~20–25 с).
/// Гравець може встигнути: вимкнути плиту (E) або зняти сковорідку.
[RequireComponent(typeof(Flammable))]
public class StoveBurner : MonoBehaviour
{
    public bool isOn = true;
    [Tooltip("Тепла за секунду предмету на конфорці. 11 ≈ сковорідка з олією спалахує за ~24 с")]
    public float heatPerSecond = 11f;
    public Vector3 hobCenterLocal;
    public Vector3 hobSize = new Vector3(0.3f, 0.05f, 0.3f);
    public float range = 0.15f;
    public Renderer glow;
    public Light glowLight;

    Flammable self;
    MaterialPropertyBlock mpb;
    float acc, glow01;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    public Vector3 HobCenter => transform.TransformPoint(hobCenterLocal);

    void Awake()
    {
        self = GetComponent<Flammable>();
        mpb = new MaterialPropertyBlock();
    }

    public void Toggle() => isOn = !isOn;

    void Update()
    {
        glow01 = Mathf.MoveTowards(glow01, isOn ? 1f : 0f, Time.deltaTime * 0.8f); // конфорка остигає поступово
        float flicker = 0.9f + 0.1f * Mathf.PerlinNoise(Time.time * 3f, 0f);
        if (glow)
        {
            glow.GetPropertyBlock(mpb);
            mpb.SetColor(BaseColor, new Color(1f, 0.15f, 0.05f, 0.6f * glow01 * flicker));
            glow.SetPropertyBlock(mpb);
        }
        if (glowLight) glowLight.intensity = 1.2f * glow01 * flicker;

        if (!isOn) return;
        acc += Time.deltaTime;
        while (acc >= 0.1f)
        {
            acc -= 0.1f;
            FireSystem.EmitHeat(new Bounds(HobCenter, hobSize), range, heatPerSecond * 0.1f, self);
        }
    }
}
