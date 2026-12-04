using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Трава й квіти — «деталі» Terrain: Terrain сам малює пучки лише поруч із камерою, тисячами за раз (GPU instancing).
///
/// Пучки — меші, які будуємо тут кодом (шейдер Fantasy/Grass: градієнт, вітер, тіні).
/// Де рости — з карти шарів землі: трава там, де фарба «трава», рідше на моху, ніде на піску, стежках, скелях.
public static class IslandGrass
{
    // Індекси шарів землі — як у IslandTerrain.Layers.
    private const int LGrass = 0, LMoss = 1, LGrass2 = 6;

    private const int DetailRes = 1024;        // клітинка ~0.94 м
    private const float RenderDistance = 90f;  // далі трави не малюємо: її там і не розгледіти, а відеокарті легше

    public static void Build(Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        Material mat = IslandAssets.Material("Grass", "Fantasy/Grass");
        mat.enableInstancing = true;

        // Прототипи: густа трава, висока трава, білі й жовті квіти. Колір пелюсток — у вершинах меша.
        data.detailPrototypes = new[]
        {
            Prototype(IslandAssets.SaveMesh("grass-clump", Clump(9, 0.35f, 0.65f, 0.35f, 1, Color.clear)), mat, 0.8f, 1.2f),
            Prototype(IslandAssets.SaveMesh("grass-tall", Clump(7, 0.7f, 1.1f, 0.3f, 2, Color.clear)), mat, 0.8f, 1.3f),
            Prototype(IslandAssets.SaveMesh("flowers-white", Clump(5, 0.3f, 0.5f, 0.3f, 3, new Color(0.97f, 0.96f, 0.90f, 1f))), mat, 0.9f, 1.2f),
            Prototype(IslandAssets.SaveMesh("flowers-yellow", Clump(5, 0.3f, 0.5f, 0.3f, 4, new Color(1.00f, 0.82f, 0.25f, 1f))), mat, 0.9f, 1.2f),
        };
        data.SetDetailResolution(DetailRes, 32);
        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);   // число в клітинці = скільки пучків

        // Карта шарів землі [z, x, шар]: вона вдвічі грубша за карту трави.
        float[,,] splat = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        int k = DetailRes / data.alphamapWidth;
        int[,] grass = new int[DetailRes, DetailRes], tall = new int[DetailRes, DetailRes];
        int[,] white = new int[DetailRes, DetailRes], yellow = new int[DetailRes, DetailRes];
        float cell = data.size.x / DetailRes;
        System.Random rnd = new System.Random(7);

        for (int z = 0; z < DetailRes; z++)
            for (int x = 0; x < DetailRes; x++)
            {
                int sz = Mathf.Min(z / k, data.alphamapHeight - 1), sx = Mathf.Min(x / k, data.alphamapWidth - 1);
                // Скільки тут «трав'яної» фарби: лука — повністю, мох джунглів — наполовину (там будуть папороті).
                float w = splat[sz, sx, LGrass] + splat[sz, sx, LGrass2] + splat[sz, sx, LMoss] * 0.5f;
                if (w < 0.35f) continue;
                float wx = -IslandShape.Half + (x + 0.5f) * cell, wz = -IslandShape.Half + (z + 0.5f) * cell;

                // Густота гуляє плямами: суцільний «килим» виглядає штучно, а так — галявини й зарості.
                float dens = Mathf.PerlinNoise(wx * 0.045f + 11f, wz * 0.045f + 3f);
                float r = (float)rnd.NextDouble();
                grass[z, x] = Mathf.RoundToInt(Mathf.Lerp(1f, 4f, dens) * w + r * 0.5f);
                // Висока трава — лише в найгустіших плямах.
                if (dens > 0.62f && r < (dens - 0.62f) * 4f) tall[z, x] = 1;

                // Квіти — рідкими куртинами (окремий шум, щоб не збігались з густою травою).
                float fl = Mathf.PerlinNoise(wx * 0.06f + 40f, wz * 0.06f - 7f);
                if (fl > 0.66f && r < (fl - 0.66f) * 1.6f * w)
                {
                    if (Mathf.PerlinNoise(wx * 0.02f, wz * 0.02f) > 0.5f) white[z, x] = 1; else yellow[z, x] = 1;
                }
            }

        data.SetDetailLayer(0, 0, 0, grass);
        data.SetDetailLayer(0, 0, 1, tall);
        data.SetDetailLayer(0, 0, 2, white);
        data.SetDetailLayer(0, 0, 3, yellow);

