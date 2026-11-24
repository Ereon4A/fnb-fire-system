using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Tools → Fire → Use Pack Hydrant Model
/// Вибери на сцені гідрант із паку і запусти. Він стає зовнішнім виглядом нашого гідранта:
/// наші червоні примітиви ховаються, а латунна гайка (Nut) і муфта на Outlet лишаються —
/// на них тримається логіка вентиля, шланга й гейзера. Далі гайку й Outlet лише підсунути на місце.
public static class HydrantSkinner
{
    const float TargetHeight = 0.85f;

    [MenuItem("Tools/Fire/Use Pack Hydrant Model")]
    static void Run()
    {
        var model = Selection.activeGameObject;
        Transform ours = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "Hydrant" && t.Find("Outlet")) { ours = t; break; }
        if (!ours) { EditorUtility.DisplayDialog("Hydrant", "Не знайшов наш Hydrant з дочірнім Outlet.", "OK"); return; }
        if (!model || model.transform == ours || (model.transform.IsChildOf(ours) && model.name != "PackModel"))
        { EditorUtility.DisplayDialog("Hydrant", "Виділи на сцені гідрант із паку і запусти ще раз.", "OK"); return; }

        Undo.RegisterFullObjectHierarchyUndo(ours.gameObject, "Use Pack Hydrant");
        Undo.SetTransformParent(model.transform, ours, "Use Pack Hydrant");
        model.name = "PackModel";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;
        foreach (var c in model.GetComponentsInChildren<Collider>()) Undo.DestroyObjectImmediate(c);

        // Масштаб під висоту нашого (≈0.85 м): гідрант по коліно, а не по пояс
        var b = Bounds(model);
        if (b.size.y > 0.01f) model.transform.localScale = Vector3.one * (TargetHeight / b.size.y);
        b = Bounds(model);
        model.transform.position += Vector3.up * (ours.position.y - b.min.y); // дном на тротуар

        var outlet = ours.Find("Outlet");
        foreach (Transform c in ours)
        {
            if (c == model.transform || c == outlet) continue;
            float y = c.localPosition.y;
            var r = c.GetComponent<Renderer>();
            if (Mathf.Abs(y - 0.77f) < 0.02f) { c.name = "Nut"; continue; }
            if (Mathf.Abs(y - 0.42f) < 0.02f && c.localPosition.z > 0.2f && r && r.sharedMaterial && r.sharedMaterial.name.Contains("Brass"))
            {   // латунна муфта їздить разом з Outlet — пересунув Outlet, муфта поїхала теж
                c.name = "OutletBrass";
                Undo.SetTransformParent(c, outlet, "Use Pack Hydrant");
                continue;
            }
            if (r) { Undo.RecordObject(r, "Use Pack Hydrant"); r.enabled = false; }
        }

        // Колайдер — під нову модель
        b = Bounds(model);
        var cap = ours.GetComponent<CapsuleCollider>();
        if (cap)
        {
            Undo.RecordObject(cap, "Use Pack Hydrant");
            cap.center = ours.InverseTransformPoint(b.center);
            cap.height = b.size.y;
            cap.radius = Mathf.Min(b.size.x, b.size.z) * 0.45f;
        }

        EditorSceneManager.MarkSceneDirty(ours.gameObject.scene);
        Selection.activeTransform = model.transform;
        Debug.Log("Гідрант із паку підключено. Поверни PackModel (лише по Y) так, щоб великий патрубок дивився туди ж, куди Outlet (синя стрілка Z), " +
                  "потім підсунь Outlet на кінець патрубка, а Nut — на верхівку.");
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
