using UnityEngine;

/// Вішається на пожежну машину. Подивись на неї зблизька й натисни E —
/// вогнегасник заправлено. Сама взаємодія — у PhysicsGrabber.
public class RefillStation : MonoBehaviour
{
    public void Refill(FireExtinguisher ext)
    {
        if (ext) ext.Refill();
    }
}
