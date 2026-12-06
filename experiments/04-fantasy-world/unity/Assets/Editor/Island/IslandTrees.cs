using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Дерева, пальми, кущі, папороті — моделі з Meshy (Assets/Art/Vegetation/<вид>/<вид>.fbx + .png),
/// розставлені як «дерева» Terrain (малюються пачками; колайдери стовбурів — з префабів).
///
/// Модель з Meshy приходить у сантиметрах, з опорою в центрі моделі. Тому для кожного виду
/// робимо свою копію меша: опора — в основі стовбура, висота — справжня для виду. Потім префаб
/// з шейдером Fantasy/Foliage (вітер, м'яке світло, тіні) і правила, де вид росте.
public static class IslandTrees
{
    // Індекси шарів землі — як у IslandTerrain.Layers.
    private const int LGrass = 0, LMoss = 1, LRock = 2, LDirt = 3, LSand = 4, LPath = 5, LGrass2 = 6;

    public static readonly Vector2 GiantTree = new Vector2(-195f, 165f);

    /// Вид рослини: файл, висота моделі, сила вітру, радіус колайдера стовбура (0 — крізь нього можна пройти).
    private class Species
    {
        public string Name; public float Height, Wind, Trunk;
        public float Step;                               // крок сітки розстановки, м (≈ відстань між сусідами)
        public System.Func<Spot, float> Chance;          // імовірність вирости в цій точці (0…1)
        public int Index = -1;                           // номер прототипу в Terrain (-1 — моделі ще нема)
        public bool JungleOnly;                          // росте лише в джунглях — далекі точки навіть не перевіряємо (швидше)
    }

    /// Усе, що правила знають про точку острова.
    internal struct Spot
    {
        public float X, Z, H, Slope;                     // висота, м; нахил, градуси
        public float Grass, Moss, Rock, Dirt, Sand, Path;
        public float Jungle;                             // 1 — глибоко в джунглях, 0 — поза ними
        public float Groves;                             // шум «гаїв»: де на луці ростуть купки дерев
    }

    private static readonly Species[] All =
    {
        // Кругле листяне — гаями на луках, не на стежках, не на крутому.
        new Species { Name = "tree", Height = 13f, Wind = 0.3f, Trunk = 0.6f, Step = 11f,
            Chance = s => s.Grass > 0.6f && s.Slope < 22f && s.Path < 0.15f ? Mathf.Clamp01((s.Groves - 0.42f) * 2.5f) * (1f - s.Jungle) : 0f },
        // Тропічне — густо в джунглях.
        new Species { Name = "jungle", Height = 18f, Wind = 0.35f, Trunk = 0.5f, Step = 11f, JungleOnly = true,
            Chance = s => s.Slope < 35f && s.Path < 0.15f && s.Rock < 0.4f ? s.Jungle * 0.8f : 0f },
        // Пальми — на піску вище води: пляж і береги озера.
        new Species { Name = "palm", Height = 10f, Wind = 0.45f, Trunk = 0.3f, Step = 11f,
            Chance = s => s.Sand > 0.5f && s.H > 1.2f && s.H < 14f && s.Slope < 20f && !InLake(s) ? 0.45f : 0f },
        // Кущі — скрізь, де трава, рідкими купками; у джунглях густіше.
        new Species { Name = "bush", Height = 1.4f, Wind = 0.08f, Trunk = 0f, Step = 6f,
            Chance = s => (s.Grass + s.Moss) > 0.5f && s.Slope < 30f && s.Path < 0.1f ? 0.12f + 0.25f * s.Jungle + 0.2f * Mathf.Clamp01((s.Groves - 0.45f) * 3f) : 0f },
        // Квітучий кущ (рожеві квіти) — на луках, куртинами там, де й квітів трави більше.
        new Species { Name = "flowerbush", Height = 1.5f, Wind = 0.08f, Trunk = 0f, Step = 9f,
            Chance = s => s.Grass > 0.6f && s.Slope < 25f && s.Path < 0.1f
                ? (0.06f + 0.5f * Mathf.Clamp01((Mathf.PerlinNoise(s.X * 0.06f + 40f, s.Z * 0.06f - 7f) - 0.55f) * 4f)) * (1f - s.Jungle) : 0f },
        // Папороті — підлісок джунглів.
        new Species { Name = "fern", Height = 1.5f, Wind = 0.12f, Trunk = 0f, Step = 4f, JungleOnly = true,
            Chance = s => s.Slope < 35f && s.Path < 0.1f ? s.Jungle * 0.55f : 0f },
    };

