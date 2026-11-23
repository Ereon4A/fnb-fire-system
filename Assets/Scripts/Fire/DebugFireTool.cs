using UnityEngine;
using UnityEngine.InputSystem;

/// Тимчасовий інструмент для тестування в greybox:
/// F — підпалити об'єкт у центрі екрана, ПКМ (утримувати) — дебажна вода без частинок.
public class DebugFireTool : MonoBehaviour
{
    [SerializeField] Camera cam;
    [SerializeField] float range = 30f;
    [SerializeField] float waterPerSecond = 3f;
    [SerializeField] bool showInfo = true;

    Flammable target;

    void Awake()
    {
        // У білді панель схована за замовчуванням (I — показати)
        if (!Application.isEditor) showInfo = false;
    }

    void Update()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        if (mouse == null || kb == null) return;
        if (!cam) cam = Camera.main;

        if (kb.iKey.wasPressedThisFrame) showInfo = !showInfo;

        target = null;
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!Physics.Raycast(ray, out var hit, range)) return;
        if (!FireSystem.TryGet(hit.collider, out var f)) return;
        target = f;

        if (kb.fKey.wasPressedThisFrame) f.Ignite();
        if (mouse.rightButton.isPressed) f.ApplyWater(waterPerSecond * Time.deltaTime);
    }

    void OnGUI()
    {
        GUI.Label(new Rect(Screen.width / 2f - 5, Screen.height / 2f - 10, 20, 20), "+"); // приціл — завжди
        if (!showInfo || !target) return;
        string info =
            $"{target.name} [{target.material.name}]\n" +
            $"Стан: {target.State}\n" +
            $"Темп.: {target.Temperature:0}°  (займання {target.material.ignitionTemperature:0}" +
            (target.material.explosive ? $", вибух {target.material.explosionTemperature:0})" : ")") + "\n" +
            $"Вологість: {target.Wetness:0.00}   Паливо: {target.FuelLeft:0.0}/{target.material.fuel:0}\n" +
            $"Горить об'єктів: {FireSystem.BurningCount}";
        GUI.Box(new Rect(10, 10, 320, 95), GUIContent.none);
        GUI.Label(new Rect(18, 14, 310, 90), info);
    }
}
