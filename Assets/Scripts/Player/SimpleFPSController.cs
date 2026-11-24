using UnityEngine;
using UnityEngine.InputSystem;

/// Мінімальний FPS-контролер без залежностей (лише Input System).
/// SpeedMultiplier і AddImpulse — гачки для вогню: палаючий гравець бігає швидше,
/// вибух балона відкидає гравця.
[RequireComponent(typeof(CharacterController))]
public class SimpleFPSController : MonoBehaviour
{
    [SerializeField] Transform cameraRoot;
    [SerializeField] float walkSpeed = 4.5f;
    [SerializeField] float sprintSpeed = 7f;
    [SerializeField] float jumpHeight = 1.1f;
    [SerializeField] float gravity = -20f;
    [SerializeField] float mouseSensitivity = 0.1f;
    [SerializeField] float impulseDamping = 4f;
    [Tooltip("Максимальний кут трясіння камери від вибуху")]
    [SerializeField] float maxShakeAngle = 6f;

    public float SpeedMultiplier { get; set; } = 1f;
    /// Нахил камери по Z (перекат) і зміщення по висоті — керує PlayerFire
    public float CameraRoll { get; set; }

    [Tooltip("Дельта миші за кадр (пікселі), більша за яку вважається збоєм браузера і ігнорується")]
    [SerializeField] float maxLookDelta = 500f;
    int ignoreLookFrames;
    public float CameraHeightOffset { get; set; }

    CharacterController cc;
    float pitch;
    float verticalVelocity;
    Vector3 impulse;
    Vector3 cameraBasePos;
    float trauma;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        if (!cameraRoot && Camera.main) cameraRoot = Camera.main.transform;
        if (cameraRoot) cameraBasePos = cameraRoot.localPosition;
    }

    void OnEnable()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        FireSystem.ExplosionHappened += OnExplosion;
    }

    void OnDisable() => FireSystem.ExplosionHappened -= OnExplosion;

    void OnExplosion(Vector3 pos, float radius)
    {
        float d = Vector3.Distance(transform.position, pos);
        trauma = Mathf.Clamp01(trauma + Mathf.Clamp01(1f - d / (radius * 3f)));
    }

    public void AddImpulse(Vector3 force)
    {
        impulse += force;
        if (force.y > 0f) verticalVelocity = Mathf.Max(verticalVelocity, force.y);
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            ignoreLookFrames = 3; // браузер у момент захоплення курсора віддає "стрибок" дельти
        }

        // Огляд
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 raw = mouse.delta.ReadValue();
            // У Web-збірці браузер іноді віддає поодинокий кадр з величезною дельтою миші
            // (pointer lock у Chrome) — камеру різко розвертає, а предмет у руках змітає все довкола.
            // Такі стрибки відкидаємо: навіть дуже швидкий ривок мишею рідко дає більше ~400–500 пікселів за кадр.
            if (ignoreLookFrames > 0) { ignoreLookFrames--; raw = Vector2.zero; }
            else if (Mathf.Abs(raw.x) > maxLookDelta || Mathf.Abs(raw.y) > maxLookDelta) raw = Vector2.zero;
            Vector2 look = raw * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
        }
        // Трясіння: квадрат trauma — слабкі вибухи ледь відчутні, близькі — сильно
        trauma = Mathf.Max(0f, trauma - Time.deltaTime * 1.5f);
        float shake = trauma * trauma * maxShakeAngle;
        float t = Time.time * 25f;
        Vector3 shakeEuler = new Vector3(
            (Mathf.PerlinNoise(t, 0f) - 0.5f) * 2f,
            (Mathf.PerlinNoise(0f, t) - 0.5f) * 2f,
            (Mathf.PerlinNoise(t, t) - 0.5f) * 2f) * shake;

        if (cameraRoot)
        {
            cameraRoot.localRotation = Quaternion.Euler(pitch + shakeEuler.x, shakeEuler.y, CameraRoll + shakeEuler.z);
            cameraRoot.localPosition = cameraBasePos + Vector3.up * CameraHeightOffset;
        }

        // Рух
        Vector2 input = Vector2.zero;
        if (kb.wKey.isPressed) input.y += 1f;
        if (kb.sKey.isPressed) input.y -= 1f;
        if (kb.dKey.isPressed) input.x += 1f;
        if (kb.aKey.isPressed) input.x -= 1f;
        input = Vector2.ClampMagnitude(input, 1f);

        float speed = (kb.leftShiftKey.isPressed ? sprintSpeed : walkSpeed) * SpeedMultiplier;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        if (cc.isGrounded)
        {
            if (verticalVelocity < 0f) verticalVelocity = -2f;
            if (kb.spaceKey.wasPressedThisFrame && SpeedMultiplier > 0f) verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
        verticalVelocity += gravity * Time.deltaTime;

        impulse = Vector3.Lerp(impulse, Vector3.zero, impulseDamping * Time.deltaTime);
        Vector3 horizontalImpulse = new Vector3(impulse.x, 0f, impulse.z);

        cc.Move((move + horizontalImpulse + Vector3.up * verticalVelocity) * Time.deltaTime);
    }
}