    public static void Build(Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        List<TreePrototype> protos = new List<TreePrototype>();
        foreach (Species sp in All)
        {
            GameObject prefab = Prefab(sp.Name, sp.Height, sp.Wind, sp.Trunk);
            if (prefab == null) continue;                 // моделі ще нема — вид пропускаємо
            sp.Index = protos.Count;
            protos.Add(new TreePrototype { prefab = prefab });
        }
        GameObject giant = Prefab("giant", 60f, 0.15f, 6f);
        int giantIndex = -1;
        if (giant != null) { giantIndex = protos.Count; protos.Add(new TreePrototype { prefab = giant }); }

        data.treePrototypes = protos.ToArray();
        List<TreeInstance> trees = new List<TreeInstance>();
        float[,,] splat = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        System.Random rnd = new System.Random(2026);

        foreach (Species sp in All)
        {
            if (sp.Index < 0) continue;
            // Сітка з кроком Step лише рахує «скільки спроб»; кожна точка зсувається на ±1.2 кроку — далі за
            // свою клітинку, тож сусіди перемішуються: де густо, де галявина, і жодних рядів, як у саду.
            for (float z = -IslandShape.Half + sp.Step * 0.5f; z < IslandShape.Half; z += sp.Step)
                for (float x = -IslandShape.Half + sp.Step * 0.5f; x < IslandShape.Half; x += sp.Step)
                {
                    float px = x + ((float)rnd.NextDouble() - 0.5f) * sp.Step * 2.4f;
                    float pz = z + ((float)rnd.NextDouble() - 0.5f) * sp.Step * 2.4f;
                    float roll = (float)rnd.NextDouble();
                    if (Mathf.Abs(px) > IslandShape.Half - 1f || Mathf.Abs(pz) > IslandShape.Half - 1f) continue;   // зсув виніс за край Terrain
                    // Джунглі — коло ~185 м (+ нерівний край до 30 м): далі 230 м від центру їх точно нема.
                    if (sp.JungleOnly && (px - IslandShape.Jungle.x) * (px - IslandShape.Jungle.x) + (pz - IslandShape.Jungle.y) * (pz - IslandShape.Jungle.y) > 230f * 230f) continue;
                    Spot s = Read(px, pz, splat, data);
                    if (s.H < 0.8f || Reserved(px, pz)) continue;
                    if (roll >= sp.Chance(s)) continue;
                    trees.Add(Instance(sp.Index, px, pz, s.H, rnd, 0.7f, 1.3f));   // розкид розміру — ліс не «під лінійку»
                }
        }
        if (giantIndex >= 0)
            trees.Add(Instance(giantIndex, GiantTree.x, GiantTree.y, IslandShape.Height(GiantTree.x, GiantTree.y), rnd, 1f, 1f));

        data.SetTreeInstances(trees.ToArray(), true);   // true — «посадити» на висоту Terrain
        terrain.treeDistance = 1200f;                   // дерева видно через увесь острів
        terrain.treeBillboardDistance = 1200f;          // без пласких «картонок»: наш шейдер їх не вміє
        terrain.treeMaximumFullLODCount = 5000;
        EditorUtility.SetDirty(data);
        Debug.Log("Острів: дерев і кущів посаджено " + trees.Count);
    }

    // ── правила ────────────────────────────────────────────────────────────

    internal static bool InLake(Spot s) => IslandShape.LakeQ(s.X, s.Z) < 1.08f;

    /// Місця, де нічого не саджаємо: будівлі блокауту, вершина з вежею, старт гравця, велетенське дерево.
    internal static bool Reserved(float x, float z)
    {
        Vector2 p = new Vector2(x, z);
        return Vector2.Distance(p, IslandShape.TowerHill) < 32f || Vector2.Distance(p, IslandShape.Atrium) < 36f
            || Vector2.Distance(p, IslandShape.Spawn) < 14f || Vector2.Distance(p, GiantTree) < 26f
            || Vector2.Distance(p, IslandShape.Plateau) < 80f;   // плато — руде брухтове селище, без зелені
    }

