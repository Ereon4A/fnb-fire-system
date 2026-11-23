using UnityEngine;
using UnityEngine.InputSystem;

/// Руки з інструментом від першої особи. Висить на Main Camera/ViewModel.
/// Показує модель активного інструмента, гойдається при ходьбі,
/// запізнюється за мишею (sway) і тремтить/відсувається під час розпилення.
public class ViewModel : MonoBehaviour
{
    public GameObject hoseModel;
    public GameObject extinguisherModel;

    [Header("Bob")]
    [SerializeField] float bobFrequency = 9f;
    [SerializeField] float bobAmount = 0.015f;

    [Header("Sway")]
    [SerializeField] float swayAmount = 0.0015f;
    [SerializeField] float swayMax = 0.04f;
    [SerializeField] float swaySmooth = 10f;

    [Header("Spray")]
    [SerializeField] float sprayPullBack = 0.035f;
    [SerializeField] float sprayShake = 0.006f;

    [Header("Switch")]
    [SerializeField] float switchDrop = 0.25f;

    ToolSwitcher switcher;
    WaterHose hose;
    FireExtinguisher extinguisher;
    CharacterController cc;
    PlayerFire playerFire;

    Vector3 basePos;
    Vector3 sway;
    float bobTime;
    float sprayBlend;
    float switchBlend;
    int shownTool = -1;

    void Awake()
    {
        basePos = transform.localPosition;
        switcher = transform.parent.GetComponent<ToolSwitcher>();
        hose = transform.parent.GetComponent<WaterHose>();
        extinguisher = transform.parent.GetComponent<FireExtinguisher>();
        cc = GetComponentInParent<CharacterController>();
        playerFire = GetComponentInParent<PlayerFire>();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        int tool = switcher ? switcher.Current : 0;

        // Перемикання: інструмент "опускається" і піднімається вже інший
        if (tool != shownTool)
        {
            switchBlend = Mathf.MoveTowards(switchBlend, 1f, dt * 8f);
            if (switchBlend >= 1f || shownTool == -1)
            {
                shownTool = tool;
                if (hoseModel) hoseModel.SetActive(tool == 0);
                if (extinguisherModel) extinguisherModel.SetActive(tool == 1);
            }
        }
        else switchBlend = Mathf.MoveTowards(switchBlend, 0f, dt * 6f);

        bool rolling = playerFire && playerFire.IsRolling;

        // Bob
        Vector3 v = cc ? cc.velocity : Vector3.zero;
        float speed01 = Mathf.Clamp01(new Vector2(v.x, v.z).magnitude / 6f);
        if (cc && cc.isGrounded) bobTime += dt * bobFrequency * (0.5f + speed01);
        Vector3 bob = new Vector3(Mathf.Cos(bobTime * 0.5f) * bobAmount, Mathf.Abs(Mathf.Sin(bobTime * 0.5f)) * -bobAmount, 0f) * speed01;

        // Sway
        Vector2 md = Mouse.current != null && Cursor.lockState == CursorLockMode.Locked ? Mouse.current.delta.ReadValue() : Vector2.zero;
        Vector3 targetSway = new Vector3(-md.x, -md.y, 0f) * swayAmount;
        targetSway = Vector3.ClampMagnitude(targetSway, swayMax);
        sway = Vector3.Lerp(sway, targetSway, dt * swaySmooth);

        // Spray kick
        bool spraying = (hose && hose.enabled && hose.IsSpraying) || (extinguisher && extinguisher.enabled && extinguisher.IsSpraying);
        sprayBlend = Mathf.MoveTowards(sprayBlend, spraying ? 1f : 0f, dt * 10f);
        Vector3 shake = spraying ? Random.insideUnitSphere * sprayShake : Vector3.zero;
        Vector3 kick = new Vector3(0f, 0f, -sprayPullBack) * sprayBlend + shake;

        Vector3 drop = Vector3.down * switchDrop * switchBlend + (rolling ? Vector3.down * 0.5f : Vector3.zero);

        transform.localPosition = basePos + bob + sway + kick + drop;
        transform.localRotation = Quaternion.Euler(sway.y * 200f, -sway.x * 200f, sway.x * 300f);
    }
}
