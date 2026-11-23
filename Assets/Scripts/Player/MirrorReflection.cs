using UnityEngine;
using UnityEngine.Rendering.Universal;

/// Плоске дзеркало. Друга камера стоїть у віддзеркаленій позиції гравця і дивиться
/// "крізь" дзеркало як крізь вікно: off-axis проєкція точно по краях дзеркала,
/// ближня площина — на поверхні дзеркала (стіна позаду не потрапляє в кадр).
/// Рендерить лише коли дзеркало видно — у WebGL це важливо.
public class MirrorReflection : MonoBehaviour
{
    public Renderer surface;
    public Vector2 size = new Vector2(0.8f, 1.4f);
    public LayerMask reflectMask = ~0;
    [SerializeField] int textureWidth = 512;
    [Tooltip("Якщо відображення не дзеркальне (рух ліворуч іде ліворуч) — зніми галочку")]
    [SerializeField] bool flipU = true;

    Camera cam;
    RenderTexture rt;

    void Start()
    {
        var go = new GameObject("MirrorCamera");
        go.transform.SetParent(transform, false);
        cam = go.AddComponent<Camera>();
        cam.cullingMask = reflectMask;
        cam.depth = -10;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.enabled = false;

        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;
        data.renderShadows = true;

        int h = Mathf.RoundToInt(textureWidth * size.y / size.x);
        rt = new RenderTexture(textureWidth, h, 24) { name = "MirrorRT" };
        cam.targetTexture = rt;

        var mat = surface.material; // інстанс
        mat.SetTexture("_BaseMap", rt);
        mat.SetTextureScale("_BaseMap", new Vector2(flipU ? -1f : 1f, 1f));
        mat.SetTextureOffset("_BaseMap", new Vector2(flipU ? 1f : 0f, 0f));
    }

    void OnDestroy()
    {
        if (rt) rt.Release();
    }

    void LateUpdate()
    {
        var main = Camera.main;
        if (!main || !cam) return;

        Vector3 n = -transform.forward;          // нормаль дзеркала — у кімнату
        Vector3 c = transform.position;
        Vector3 eye = main.transform.position;
        float side = Vector3.Dot(eye - c, n);

        bool visible = surface.isVisible && side > 0.02f;
        cam.enabled = visible;
        if (!visible) return;

        Vector3 virt = eye - 2f * side * n;      // віддзеркалене око (за стіною)
        cam.transform.SetPositionAndRotation(virt, Quaternion.LookRotation(n, transform.up));

        Vector3 toC = c - virt;
        float d = Vector3.Dot(toC, n);
        float cx = Vector3.Dot(toC, cam.transform.right);
        float cy = Vector3.Dot(toC, cam.transform.up);
        float hw = size.x * 0.5f, hh = size.y * 0.5f;

        float near = Mathf.Max(0.01f, d);
        float far = near + 30f;
        cam.nearClipPlane = near;
        cam.farClipPlane = far;
        cam.projectionMatrix = Matrix4x4.Frustum(cx - hw, cx + hw, cy - hh, cy + hh, near, far);
    }
}