        terrain.detailObjectDistance = RenderDistance;
        terrain.detailObjectDensity = 1f;
        EditorUtility.SetDirty(data);
    }

    private static DetailPrototype Prototype(Mesh mesh, Material mat, float min, float max)
    {
        GameObject holder = new GameObject(mesh.name);   // Terrain бере меш і матеріал з «прототипу»-об'єкта
        holder.AddComponent<MeshFilter>().sharedMesh = mesh;
        holder.AddComponent<MeshRenderer>().sharedMaterial = mat;
        string rel = IslandAssets.Root + "/Prefabs/" + mesh.name + ".prefab";
        IslandAssets.EnsureFolder(IslandAssets.Root + "/Prefabs");
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(holder, rel);
        Object.DestroyImmediate(holder);

        return new DetailPrototype
        {
            usePrototypeMesh = true,
            prototype = prefab,
            renderMode = DetailRenderMode.VertexLit,   // для мешів-деталей — єдиний режим
            useInstancing = true,
            minWidth = min, maxWidth = max, minHeight = min, maxHeight = max,
            noiseSpread = 0.3f,
            alignToGround = 0.6f,                      // на схилі пучок трохи нахиляється за землею
            // Шкала 0…100 (відсотки): 0 — рівна сітка, 100 — випадково. Було 1 — і трава лягла рядками,
            // як сіяна пшениця. У природі прямих ліній нема.
            positionJitter = 100f,
            density = 1f,
        };
    }

    /// Пучок: blades травинок-стрічок з одного кореня, кожна вигнута в свій бік.
    /// petal — колір пелюсток: якщо не прозорий, кожна травинка стає тонким стеблом з квіткою на кінчику.
    private static Mesh Clump(int blades, float minH, float maxH, float radius, int seed, Color petal)
    {
        System.Random rnd = new System.Random(seed);
        List<Vector3> v = new List<Vector3>();
        List<Vector2> uv = new List<Vector2>();
        List<Color> col = new List<Color>();
        List<int> t = new List<int>();
        const int seg = 4;   // сегментів по висоті — травинка вигинається плавно

        for (int b = 0; b < blades; b++)
        {
            float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
            Vector3 root = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * radius * (float)rnd.NextDouble();
            float height = Mathf.Lerp(minH, maxH, (float)rnd.NextDouble());
            float face = (float)rnd.NextDouble() * Mathf.PI * 2f;               // куди повернута площина травинки
            Vector3 across = new Vector3(Mathf.Cos(face), 0f, Mathf.Sin(face));
            Vector3 lean = new Vector3(-across.z, 0f, across.x) * Mathf.Lerp(0.15f, 0.45f, (float)rnd.NextDouble())
                         + root.normalized * 0.15f;                              // нахил — вбік і трохи назовні з пучка
            float width = petal.a > 0f ? 0.025f : Mathf.Lerp(0.05f, 0.08f, (float)rnd.NextDouble());

            int start = v.Count;
            for (int s = 0; s <= seg; s++)
            {
                float h = s / (float)seg;
                Vector3 c = root + Vector3.up * height * h + lean * height * h * h;   // вигин — квадратичний
                float w = width * (1f - h * 0.85f);                                 // звужується до кінчика
                v.Add(c - across * w); v.Add(c + across * w);
                uv.Add(new Vector2(0f, h)); uv.Add(new Vector2(1f, h));
                col.Add(Color.clear); col.Add(Color.clear);
            }
            for (int s = 0; s < seg; s++)
            {
                int a = start + s * 2;
                t.Add(a); t.Add(a + 2); t.Add(a + 1);
                t.Add(a + 1); t.Add(a + 2); t.Add(a + 3);
            }

            // Квітка: пласка «зірочка» з 5 пелюсток на кінчику стебла, повернута до неба.
            if (petal.a > 0f)
            {
                Vector3 top = root + Vector3.up * height + lean * height;
                int centre = v.Count;
                v.Add(top); uv.Add(new Vector2(0.5f, 1f)); col.Add(new Color(1f, 0.85f, 0.3f, 1f));   // жовта серединка
                const int petals = 10;
                for (int p = 0; p < petals; p++)
                {
                    float a = p / (float)petals * Mathf.PI * 2f;
                    float r = p % 2 == 0 ? 0.09f : 0.035f;                          // через одну — кінчик і западина
                    v.Add(top + new Vector3(Mathf.Cos(a) * r, 0.01f, Mathf.Sin(a) * r));
                    uv.Add(new Vector2(0.5f, 1f)); col.Add(petal);
                }
                for (int p = 0; p < petals; p++)
                {
                    t.Add(centre); t.Add(centre + 1 + (p + 1) % petals); t.Add(centre + 1 + p);
                }
            }
        }

        Mesh m = new Mesh { name = "GrassClump" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(t, 0);
        // Нормалі — усі вгору: шейдер і так світить «як землю», а Terrain для VertexLit їх читає.
        Vector3[] n = new Vector3[v.Count];
        for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
        m.normals = n;
        m.RecalculateBounds();
        return m;
    }
}
