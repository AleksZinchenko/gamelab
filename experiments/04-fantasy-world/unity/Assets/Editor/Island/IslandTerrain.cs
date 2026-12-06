using UnityEditor;
using UnityEngine;

/// Terrain острова: карта висот з IslandShape + шість текстурних шарів і правила, де який лежить.
///
/// Терміни:
/// - карта висот (heightmap) — сітка чисел 0…1, Unity множить їх на висоту Terrain;
/// - карта шарів (splatmap / alphamap) — для кожної клітинки «скільки тут трави, скелі, піску…»;
/// - шар (TerrainLayer) — текстура + розмір плитки в метрах.
public static class IslandTerrain
{
    private const int HeightRes = 1025;  // 960 м / 1024 ≈ 0.94 м на клітинку
    // ≈ 1.9 м на піксель карти шарів. 1024 давало генерацію ~26 с — впритул до ліміту MCP (~30 с),
    // після якого клієнт сам повторює виклик. Мальованому стилю м'якші переходи шарів не шкодять.
    private const int SplatRes = 512;
    private const int K = (HeightRes - 1) / SplatRes;   // скільки клітинок карти висот на піксель карти шарів (2)

    /// Шари: назва файлу в Assets/Art/Ground, запасний колір (якщо текстури ще нема), плитка в метрах.
    private struct LayerDef
    {
        public string File; public Color Fallback; public float Tile;
        public LayerDef(string file, Color fallback, float tile) { File = file; Fallback = fallback; Tile = tile; }
    }

    private static readonly LayerDef[] Layers =
    {
        new LayerDef("grass", new Color(0.42f, 0.68f, 0.25f), 12f),  // 0 трава лук
        new LayerDef("moss",  new Color(0.22f, 0.40f, 0.18f), 9f),   // 1 підстилка джунглів
        new LayerDef("rock",  new Color(0.55f, 0.42f, 0.30f), 14f),  // 2 скеля (урвища, каньйон)
        new LayerDef("dirt",  new Color(0.70f, 0.40f, 0.22f), 11f),  // 3 руда земля плато
        new LayerDef("sand",  new Color(0.86f, 0.78f, 0.58f), 8f),   // 4 пісок (пляж, мілина, дно)
        new LayerDef("path",  new Color(0.62f, 0.50f, 0.35f), 5f),   // 5 стежки
        // 6 холодніша трава плямами. Плитка 17 м, а не 12: повтори двох трав не збігаються,
        // і око не ловить «шахівницю», яку дає одна текстура на великій площі.
        new LayerDef("grass2", new Color(0.30f, 0.58f, 0.30f), 17f),
    };

    /// Стежки між зонами (для шару «стежка»; рельєф не міняють).
    private static readonly Vector2[][] Paths =
    {
        new[] { IslandShape.Spawn, new Vector2(70f, -140f), new Vector2(95f, -125f) },               // до озера
        new[] { IslandShape.Spawn, new Vector2(40f, -40f), new Vector2(80f, 15f), IslandShape.Atrium },
        new[] { IslandShape.Atrium, new Vector2(55f, 100f), new Vector2(25f, 145f), IslandShape.TowerHill },
        new[] { IslandShape.Atrium, IslandShape.RampFoot, IslandShape.RampTop, IslandShape.Plateau },
        new[] { IslandShape.Spawn, new Vector2(-40f, -80f), new Vector2(-95f, -35f) },               // до віадука
        new[] { new Vector2(-145f, -45f), new Vector2(-200f, 20f), new Vector2(-195f, 110f) },       // за віадуком — у джунглі
    };

