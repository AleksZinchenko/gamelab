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

        // Прототипи: густа трава, висока трава, квіти п'яти кольорів, очерет. Колір пелюсток — у вершинах меша.
        List<DetailPrototype> protos = new List<DetailPrototype>
        {
            Prototype(IslandAssets.SaveMesh("grass-clump", Clump(9, 0.35f, 0.65f, 0.35f, 1, Color.clear)), mat, 0.8f, 1.2f),
            Prototype(IslandAssets.SaveMesh("grass-tall", Clump(7, 0.7f, 1.1f, 0.3f, 2, Color.clear)), mat, 0.8f, 1.3f),
        };
        for (int i = 0; i < Petals.Length; i++)
            protos.Add(Prototype(IslandAssets.SaveMesh("flowers-" + i, Clump(6, 0.5f, 0.8f, 0.3f, 3 + i, Petals[i])), mat, 0.9f, 1.25f));
        protos.Add(Prototype(IslandAssets.SaveMesh("reeds", Reeds(9)), mat, 0.85f, 1.25f));
        data.detailPrototypes = protos.ToArray();
        data.SetDetailResolution(DetailRes, 32);
        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);   // число в клітинці = скільки пучків

        // Карта шарів землі [z, x, шар]: вона вдвічі грубша за карту трави.
        float[,,] splat = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        int k = DetailRes / data.alphamapWidth;
        int[,] grass = new int[DetailRes, DetailRes], tall = new int[DetailRes, DetailRes];
        int[][,] flowers = new int[Petals.Length][,];
        for (int i = 0; i < flowers.Length; i++) flowers[i] = new int[DetailRes, DetailRes];
        int[,] reeds = new int[DetailRes, DetailRes];
        float cell = data.size.x / DetailRes;
        System.Random rnd = new System.Random(7);

        for (int z = 0; z < DetailRes; z++)
            for (int x = 0; x < DetailRes; x++)
            {
                int sz = Mathf.Min(z / k, data.alphamapHeight - 1), sx = Mathf.Min(x / k, data.alphamapWidth - 1);
                float wx = -IslandShape.Half + (x + 0.5f) * cell, wz = -IslandShape.Half + (z + 0.5f) * cell;
                // Очерет — смугою вздовж берега озера: від мілини (по коліно) до ~1 м над водою.
                if (NearLake(wx, wz))
                {
                    float h = data.GetInterpolatedHeight((x + 0.5f) / DetailRes, (z + 0.5f) / DetailRes) + IslandShape.MinY;
                    float band = h - IslandShape.LakeLevel;
                    if (band > -0.7f && band < 1.0f && Mathf.PerlinNoise(wx * 0.08f + 3f, wz * 0.08f) > 0.38f && rnd.NextDouble() < 0.55)
                        reeds[z, x] = 1 + (rnd.NextDouble() < 0.4 ? 1 : 0);
                }
                // Скільки тут «трав'яної» фарби: лука — повністю, мох джунглів — наполовину (там будуть папороті).
                float w = splat[sz, sx, LGrass] + splat[sz, sx, LGrass2] + splat[sz, sx, LMoss] * 0.5f;
                if (w < 0.35f) continue;

                // Густота гуляє плямами: суцільний «килим» виглядає штучно, а так — галявини й зарості.
                float dens = Mathf.PerlinNoise(wx * 0.045f + 11f, wz * 0.045f + 3f);
                float r = (float)rnd.NextDouble();
                grass[z, x] = Mathf.RoundToInt(Mathf.Lerp(1f, 4f, dens) * w + r * 0.5f);
                // Висока трава — лише в найгустіших плямах.
                if (dens > 0.62f && r < (dens - 0.62f) * 4f) tall[z, x] = 1;

                // Квіти — куртинами (окремий шум, щоб не збігались з густою травою). Колір куртини — з ще одного,
                // дуже плавного шуму: сусідні куртини часто одного кольору, а через сотню метрів — інша барва.
                // Було 1 % клітинок — квіти тонули в траві. Тепер поріг нижчий, а в серці куртини квітка
                // майже в кожній клітинці, і трава там рідша (на справжній луці квіти теж витісняють траву).
                float fl = Mathf.PerlinNoise(wx * 0.06f + 40f, wz * 0.06f - 7f);
                float fr = (float)rnd.NextDouble();
                if (fl > 0.5f && fr < (fl - 0.5f) * 3.5f * w)
                {
                    grass[z, x] = Mathf.Max(1, grass[z, x] - 2);
                    float hue = Mathf.PerlinNoise(wx * 0.015f + 7f, wz * 0.015f + 1f) * 1.6f - 0.3f + (float)rnd.NextDouble() * 0.25f;
                    flowers[Mathf.Clamp((int)(hue * Petals.Length), 0, Petals.Length - 1)][z, x] = fl > 0.62f ? 2 : 1;
                }
            }

        data.SetDetailLayer(0, 0, 0, grass);
        data.SetDetailLayer(0, 0, 1, tall);
        for (int i = 0; i < flowers.Length; i++) data.SetDetailLayer(0, 0, 2 + i, flowers[i]);
        data.SetDetailLayer(0, 0, 2 + flowers.Length, reeds);

        terrain.detailObjectDistance = RenderDistance;
        terrain.detailObjectDensity = 1f;
        EditorUtility.SetDirty(data);
    }

    // Кольори пелюсток: білі, жовті, фіолетові, рожеві, блакитні.
    private static readonly Color[] Petals =
    {
        new Color(0.97f, 0.96f, 0.90f, 1f), new Color(1.00f, 0.82f, 0.25f, 1f), new Color(0.66f, 0.45f, 0.95f, 1f),
        new Color(1.00f, 0.55f, 0.74f, 1f), new Color(0.48f, 0.68f, 1.00f, 1f),
    };

    /// Швидка перевірка «біля озера»: спершу грубий прямокутник (дешево), потім справжній еліпс з нерівним краєм.
    private static bool NearLake(float x, float z)
    {
        Vector2 d = new Vector2(x, z) - IslandShape.Lake;
        if (Mathf.Abs(d.x) > IslandShape.LakeRadii.x * 1.35f || Mathf.Abs(d.y) > IslandShape.LakeRadii.y * 1.35f) return false;
        float q = IslandShape.LakeQ(x, z);
        return q > 0.8f && q < 1.3f;
    }

    /// Очерет: пучок довгих вузьких листків (1.2–1.8 м) і кілька стебел з коричневими «качанами» рогозу.
    private static Mesh Reeds(int seed)
    {
        Mesh m = Clump(8, 1.1f, 1.7f, 0.25f, seed, Color.clear);
        List<Vector3> v = new List<Vector3>(m.vertices);
        List<Vector2> uv = new List<Vector2>(m.uv);
        List<Color> col = new List<Color>(m.colors);
        List<int> t = new List<int>(m.triangles);
        System.Random rnd = new System.Random(seed * 7);
        Color head = new Color(0.28f, 0.15f, 0.07f, 1f);   // колір «качана» — через канал пелюсток шейдера
        for (int i = 0; i < 2; i++)
        {
            float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
            Vector3 top = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.15f + Vector3.up * Mathf.Lerp(1.3f, 1.8f, (float)rnd.NextDouble());
            // «Качан» — дві схрещені смужки 18 × 4 см (з будь-якого боку видно об'єм).
            for (int q = 0; q < 2; q++)
            {
                Vector3 side = (q == 0 ? Vector3.right : Vector3.forward) * 0.02f;
                int s = v.Count;
                v.Add(top - side); v.Add(top + side); v.Add(top - side + Vector3.up * 0.18f); v.Add(top + side + Vector3.up * 0.18f);
                for (int j = 0; j < 4; j++) { uv.Add(new Vector2(0.5f, 1f)); col.Add(head); }
                t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s + 1); t.Add(s + 2); t.Add(s + 3);
            }
        }
        Mesh r = new Mesh { name = "Reeds" };
        r.SetVertices(v); r.SetUVs(0, uv); r.SetColors(col); r.SetTriangles(t, 0);
        Vector3[] n = new Vector3[v.Count];
        for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
        r.normals = n;
        r.RecalculateBounds();
        return r;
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
                    float r = p % 2 == 0 ? 0.11f : 0.045f;                          // через одну — кінчик і западина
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
