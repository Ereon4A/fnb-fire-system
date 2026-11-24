using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools → Fire → Assign Sounds
/// Розкладає звуки з Assets/Audio по полях FireSystem за назвою файлу.
/// Замінив файл на кращий (з тією ж назвою) — нічого перепризначати не треба.
public static class SoundAssigner
{
    static readonly (string field, string file)[] Map =
    {
        ("explosionClip", "explosion"),
        ("fireLoopClip", "fire_loop"),
        ("hoseLoopClip", "hose_loop"),
        ("foamLoopClip", "foam_loop"),
        ("axeHitClip", "axe_hit"),
        ("doorBreakClip", "door_break"),
        ("axeSwingClip", "axe_swing"),
        ("valveClip", "valve_squeak"),
        ("steamLoopClip", "steam_loop"),
        ("extinguishClip", "extinguish"),
    };

    [MenuItem("Tools/Fire/Assign Sounds")]
    static void Assign()
    {
        var fs = Object.FindAnyObjectByType<FireSystem>();
        if (!fs) { EditorUtility.DisplayDialog("Sounds", "На сцені немає FireSystem.", "OK"); return; }
        var so = new SerializedObject(fs);
        int n = 0;
        foreach (var (field, file) in Map)
        {
            // Беремо саме оброблений .wav у корені Assets/Audio: поруч можуть лежати сирі завантаження
            // з тією ж назвою (foam_loop.mp3, downloaded/...) — їх не чіпаємо
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{file}.wav");
            var prop = so.FindProperty(field);
            if (clip && prop != null) { prop.objectReferenceValue = clip; n++; }
            else Debug.LogWarning($"Звук '{file}' для поля {field} не знайдено в Assets/Audio");
        }
        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(fs.gameObject.scene);
        Debug.Log($"Звуки призначено: {n}/{Map.Length}");
    }
}