    public static Terrain Build(Transform parent)
    {
        float size = IslandShape.Half * 2f;
        float range = IslandShape.MaxY - IslandShape.MinY;

        TerrainData data = new TerrainData { name = "IslandTerrain" };
        data.heightmapResolution = HeightRes;                  // спершу роздільність, потім розмір —
        data.size = new Vector3(size, range, size);            // інакше Unity перерахує розмір під стару сітку
        data.alphamapResolution = SplatRes;
        data.baseMapResolution = 1024;
        data.terrainLayers = BuildLayers();
        float[,] meters = Meters(size);                 // висоти рахуємо ОДИН раз — і для рельєфу, і для фарбування
        data.SetHeights(0, 0, Normalize(meters, range));

        // Граблі з CandaWorld: асет спершу записати на диск і перечитати, а вже потім фарбувати —
        // інакше після перезавантаження Unity шари «губляться» і вся земля одного кольору.
        string rel = IslandAssets.Root + "/IslandTerrain.asset";
        AssetDatabase.DeleteAsset(rel);
        AssetDatabase.CreateAsset(data, rel);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(rel, ImportAssetOptions.ForceSynchronousImport);
        data = AssetDatabase.LoadAssetAtPath<TerrainData>(rel);

        GameObject go = Terrain.CreateTerrainGameObject(data);   // разом із колайдером (TerrainCollider)
        go.name = "Земля (Terrain)";
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(-IslandShape.Half, IslandShape.MinY, -IslandShape.Half);

        Terrain terrain = go.GetComponent<Terrain>();
        terrain.heightmapPixelError = 4f;     // менше = точніше вдалині, але важче для відеокарти
        terrain.basemapDistance = 400f;       // далі цього текстури зливаються в одну «базову» — стежимо, щоб не близько
        terrain.drawInstanced = true;

        data.SetAlphamaps(0, 0, Splatmap(size, meters));
        terrain.Flush();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return terrain;
    }

    // ── висоти ──────────────────────────────────────────────────────────────

    /// Висоти в метрах на сітці карти висот: [z, x] — так Unity їх читає.
    private static float[,] Meters(float size)
    {
        float[,] m = new float[HeightRes, HeightRes];
        float step = size / (HeightRes - 1);
        // Мільйон точок — рахуємо рядки паралельно на всіх ядрах процесора: кожен рядок пише лише свої клітинки,
        // тож потоки одне одному не заважають. Було ~6 с в один потік — стало в рази менше.
        System.Threading.Tasks.Parallel.For(0, HeightRes, zi =>
        {
            for (int xi = 0; xi < HeightRes; xi++)
                m[zi, xi] = IslandShape.Height(-IslandShape.Half + xi * step, -IslandShape.Half + zi * step);
        });
        return m;
    }

    /// Метри → 0…1, як того хоче Terrain (0 = MinY, 1 = MaxY).
    private static float[,] Normalize(float[,] meters, float range)
    {
        float[,] hm = new float[HeightRes, HeightRes];
        for (int zi = 0; zi < HeightRes; zi++)
            for (int xi = 0; xi < HeightRes; xi++)
                hm[zi, xi] = (meters[zi, xi] - IslandShape.MinY) / range;
        return hm;
    }

    // ── шари ────────────────────────────────────────────────────────────────

    private static TerrainLayer[] BuildLayers()
    {
        TerrainLayer[] result = new TerrainLayer[Layers.Length];
        for (int i = 0; i < Layers.Length; i++)
        {
            LayerDef def = Layers[i];
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Ground/" + def.File + ".png");
            if (tex == null)
            {
                // Текстури з Meshy ще нема — ставимо однотонну, щоб генератор працював і без неї.
                tex = IslandAssets.SolidTexture("ground-" + def.File, def.Fallback);
                Debug.LogWarning("Острів: нема Assets/Art/Ground/" + def.File + ".png — шар однотонний.");
            }

            string rel = IslandAssets.Root + "/Layers/" + def.File + ".terrainlayer";
            AssetDatabase.DeleteAsset(rel);
            TerrainLayer layer = new TerrainLayer
            {
                name = def.File,
                diffuseTexture = tex,
                tileSize = new Vector2(def.Tile, def.Tile),
                smoothness = 0f,                       // мальований стиль — без відблисків на землі
                metallic = 0f,
                // Без цього URP бере глянець з альфа-каналу текстури, а в наших PNG альфа = 1,
                // тобто «максимальний глянець»: трава блищала жовтим, як мокра.
                smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly,
            };
            IslandAssets.EnsureFolder(IslandAssets.Root + "/Layers");
            AssetDatabase.CreateAsset(layer, rel);
            result[i] = AssetDatabase.LoadAssetAtPath<TerrainLayer>(rel);
        }
        return result;
    }

