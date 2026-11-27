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

    // Результат: пожежа почалась → нічого не горить N секунд і плиту вимкнено → перемога
    bool fireStarted, won, burnedDown;
    public static bool ResultShown { get; private set; }
    int extinguishedByPlayer; // скільки вогнищ у будинку згасили (а не "догоріло само")
    float fireStartTime, calmSince = -1f, winTime;
    int savedPercent;
    bool stoveStillOn;
    StoveBurner[] stoves;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => seenOnce = false;

    void Start()
    {
        ResultShown = false; // R перезавантажує сцену — статичне поле треба скинути
        show = showOnStart && !seenOnce;
        seenOnce = true;
        shownAt = Time.unscaledTime;
        stoves = FindObjectsByType<StoveBurner>(FindObjectsInactive.Exclude);
        // Extinguished — це саме гасіння (температура впала нижче займання, а паливо ще є).
        // Догоріле дотла дає Charred, тож пожежа, що просто вигоріла, перемогою не рахується
        foreach (var f in FireSystem.All)
            if (f && !f.GetComponent<OutdoorProp>() && !f.GetComponent<PlayerFire>())
                f.Extinguished += _ => extinguishedByPlayer++;
    }

    void UpdateOutcome()
    {
        if (won) return;
        int burning = FireSystem.BurningCount;
        // Виклик починається з пожежі в будинку; підпалена гравцем лавка на вулиці — не привід
        if (!fireStarted && burning > 0)
            foreach (var f in FireSystem.All)
                if (f && f.IsBurning && !f.GetComponent<OutdoorProp>()) { fireStarted = true; fireStartTime = Time.time; break; }
        if (!fireStarted) { CheckPrevented(); return; }

        stoveStillOn = false;
        foreach (var s in stoves) if (s && s.isOn) stoveStillOn = true;

        if (burning > 0) { calmSince = -1f; return; }
        if (calmSince < 0f) calmSince = Time.time;
        if (Time.time - calmSince < 4f) return;

        // Програш: вогонь згас сам (гравець нічого не загасив) або від будинку майже нічого не лишилось.
        // Тоді нагадування про плиту на згарищі звучить як знущання — одразу показуємо результат.
        // Плиту треба вимкнути, лише коли будинок справді врятовано
        savedPercent = SavedPercent();
        lost = extinguishedByPlayer == 0 || savedPercent < LoseBelow;
        if (stoveStillOn && !lost) return;

        won = true;
        ResultShown = true;
        burnedDown = lost;
        winTime = Time.time - fireStartTime;
    }

    /// Гравець вимкнув плиту ще до пожежі — це найкращий фінал, а не "нічого не сталося".
    /// Коли плита вимкнена і нічого не горить, гріти сковорідку більше нічому — спалахнути вона вже не може,
    /// тож досить короткої паузи (раніше чекали, поки все охолоне, і це могло тривати надто довго)
    void CheckPrevented()
    {
        bool allOff = stoves.Length > 0;
        foreach (var st in stoves) if (st && st.isOn) allOff = false;
        if (!allOff || FireSystem.BurningCount > 0) { preventedSince = -1f; return; }
        if (preventedSince < 0f) preventedSince = Time.time;
        if (Time.time - preventedSince < 2f) return;
        won = true;
        ResultShown = true;
        prevented = true;
        savedPercent = 100;
        winTime = Time.timeSinceLevelLoad;
    }

    float preventedSince = -1f;
    bool prevented;

    const int LoseBelow = 25; // менше чверті будинку вціліло — це не "загашено", а "вигоріло"
    bool lost;

    /// Врятовано = скільки "матеріалу" будинку вціліло:
    ///  • частково обгоріле рахується частково (стільниця, що прогоріла на 90%, — це не "врятована");
    ///  • великі речі важать більше за дрібні (диван ≠ рушник) — вага за розміром предмета
    static int SavedPercent()
    {
        float total = 0f, saved = 0f;
        foreach (var f in FireSystem.All)
        {
            if (!f || !f.material || !f.material.CanBurn || f.GetComponent<PlayerFire>() || f.GetComponent<OutdoorProp>()) continue;
            float weight = Mathf.Max(0.2f, f.WorldBounds.size.magnitude);
            total += weight;
            saved += weight * (1f - f.CharAmount);
        }
        return total > 0f ? Mathf.RoundToInt(100f * saved / total) : 100;
    }

    void Update()
    {
        UpdateOutcome();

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

    void DrawOutcome(float h)
    {
        if (!fireStarted && !prevented) return; // попереджена пожежа теж має свій екран результату
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter, richText = true, fontStyle = FontStyle.Bold,
            fontSize = Mathf.RoundToInt(h * 0.026f)
        };

        if (!won)
        {
            // Вогонь загашено, але плита гріє далі — підказка, чому перемоги ще немає
            if (calmSince >= 0f && stoveStillOn && !lost && Time.time - calmSince >= 4f)
                GUI.Label(new Rect(0, h * 0.2f, Screen.width, h * 0.05f), "<color=#FF9966>Плита досі увімкнена! Вимкни її (E)</color>", style);
            return;
        }

        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(0, h * 0.3f, Screen.width, h * 0.26f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        var title = new GUIStyle(style) { fontSize = Mathf.RoundToInt(h * 0.06f) };
        GUI.Label(new Rect(0, h * 0.32f, Screen.width, h * 0.09f),
            burnedDown ? "<color=#FF5A3C>БУДИНОК ВИГОРІВ</color>"
            : prevented ? "<color=#7CFC7C>ПОЖЕЖУ ПОПЕРЕДЖЕНО!</color>" : "<color=#7CFC7C>ПОЖЕЖУ ЗАГАШЕНО!</color>", title);
        int m = (int)(winTime / 60f), sec = (int)(winTime % 60f);
        string verdict = prevented ? "Найкраща пожежа — та, що не почалася."
            : burnedDown
            ? (extinguishedByPlayer == 0 ? "Вогонь згас сам — рятувати вже не було чого." : "Запізно — від будинку майже нічого не лишилось.")
            : savedPercent >= 80 ? "Ідеальна робота!" : savedPercent >= 50 ? "Непогано, але кухні дісталося." : "Ну... будинок стоїть.";
        GUI.Label(new Rect(0, h * 0.41f, Screen.width, h * 0.05f), $"Час: {m}:{sec:00}    Врятовано: {savedPercent}%    {verdict}", style);
        var small = new GUIStyle(style) { fontStyle = FontStyle.Normal, fontSize = Mathf.RoundToInt(h * 0.02f) };
        GUI.Label(new Rect(0, h * 0.47f, Screen.width, h * 0.05f), "R — ще раз", small);
    }

    void OnGUI()
    {
        float h = Screen.height;
        int small = Mathf.RoundToInt(h * 0.018f);

        DrawOutcome(h);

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
        GUILayout.Label("<i>ВИКЛИК: на кухні забули увімкнену плиту зі сковорідкою олії. Вона от-от спалахне. Під'єднай шланг до гідранта й відкрий вентиль, виламай сокирою замкнені двері — і біжи! Встигнеш — вимкни плиту або зніми сковорідку. Не встигнеш — гаси. Або зроби ще гірше.</i>", body);
        GUILayout.Space(h * 0.02f);

        GUILayout.Label(
            "<b><color=#FFD27F>КЕРУВАННЯ</color></b>\n" +
            "<b>WASD</b> рух   <b>Shift</b> біг   <b>Пробіл</b> стрибок   <b>Миша</b> огляд\n" +
            "<b>ЛКМ</b> гасити / рубати   <b>1</b> шланг   <b>2</b> вогнегасник   <b>3</b> сокира   (або коліщатко)\n" +
            "<b>E</b> взяти / покласти / вимкнути плиту / під'єднати чи від'єднати шланг   <b>швидко жми E / Q</b> на гідранті — розкрутити / закрутити вентиль   <b>Q</b> кинути\n" +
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
            "• Шланг має обмежену довжину: далеко від гідранта не відійдеш.\n" +
            "• Відкриєш вентиль, не під'єднавши шланг, — гідрант вдарить гейзером.\n" +
            "• Вогнегасник сильний, але швидко закінчується. Заправити — біля пожежної машини (E).", body);

        GUILayout.FlexibleSpace();
        var start = new GUIStyle(body) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        float pulse = 0.6f + 0.4f * Mathf.PingPong(Time.unscaledTime * 1.5f, 1f);
        GUI.color = new Color(1f, 1f, 1f, pulse);
        GUILayout.Label("Клацни або натисни будь-яку клавішу", start);
        GUI.color = Color.white;
        GUILayout.EndArea();
    }
}
