using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// Екран керування на старті (H — показати ще раз) і перезапуск сцени (R).
/// H/I замість F1/F3: у браузері F1 відкриває довідку, F3 — пошук.
/// Журі грає в білд без автора поруч — гра має сама пояснити, що робити.
public class GameHUD : MonoBehaviour
{
    [SerializeField] bool showOnStart = true;

    static bool seenOnce; // після R не показуємо знову
    bool show;
    float shownAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => seenOnce = false;

    void Start()
    {
        show = showOnStart && !seenOnce;
        seenOnce = true;
        shownAt = Time.unscaledTime;
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null) return;

        if (kb.rKey.wasPressedThisFrame)
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return;
        }

        if (kb.hKey.wasPressedThisFrame)
        {
            show = !show;
            shownAt = Time.unscaledTime;
            return;
        }

        // Закрити будь-якою клавішею чи кліком (з невеликою паузою, щоб не закрилось випадково)
        if (show && Time.unscaledTime - shownAt > 0.3f &&
            (kb.anyKey.wasPressedThisFrame || (mouse != null && mouse.leftButton.wasPressedThisFrame)))
            show = false;
    }

    void OnGUI()
    {
        float h = Screen.height;
        int small = Mathf.RoundToInt(h * 0.018f);

        if (!show)
        {
            var hint = new GUIStyle(GUI.skin.label) { fontSize = small, alignment = TextAnchor.LowerLeft };
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUI.Label(new Rect(16, 0, Screen.width, h - 12), "H — керування    R — заново", hint);
            GUI.color = Color.white;
            return;
        }

        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, h), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float w = Mathf.Min(Screen.width * 0.8f, h * 1.1f);
        var area = new Rect((Screen.width - w) / 2f, h * 0.08f, w, h * 0.84f);

        var title = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(h * 0.045f), fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperCenter, richText = true
        };
        var body = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(h * 0.024f), richText = true, wordWrap = true
        };

        GUILayout.BeginArea(area);
        GUILayout.Label("<color=#FFB347>FLAME & BLAME</color> — СИСТЕМА ВОГНЮ", title);
        GUILayout.Space(h * 0.01f);
        GUILayout.Label("<i>ВИКЛИК: на кухні забули увімкнену плиту зі сковорідкою олії. Вона от-от спалахне. Шланг уже під'єднано до гідранта — біжи! Встигнеш — вимкни плиту або зніми сковорідку. Не встигнеш — гаси. Або зроби ще гірше.</i>", body);
        GUILayout.Space(h * 0.02f);

        GUILayout.Label(
            "<b><color=#FFD27F>КЕРУВАННЯ</color></b>\n" +
            "<b>WASD</b> рух   <b>Shift</b> біг   <b>Пробіл</b> стрибок   <b>Миша</b> огляд\n" +
            "<b>ЛКМ</b> гасити   <b>1</b> шланг   <b>2</b> вогнегасник   (або коліщатко)\n" +
            "<b>E</b> взяти / покласти / вимкнути плиту   <b>Q</b> кинути\n" +
            "<b>F</b> підпалити те, на що дивишся\n" +
            "<b>Ctrl</b> впасти й покотитися — коли гориш САМ\n" +
            "<b>R</b> заново   <b>H</b> цей екран   <b>I</b> debug-інфо   <b>Esc</b> відпустити курсор", body);
        GUILayout.Space(h * 0.02f);

        GUILayout.Label(
            "<b><color=#FFD27F>ЯК ПРАЦЮЄ ВОГОНЬ</color></b>\n" +
            "• Тепло переходить на сусідів: тканина спалахує миттєво, дерево горить довго, метал лише гріється.\n" +
            "• <color=#FF7F50>Вода на палаючій олії — спалах.</color> Плиту гаси вогнегасником.\n" +
            "• Газовий балон вибухає, коли нагріється. Відтягни його — або ні.\n" +
            "• Мокре не горить, поки не висохне. Потримаєш палаюче в руках надто довго — загоришся сам.\n" +
            "• Шланг має обмежену довжину: далеко від гідранта не відійдеш.", body);

        GUILayout.FlexibleSpace();
        var start = new GUIStyle(body) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        float pulse = 0.6f + 0.4f * Mathf.PingPong(Time.unscaledTime * 1.5f, 1f);
        GUI.color = new Color(1f, 1f, 1f, pulse);
        GUILayout.Label("Клацни або натисни будь-яку клавішу", start);
        GUI.color = Color.white;
        GUILayout.EndArea();
    }
}
