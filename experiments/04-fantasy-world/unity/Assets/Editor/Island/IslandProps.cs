using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Каміння, колоди, пні, іржаві бочки — моделі Meshy (Assets/Art/Props/<назва>/<назва>.fbx + .png).
///
/// На відміну від дерев, це звичайні об'єкти сцени з колайдером за формою моделі (MeshCollider):
/// на брилу можна вистрибнути, колоду — переступити чи обійти. Їх сотні, не тисячі, тож Terrain-«дерева» тут не потрібні.
/// Розстановка — та сама «сітка зі зсувом більше за клітинку», що й у дерев: без рядів.
public static class IslandProps
{
    private const string Dir = "Assets/Art/Props/";

    /// Вид предмета: висота моделі, розкид масштабу, крок сітки, наскільки втиснути в землю, наскільки лягає за схилом.
    private class Kind
    {
        public string Name; public float Height, MinScale, MaxScale, Step, Sink, Align, Tilt;
        public System.Func<IslandTrees.Spot, float> Chance;
        public bool OnPlateau;                       // бочки — і на брухтовому плато (там дерев нема, а техніки повно)
    }

    private static readonly Kind[] All =
    {
        // Брили: на скелястих схилах і біля них густіше, на луках — поодинці, у гаях — частіше.
        new Kind { Name = "boulder", Height = 1.6f, MinScale = 0.6f, MaxScale = 2.2f, Step = 20f, Sink = 0.18f, Align = 0.3f, Tilt = 12f,
            Chance = s => s.Slope > 50f ? 0f : 0.06f + 0.45f * Mathf.Clamp01(s.Rock * 2f) + 0.12f * Mathf.Clamp01((s.Groves - 0.5f) * 4f) + 0.05f * s.Sand },
        // Купи каміння: на луках і руді, біля стежок.
        new Kind { Name = "stones", Height = 0.9f, MinScale = 0.7f, MaxScale = 1.5f, Step = 18f, Sink = 0.12f, Align = 0.8f, Tilt = 4f,
            Chance = s => s.Slope > 35f ? 0f : 0.08f + 0.25f * s.Dirt + 0.15f * Mathf.Clamp01(s.Path * 3f) + 0.15f * s.Rock },
        // Колоди — у гаях і джунглях, лише на пологому (лежать уздовж схилу).
        new Kind { Name = "log", Height = 0.7f, MinScale = 0.8f, MaxScale = 1.3f, Step = 22f, Sink = 0.15f, Align = 0.9f, Tilt = 3f,
            Chance = s => s.Slope > 18f || s.Path > 0.2f ? 0f : 0.3f * Mathf.Clamp01((s.Groves - 0.45f) * 4f) * s.Grass + 0.3f * s.Jungle },
        // Пні — там само, рідше.
        new Kind { Name = "stump", Height = 0.8f, MinScale = 0.8f, MaxScale = 1.4f, Step = 22f, Sink = 0.06f, Align = 0.5f, Tilt = 4f,
            Chance = s => s.Slope > 25f || s.Path > 0.2f ? 0f : 0.22f * Mathf.Clamp01((s.Groves - 0.45f) * 4f) * s.Grass + 0.2f * s.Jungle },
        // Іржаві бочки — сліди людей: брухтове плато, атріум, обабіч стежок.
        new Kind { Name = "barrel", Height = 1.0f, MinScale = 0.9f, MaxScale = 1.1f, Step = 14f, Sink = 0.04f, Align = 0.6f, Tilt = 6f, OnPlateau = true,
            Chance = s => s.Slope > 20f ? 0f : 0.3f * Near(s, IslandShape.Plateau, 90f) + 0.15f * Near(s, IslandShape.Atrium, 60f) + 0.04f * Mathf.Clamp01(s.Path * 3f) },
    };

    private static float Near(IslandTrees.Spot s, Vector2 c, float r) => Vector2.Distance(new Vector2(s.X, s.Z), c) < r ? 1f : 0f;

    public static void Build(Transform parent, Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        float[,,] splat = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        GameObject root = new GameObject("Каміння й колоди");
        root.transform.SetParent(parent, false);
        System.Random rnd = new System.Random(4242);
        int total = 0;

        foreach (Kind k in All)
        {
            if (!IslandTrees.Model(Dir, k.Name, k.Height, true, out Mesh mesh, out Texture2D tex)) continue;   // моделі ще нема
            Material mat = IslandTrees.FoliageMaterial("Prop-" + k.Name, tex, k.Height, 0f);   // той самий «мальований» шейдер, без вітру

            for (float z = -IslandShape.Half + k.Step * 0.5f; z < IslandShape.Half; z += k.Step)
                for (float x = -IslandShape.Half + k.Step * 0.5f; x < IslandShape.Half; x += k.Step)
                {
                    float px = x + ((float)rnd.NextDouble() - 0.5f) * k.Step * 2.4f;
                    float pz = z + ((float)rnd.NextDouble() - 0.5f) * k.Step * 2.4f;
                    float roll = (float)rnd.NextDouble();
                    if (Mathf.Abs(px) > IslandShape.Half - 2f || Mathf.Abs(pz) > IslandShape.Half - 2f) continue;
                    IslandTrees.Spot s = IslandTrees.Read(px, pz, splat, data);
                    if (s.H < 1f || IslandTrees.InLake(s) || Blocked(px, pz, k.OnPlateau)) continue;
                    if (roll >= k.Chance(s)) continue;
                    Place(root.transform, k, mesh, mat, data, px, pz, s.H, rnd);
                    total++;
                }
        }
        Debug.Log("Острів: каміння, колод, пнів і бочок — " + total);
    }

    /// Де нічого не ставимо: ті самі місця, що й для дерев (будівлі, старт, велетень), але плато — лише для бочок.
    private static bool Blocked(float x, float z, bool onPlateau)
    {
        Vector2 p = new Vector2(x, z);
        if (Vector2.Distance(p, IslandShape.Plateau) < 80f) return !onPlateau;
        return IslandTrees.Reserved(x, z);
    }

    private static void Place(Transform parent, Kind k, Mesh mesh, Material mat, TerrainData data, float x, float z, float h, System.Random rnd)
    {
        float scale = Mathf.Lerp(k.MinScale, k.MaxScale, (float)rnd.NextDouble());
        float nx = (x + IslandShape.Half) / data.size.x, nz = (z + IslandShape.Half) / data.size.z;
        Vector3 normal = data.GetInterpolatedNormal(nx, nz);
        // Поворот: випадково довкола вертикалі, трохи «лягає» за схилом (Align) і ще трохи навмання нахилений (Tilt) —
        // камінь, що стоїть ідеально рівно, виглядає поставленим, а не таким, що лежить тут століттями.
        Quaternion yaw = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
        Quaternion slope = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), k.Align);
        Quaternion tilt = Quaternion.Euler(((float)rnd.NextDouble() - 0.5f) * 2f * k.Tilt, 0f, ((float)rnd.NextDouble() - 0.5f) * 2f * k.Tilt);

        GameObject go = new GameObject(k.Name);
        go.transform.SetParent(parent, false);
        // Втискаємо в землю на частку висоти — щоб не «висів» над схилом краєм.
        go.transform.SetPositionAndRotation(new Vector3(x, h - k.Sink * k.Height * scale, z), slope * yaw * tilt);
        go.transform.localScale = Vector3.one * scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        go.AddComponent<MeshCollider>().sharedMesh = mesh;   // зіткнення за формою: на брилу можна стати
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
    }
}
