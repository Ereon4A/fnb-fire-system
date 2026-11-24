using UnityEngine;
using UnityEngine.InputSystem;

/// Перемикання інструментів: 1 — шланг, 2 — вогнегасник, 3 — сокира (або колесо миші).
/// Вішається на камеру разом із WaterHose, FireExtinguisher і FireAxe.
public class ToolSwitcher : MonoBehaviour
{
    [SerializeField] WaterHose hose;
    [SerializeField] FireExtinguisher extinguisher;
    [SerializeField] FireAxe axe;

    int Count => axe ? 3 : 2;

    public int Current { get; private set; }

    void Awake()
    {
        if (!hose) hose = GetComponent<WaterHose>();
        if (!extinguisher) extinguisher = GetComponent<FireExtinguisher>();
        if (!axe) axe = GetComponent<FireAxe>();
        Select(0);
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb != null)
        {
            if (kb.digit1Key.wasPressedThisFrame) Select(0);
            if (kb.digit2Key.wasPressedThisFrame) Select(1);
            if (kb.digit3Key.wasPressedThisFrame && axe) Select(2);
        }
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll < -0.1f) Select((Current + 1) % Count);
            else if (scroll > 0.1f) Select((Current + Count - 1) % Count);
        }
    }

    void Select(int i)
    {
        Current = i;
        if (hose) hose.enabled = i == 0;
        if (extinguisher) extinguisher.enabled = i == 1;
        if (axe) axe.enabled = i == 2;
    }

    void OnGUI()
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(Screen.height * 0.022f),
            alignment = TextAnchor.LowerRight
        };
        string a = Current == 0 ? "<b>[1] ШЛАНГ</b>" : "[1] Шланг";
        string b = Current == 1 ? "<b>[2] ВОГНЕГАСНИК</b>" : "[2] Вогнегасник";
        string c = !axe ? "" : Current == 2 ? "    <b>[3] СОКИРА</b>" : "    [3] Сокира";
        style.richText = true;
        GUI.Label(new Rect(0, 0, Screen.width - 20, Screen.height - 20), $"{a}    {b}{c}", style);
    }
}