    private static float[,,] Splatmap(float size, float[,] hs)
    {
        int n = Layers.Length;
        float step = size / SplatRes;
        float[,,] map = new float[SplatRes, SplatRes, n];

        // hs — уже пораховані висоти рельєфу (1025 × 1025). Карта шарів 1024 × 1024, тож беремо
        // сусідню клітинку: зсув на пів клітинки (~0.5 м) для фарбування непомітний, а час — удвічі менший.

        // Теж паралельно по рядках; у кожного рядка свій масив ваг w (спільний потоки б перетирали).
        System.Threading.Tasks.Parallel.For(0, SplatRes, zi =>
        {
            float[] w = new float[n];
            float z = -IslandShape.Half + (zi + 0.5f) * step;
            for (int xi = 0; xi < SplatRes; xi++)
            {
                float x = -IslandShape.Half + (xi + 0.5f) * step;
                int hz = zi * K, hx = xi * K;                  // та сама точка на сітці висот
                float h = hs[hz, hx];
                // Нахил у градусах — з різниці висот сусідніх пікселів (по K клітинок висот убік).
                float gx = (hs[hz, Mathf.Min(HeightRes - 1, hx + K)] - hs[hz, Mathf.Max(0, hx - K)]) / (2f * step);
                float gz = (hs[Mathf.Min(HeightRes - 1, hz + K), hx] - hs[Mathf.Max(0, hz - K), hx]) / (2f * step);
                float slope = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;

                Weights(w, x, z, h, slope);
                KeepFourStrongest(w);   // шейдер Terrain малює по 4 шари за прохід — п'ятий коштує ще один прохід

                float sum = 0f;
                for (int i = 0; i < n; i++) sum += w[i];
                if (sum < 0.0001f) { w[0] = 1f; sum = 1f; }
                for (int i = 0; i < n; i++) map[zi, xi, i] = w[i] / sum;
            }
        });
        return map;
    }

    /// Правила: скільки якого шару в точці. Потім усе нормується до суми 1.
    private static void Weights(float[] w, float x, float z, float h, float slope)
    {
        Vector2 p = new Vector2(x, z);
        float S(float t) { return IslandShape.Smooth(t); }

        // трава — основа скрізь, де суша; частина її — холодніший відтінок великими плямами (40–120 м)
        w[0] = S((h - 1.5f) / 1.5f);
        float patch = S(IslandShape.Fbm(x / 90f + 40f, z / 90f - 20f, 3) * 1.6f + 0.5f);
        w[6] = w[0] * patch;
        w[0] *= 1f - patch;

        // джунглі: підстилка замість трави в зоні на північному заході
        float jungle = 1f - S((Vector2.Distance(p, IslandShape.Jungle) - 140f) / 50f);
        w[1] = (w[0] + w[6]) * jungle * 1.6f;
        w[0] *= 1f - jungle;
        w[6] *= 1f - jungle;

        // плато: руда земля зверху і на схилах довкола
        float plateau = 1f - S((Vector2.Distance(p, IslandShape.Plateau) - 105f) / 25f);
        w[3] = plateau * S((h - 25f) / 10f) * 1.8f;

        // пісок: пляж і мілина моря, дно й берег озера
        float lakeQ = IslandShape.LakeQ(x, z);
        float lakeShore = 1f - S((lakeQ - 1.08f) / 0.08f);
        w[4] = Mathf.Max(1f - S((h - 2.5f) / 1.5f), lakeShore) * 2f;

        // стежки
        float best = float.MaxValue;
        foreach (Vector2[] path in Paths) best = Mathf.Min(best, IslandShape.DistToPolyline(p, path));
        w[5] = (1f - S((best - 1.8f) / 2.2f)) * 1.4f * S((h - 3f) / 2f);

        // скеля: круті схили (урвища, стінки каньйону, боки плато). Перемагає все інше.
        float rock = S((slope - 33f) / 12f);
        w[2] = rock * 3f;
        float soft = 1f - rock;
        w[0] *= soft; w[1] *= soft; w[3] *= Mathf.Lerp(1f, soft, 0.6f); w[5] *= soft; w[6] *= soft;
    }

    /// Лишає чотири найсильніших шари в точці.
    private static void KeepFourStrongest(float[] w)
    {
        for (int pass = 0; pass < w.Length - 4; pass++)
        {
            int weakest = -1, nonZero = 0;
            float min = float.MaxValue;
            for (int i = 0; i < w.Length; i++)
            {
                if (w[i] <= 0f) continue;
                nonZero++;
                if (w[i] < min) { min = w[i]; weakest = i; }
            }
            if (nonZero <= 4) break;
            w[weakest] = 0f;
        }
    }
}
