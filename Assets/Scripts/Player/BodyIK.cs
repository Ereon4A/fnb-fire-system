using UnityEngine;

/// IK рук тіла пожежника (видно в дзеркалі). Живе на об'єкті з Animator — лише там Unity викликає OnAnimatorIK.
/// Самі точки хвату рахує PlayerBody: інструмент тепер тримається перед тілом (не "приклеєний" до кисті),
/// а обидві руки тягнуться до нього — на брандспойті й сокирі двома руками, на вогнегаснику — за ручку й розтруб.
[RequireComponent(typeof(Animator))]
public class BodyIK : MonoBehaviour
{
    public PlayerBody body;
    Animator anim;
    float weight;

    void Awake() => anim = GetComponent<Animator>();

    void OnAnimatorIK(int layerIndex)
    {
        if (!body || !anim || !anim.isHuman) return;
        bool has = body.GetGrips(out var right, out var left, out var rElbow, out var lElbow);
        weight = Mathf.MoveTowards(weight, has ? 1f : 0f, Time.deltaTime * 6f); // плавно при перемиканні
        Goal(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, right, rElbow);
        Goal(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, left, lElbow);
    }

    void Goal(AvatarIKGoal goal, AvatarIKHint hint, Vector3 pos, Vector3 elbow)
    {
        anim.SetIKPositionWeight(goal, weight);
        anim.SetIKPosition(goal, pos);
        anim.SetIKHintPositionWeight(hint, weight * 0.7f);
        anim.SetIKHintPosition(hint, elbow);
    }
}
