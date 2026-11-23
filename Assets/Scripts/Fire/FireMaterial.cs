using UnityEngine;

/// Параметри матеріалу: дерево, тканина, метал, олія, балон...
/// Вся "поведінка" вогню задається даними, а не кодом.
[CreateAssetMenu(menuName = "Fire/Fire Material", fileName = "FM_New")]
public class FireMaterial : ScriptableObject
{
    [Header("Temperature")]
    public float ignitionTemperature = 300f;
    public float maxTemperature = 800f;
    [Tooltip("Як сильно поглинає тепло. Метал ~0.3, дерево ~1, тканина ~2")]
    public float heatAbsorption = 1f;
    [Tooltip("Частка різниці з ambient, яку втрачає за секунду (закон Ньютона). 0.05 = повільно, 0.3 = швидко")]
    public float coolingFactor = 0.05f;

    [Header("Burning")]
    [Tooltip("Секунд горіння. 0 = не горить взагалі (метал, балон)")]
    public float fuel = 10f;
    [Tooltip("Тепло, яке віддає сусідам за секунду на повній інтенсивності")]
    public float heatOutput = 150f;
    [Tooltip("Дальність передачі тепла від поверхні об'єкта")]
    public float spreadRadius = 1.5f;
    [Tooltip("Самонагрів під час горіння, градусів/сек")]
    public float selfHeating = 80f;

    [Header("Water")]
    public float maxWetness = 1f;
    [Tooltip("Висихання за секунду")]
    public float dryingRate = 0.05f;
    [Tooltip("Скільки градусів знімає 1 одиниця води")]
    public float waterCooling = 250f;
    [Tooltip("Олія: вода не гасить, а дає спалах")]
    public bool waterCausesFlare;

    [Header("Explosion")]
    public bool explosive;
    public float explosionTemperature = 400f;
    public float explosionRadius = 5f;
    [Tooltip("Імпульс (ForceMode.Impulse)")]
    public float explosionForce = 15f;
    public float explosionHeat = 600f;

    [Header("Visuals")]
    public Color charredColor = new Color(0.08f, 0.07f, 0.06f);

    public bool CanBurn => fuel > 0f;
}
