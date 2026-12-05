using System.Collections.Generic;
using UnityEngine;

/// Позначка водойми: на якій висоті поверхня і де вода є. Герой питає «яка тут вода?», щоб плисти, а не йти по дну.
///
/// Форма проста: море — безмежне (Radii = 0), озеро — овал. Справжній берег визначає сам рельєф:
/// якщо земля під героєм вища за воду, він просто йде — тож овал може бути трохи більшим за озеро.
public class WaterSurface : MonoBehaviour
{
    // Усі ввімкнені водойми. Статичний список — щоб герой не шукав їх щокадру по сцені (це повільно).
    public static readonly List<WaterSurface> All = new List<WaterSurface>();

    public float Level;      // висота поверхні, м
    public Vector2 Center;   // центр овалу (x, z)
    public Vector2 Radii;    // півосі овалу; 0 — вода всюди (море)

    private void OnEnable() { All.Add(this); }
    private void OnDisable() { All.Remove(this); }

    public bool Covers(Vector3 p)
    {
        if (Radii.x <= 0f) return true;
        float dx = (p.x - Center.x) / Radii.x, dz = (p.z - Center.y) / Radii.y;
        return dx * dx + dz * dz <= 1f;   // формула еліпса: всередині, якщо сума ≤ 1
    }

    /// Найвища вода над точкою (озеро вище за море — в озері рахуємо озеро). false — води тут нема.
    public static bool LevelAt(Vector3 p, out float level)
    {
        level = float.MinValue;
        bool any = false;
        foreach (WaterSurface w in All)
        {
            if (w.Covers(p) && w.Level > level) { level = w.Level; any = true; }
        }
        return any;
    }
}
