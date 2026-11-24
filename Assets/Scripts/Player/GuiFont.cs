using UnityEngine;

/// Шрифт з кирилицею для всього екранного тексту (OnGUI).
///
/// Чому: у редакторі Unity малює текст системним шрифтом Windows, де кирилиця є. У Web-збірці
/// системних шрифтів немає — вбудований шрифт містить лише латиницю, і всі українські літери зникають.
/// Тому кладемо в збірку власний шрифт (Rubik, OFL — з кирилицею) і підміняємо шрифт стандартного скіна.
/// Скрипт сам створюється при старті гри — у сцені нічого додавати не треба.
[DefaultExecutionOrder(-1000)]
public class GuiFont : MonoBehaviour
{
    const string Path = "Fonts/UIFont"; // Assets/Resources/Fonts/UIFont.ttf
    static Font font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        font = Resources.Load<Font>(Path);
        if (!font) { Debug.LogWarning("GuiFont: не знайдено Resources/" + Path + " — кирилиця у Web-збірці не відобразиться"); return; }
        var go = new GameObject("GuiFont");
        go.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(go);
        go.AddComponent<GuiFont>();
    }

    // Скін за замовчуванням — один об'єкт на всі скрипти, тож досить один раз змінити його шрифт.
    // Стилі, створені як new GUIStyle(GUI.skin.label), підхоплюють шрифт скіна.
    void OnGUI()
    {
        if (font && GUI.skin.font != font)
        {
            GUI.skin.font = font;
            foreach (var s in new[] { GUI.skin.label, GUI.skin.box, GUI.skin.button, GUI.skin.textField, GUI.skin.window })
                s.font = font;
        }
    }
}
