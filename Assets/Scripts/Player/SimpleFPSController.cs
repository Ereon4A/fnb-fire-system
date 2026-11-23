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

    public float SpeedMultiplier { get; set; } = 1f;

    CharacterController cc;
    float pitch;
    float verticalVelocity;
    Vector3 impulse;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        if (!cameraRoot && Camera.main) cameraRoot = Camera.main.transform;
    }

    void OnEnable()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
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
        }

        // Огляд
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 look = mouse.delta.ReadValue() * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
            if (cameraRoot) cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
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
            if (kb.spaceKey.wasPressedThisFrame) verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
        verticalVelocity += gravity * Time.deltaTime;

        impulse = Vector3.Lerp(impulse, Vector3.zero, impulseDamping * Time.deltaTime);
        Vector3 horizontalImpulse = new Vector3(impulse.x, 0f, impulse.z);

        cc.Move((move + horizontalImpulse + Vector3.up * verticalVelocity) * Time.deltaTime);
    }
}
