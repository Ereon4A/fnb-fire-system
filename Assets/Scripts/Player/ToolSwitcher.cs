using UnityEngine;
using UnityEngine.InputSystem;

/// Перемикання інструментів: 1 — шланг, 2 — вогнегасник (або колесо миші).
/// Вішається на камеру разом із WaterHose і FireExtinguisher.
public class ToolSwitcher : MonoBehaviour
{
    [SerializeField] WaterHose hose;
    [SerializeField] FireExtinguisher extinguisher;

    public int Current { get; private set; }

    void Awake()
    {
        if (!hose) hose = GetComponent<WaterHose>();
        if (!extinguisher) extinguisher = GetComponent<FireExtinguisher>();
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
        }
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0.1f || scroll < -0.1f) Select(1 - Current);
        }
    }

    void Select(int i)
    {
        Current = i;
        if (hose) hose.enabled = i == 0;
        if (extinguisher) extinguisher.enabled = i == 1;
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
        style.richText = true;
        GUI.Label(new Rect(0, 0, Screen.width - 20, Screen.height - 20), $"{a}    {b}", style);
    }
}
