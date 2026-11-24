using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools → Fire → Add Colliders To Selection
/// Декоративні паки часто без колайдерів — крізь будинок можна пройти.
/// Виділи будинки (можна всі разом) і запусти: кожна частина моделі отримає MeshCollider
/// точно по формі. Для нерухомих об'єктів це дешево. Частини, що вже мають колайдер, пропускаються.
public static class ColliderTools
{
    [MenuItem("Tools/Fire/Add Colliders To Selection")]
    static void Run()
    {
        var sel = Selection.gameObjects;
        if (sel.Length == 0) { EditorUtility.DisplayDialog("Colliders", "Виділи об'єкти в Hierarchy.", "OK"); return; }
        int added = 0;
        foreach (var root in sel)
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.sharedMesh || mf.GetComponent<Collider>()) continue;
                if (mf.GetComponentInParent<Rigidbody>()) continue; // фізичним об'єктам опуклий колайдер ставиться інакше
                // Read/Write — щоб колайдер гарантовано зібрався і в білді при будь-якому масштабі
                var path = AssetDatabase.GetAssetPath(mf.sharedMesh);
                if (AssetImporter.GetAtPath(path) is ModelImporter mi && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); }
                var mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
                mc.sharedMesh = mf.sharedMesh;
                added++;
            }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"Додано колайдерів: {added}");
    }
}
