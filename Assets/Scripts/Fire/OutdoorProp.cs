using UnityEngine;

/// Позначка "вуличний об'єкт": горить і гасне як усе інше, але не впливає на сценарій пожежі
/// (не запускає таймер виклику і не рахується у "врятовано %").
[DisallowMultipleComponent]
public class OutdoorProp : MonoBehaviour
{
    [Tooltip("Скільки секунд від загоряння даху має минути, перш ніж це може зайнятися (від іскор чи жару). " +
             "0 — дрібниці (лавки, дерева); сусідні будинки й завод — пізніше, щоб хаос наростав поступово")]
    public float emberDelay;

    /// Ще не його час: не займається ні від іскор, ні від жару сусідів (F для тесту — працює)
    public bool Locked => emberDelay > 0f && EmberSpotter.Instance && emberDelay > EmberSpotter.Instance.ChaosTime;
}