    internal static Spot Read(float x, float z, float[,,] splat, TerrainData data)
    {
        // Висоту й нахил беремо в самого Terrain (він їх уже знає, відповідає миттєво), а не з формули
        // IslandShape.Height: точок тут ~100 тис., формула на кожну тричі давала 8 с із 25 дозволених.
        float nx = (x + IslandShape.Half) / data.size.x, nz = (z + IslandShape.Half) / data.size.z;
        Spot s = new Spot { X = x, Z = z, H = data.GetInterpolatedHeight(nx, nz) + IslandShape.MinY };
        s.Slope = data.GetSteepness(nx, nz);
        int sx = Mathf.Clamp((int)((x + IslandShape.Half) / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
        int sz = Mathf.Clamp((int)((z + IslandShape.Half) / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
        s.Grass = splat[sz, sx, LGrass] + splat[sz, sx, LGrass2];
        s.Moss = splat[sz, sx, LMoss]; s.Rock = splat[sz, sx, LRock]; s.Dirt = splat[sz, sx, LDirt];
        s.Sand = splat[sz, sx, LSand]; s.Path = splat[sz, sx, LPath];
        // Джунглі: коло ~170 м навколо центру зони з нерівним (шумовим) краєм.
        float d = Vector2.Distance(new Vector2(x, z), IslandShape.Jungle) + (Mathf.PerlinNoise(x * 0.02f, z * 0.02f) - 0.5f) * 60f;
        s.Jungle = Mathf.Clamp01((185f - d) / 40f) * Mathf.Clamp01(s.Moss + s.Grass);
        s.Groves = Mathf.PerlinNoise(x * 0.018f + 50f, z * 0.018f + 20f);
        return s;
    }

    private static TreeInstance Instance(int proto, float x, float z, float h, System.Random rnd, float minScale, float maxScale)
    {
        float scale = Mathf.Lerp(minScale, maxScale, (float)rnd.NextDouble());
        // Позиція в Terrain — частки 0…1 від його розміру (x, z) і висоти (y).
        float size = IslandShape.Half * 2f;
        return new TreeInstance
        {
            prototypeIndex = proto,
            position = new Vector3((x + IslandShape.Half) / size, (h - IslandShape.MinY) / (IslandShape.MaxY - IslandShape.MinY), (z + IslandShape.Half) / size),
            widthScale = scale, heightScale = scale * Mathf.Lerp(0.92f, 1.08f, (float)rnd.NextDouble()),
            rotation = (float)rnd.NextDouble() * Mathf.PI * 2f,   // кожне дерево повернуте по-своєму
            color = Color.white, lightmapColor = Color.white,
        };
    }

    // ── модель → префаб ────────────────────────────────────────────────────

    /// Модель Meshy → свій меш (опора в основі, висота в метрах) → префаб з матеріалом Foliage і колайдером.
    private static GameObject Prefab(string name, float height, float wind, float trunk)
    {
        // Кеш: префаб з минулого прогону ще годиться, якщо FBX відтоді не міняли, висота та сама і колайдер той самий.
        // Тоді лише оновлюємо вітер у матеріалі — замість запису меша, матеріалу й префаба (~0.5 с на вид).
        string prefabPath = IslandAssets.Root + "/Prefabs/veg-" + name + ".prefab";
        string fbx = "Assets/Art/Vegetation/" + name + "/" + name + ".fbx";
        GameObject cached = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (cached != null && System.IO.File.Exists(fbx)
            && System.IO.File.GetLastWriteTimeUtc(fbx) < System.IO.File.GetLastWriteTimeUtc(prefabPath))
        {
            MeshFilter mf = cached.GetComponent<MeshFilter>();
            MeshRenderer cr = cached.GetComponent<MeshRenderer>();
            CapsuleCollider cc = cached.GetComponent<CapsuleCollider>();
            bool sameTrunk = trunk > 0f ? cc != null && Mathf.Approximately(cc.radius, trunk) : cc == null;
            if (mf != null && mf.sharedMesh != null && cr != null && cr.sharedMaterial != null && sameTrunk
                && Mathf.Abs(mf.sharedMesh.bounds.size.y - height) < 0.01f)
            {
                cr.sharedMaterial.SetFloat("_WindStrength", wind);
                EditorUtility.SetDirty(cr.sharedMaterial);
                return cached;
            }
        }

        if (!Model("Assets/Art/Vegetation/", name, height, true, out Mesh m, out Texture2D tex)) return null;
        Material mat = FoliageMaterial("Veg-" + name, tex, height, wind);

        GameObject go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        if (trunk > 0f)
        {
            // Колайдер лише стовбура: під кроною можна пройти, а крізь стовбур — ні.
            CapsuleCollider c = go.AddComponent<CapsuleCollider>();
            c.radius = trunk; c.height = height * 0.5f; c.center = new Vector3(0f, height * 0.25f, 0f);
        }
        IslandAssets.EnsureFolder(IslandAssets.Root + "/Prefabs");
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, IslandAssets.Root + "/Prefabs/veg-" + name + ".prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    /// Один прохід перед генерацією: усім моделям Meshy (рослини, предмети, живність) — «читабельні вершини»
    /// і без матеріалів з FBX. Переімпорт можливий лише поза «пакетом» StartAssetEditing, тому робимо його тут,
    /// а потім предмети й живність можна будувати вже в пакеті (там дрібні асети імпортуються разом — швидше).
    public static void PrepareModels()
    {
        string[] dirs = { "Assets/Art/Vegetation", "Assets/Art/Props", "Assets/Art/Critters" };
        foreach (string dir in dirs)
        {
            if (!AssetDatabase.IsValidFolder(dir)) continue;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { dir }))
            {
                ModelImporter imp = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                if (imp == null || (imp.isReadable && imp.materialImportMode == ModelImporterMaterialImportMode.None)) continue;
                imp.isReadable = true;
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.SaveAndReimport();
            }
        }
    }

    /// Матеріал Fantasy/Foliage для моделі Meshy, одразу збережений на диск.
    public static Material FoliageMaterial(string name, Texture2D tex, float height, float wind)
    {
        Material mat = IslandAssets.Material(name, "Fantasy/Foliage");
        mat.SetTexture("_BaseMap", tex);
        mat.SetFloat("_Height", height);
        mat.SetFloat("_WindStrength", wind);
        mat.enableInstancing = true;
        // Зберегти на диск ОДРАЗУ: переімпорт наступної моделі (SaveAndReimport) перечитує асети з диска,
        // і незбережені властивості (текстура!) губляться — дерево ставало білим.
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);
        return mat;
    }

    /// Модель Meshy (<dir><name>/<name>.fbx + .png) → свій меш-асет: розмір height метрів по висоті,
    /// опора — центр основи (bottom = true: дерева, каміння) або центр моделі (false: птахи, риби).
    /// Моделі ще нема — false (вид просто пропускаємо).
    public static bool Model(string dir, string name, float height, bool bottom, out Mesh mesh, out Texture2D tex)
    {
        mesh = null;
        string d = dir + name + "/";
        ModelImporter imp = AssetImporter.GetAtPath(d + name + ".fbx") as ModelImporter;
        tex = AssetDatabase.LoadAssetAtPath<Texture2D>(d + name + ".png");
        if (imp == null || tex == null) return false;
        if (!imp.isReadable || imp.materialImportMode != ModelImporterMaterialImportMode.None)
        {
            imp.isReadable = true;                                          // щоб скопіювати вершини
            imp.materialImportMode = ModelImporterMaterialImportMode.None;  // свій матеріал, не з FBX
            imp.SaveAndReimport();
        }
        Mesh src = AssetDatabase.LoadAssetAtPath<Mesh>(d + name + ".fbx");

        // Опора й масштаб: висота стає height метрів (FBX від Meshy — у сантиметрах, опора посередині).
        Bounds b = src.bounds;
        float k = height / b.size.y;
        Vector3 pivot = bottom ? new Vector3(b.center.x, b.min.y, b.center.z) : b.center;
        Vector3[] v = src.vertices;
        for (int i = 0; i < v.Length; i++) v[i] = (v[i] - pivot) * k;
        Mesh m = new Mesh { name = name, indexFormat = src.indexFormat };
        m.vertices = v; m.uv = src.uv; m.triangles = src.triangles;
        m.normals = src.normals;                       // нормалі від масштабу не змінюються (він однаковий по осях)
        m.RecalculateBounds();
        mesh = IslandAssets.SaveMesh((dir.Contains("Vegetation") ? "veg-" : "model-") + name, m);
        return true;
    }
}
