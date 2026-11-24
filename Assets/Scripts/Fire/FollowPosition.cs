using UnityEngine;

/// Простір симуляції струменя: завжди повторює позицію цілі, а поворот — з затримкою.
/// rotationSharpness = 0 — поворот світовий (струмінь при повороті камери розлітається дугою);
/// велике значення — простір майже миттєво повертається з камерою, і струмінь лишається суцільним,
/// ніби стоїш на місці. Проміжні значення дають легкий "хвіст", що наздоганяє приціл.
/// Оновлюється після руху гравця, але до симуляції частинок.
[DefaultExecutionOrder(100)]
public class FollowPosition : MonoBehaviour
{
    public Transform target;
    public float rotationSharpness;

    void Update()
    {
        if (!target) { Destroy(gameObject); return; }
        transform.position = target.position;
        if (rotationSharpness > 0f)
        {
            float k = 1f - Mathf.Exp(-rotationSharpness * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, target.rotation, k);
        }
    }
}
