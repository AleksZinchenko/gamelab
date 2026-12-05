using System.Collections.Generic;
using UnityEngine;

/// Вода: море до горизонту, озеро, протока з озера до урвища.
///
/// Поки це прості напівпрозорі поверхні. Хвилі, піна біля берега, водоспади —
/// окремий крок (спеціальний шейдер води). Зараз головне — щоб вода стояла на
/// правильних висотах, не вилазила за береги і крізь неї було видно дно на мілині.
public static class IslandWater
{
    /// Де протока доходить до краю урвища і куди тече — звідти починається водоспад у море.
    public static Vector2 OutletEnd, OutletDir;

    public static void Build(Transform parent)
    {
        GameObject root = new GameObject("Вода");
        root.transform.SetParent(parent, false);
        EnableDepthTexture();

        // Море: квадрат 12 × 12 км. Його край ховає туман — горизонт виглядає безкраїм.
        // Шейдер Fantasy/StylizedWater: колір за глибиною, брижі, іскри, піна біля берега.
        Material sea = WaterMaterial("Water-Sea",
            new Color(0.22f, 0.82f, 0.78f, 0.40f),   // мілина: світла бірюза, прозора
            new Color(0.04f, 0.36f, 0.62f, 0.96f),   // глибина: насичена синява (темніша виглядала сірою)
            6f, 0.22f);
        GameObject seaGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        seaGo.name = "Море";
        Object.DestroyImmediate(seaGo.GetComponent<Collider>());   // без колайдера — у воду можна зайти
        seaGo.transform.SetParent(root.transform, false);
        seaGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // Quad стоїть вертикально — кладемо його
        seaGo.transform.localScale = new Vector3(12000f, 12000f, 1f);
        Setup(seaGo, sea);
        seaGo.AddComponent<WaterSurface>().Level = 0f;   // для героїні: тут можна плисти (море — всюди)

        // Озеро й протока: насичена бірюза, прозоріша за море (мілко, видно пісок).
        // Озеро мілке й тепле: перехід до глибини швидший (3 м), брижі дрібніші.
        Material lake = WaterMaterial("Water-Lake",
            new Color(0.32f, 0.90f, 0.78f, 0.40f),
            new Color(0.04f, 0.42f, 0.54f, 0.92f),
            3f, 0.35f);
        Mesh lakeMesh = IslandAssets.SaveMesh("water-lake", LakeMesh());
        Mesh outletMesh = IslandAssets.SaveMesh("water-outlet", OutletMesh());
        GameObject lakeGo = MeshObject(root.transform, "Озеро", lakeMesh, lake);
        WaterSurface lw = lakeGo.AddComponent<WaterSurface>();   // овал озера: де героїня пливе
        lw.Level = IslandShape.LakeLevel; lw.Center = IslandShape.Lake; lw.Radii = IslandShape.LakeRadii * 1.15f;
        MeshObject(root.transform, "Протока", outletMesh, lake);
    }

    /// Овал трохи більший за лінію води (q = 1.15): його край ховається під берегом,
    /// бо берег вищий за воду. Прямокутник, як було, вилазив над низьким пляжем.
    private static Mesh LakeMesh()
    {
        const int seg = 96;
        Vector2 c = IslandShape.Lake, r = IslandShape.LakeRadii * 1.15f;
        float y = IslandShape.LakeLevel;
        Vector3[] v = new Vector3[seg + 1];
        int[] t = new int[seg * 3];
        v[0] = new Vector3(c.x, y, c.y);                                   // центр
        for (int i = 0; i < seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            v[i + 1] = new Vector3(c.x + Mathf.Cos(a) * r.x, y, c.y + Mathf.Sin(a) * r.y);
            // трикутник «центр → наступна точка → поточна»: так нормаль дивиться вгору
            t[i * 3] = 0; t[i * 3 + 1] = (i + 1) % seg + 1; t[i * 3 + 2] = i + 1;
        }
        return Finish("WaterLake", v, t);
    }

    /// Стрічка води вздовж русла протоки. Йдемо від озера кроками по 2 м і зупиняємось там,
    /// де береги опускаються нижче води — це край урвища (далі буде водоспад у море).
    private static Mesh OutletMesh()
    {
        const float half = 6f;      // напівширина стрічки: русло 4 м + запас під берег
        float y = IslandShape.LakeLevel - 0.05f;
        List<Vector3> v = new List<Vector3>();
        List<int> t = new List<int>();
        Vector2[] line = IslandShape.Outlet;

        for (int s = 0; s < line.Length - 1; s++)
        {
            Vector2 a = line[s], b = line[s + 1];
            Vector2 dir = (b - a).normalized;
            Vector2 side = new Vector2(-dir.y, dir.x);                     // перпендикуляр до русла
            int steps = Mathf.CeilToInt(Vector2.Distance(a, b) / 2f);
            for (int k = 0; k <= steps; k++)
            {
                Vector2 p = Vector2.Lerp(a, b, k / (float)steps);
                // берег за 12 м убік нижчий за воду → урвище, далі не ведемо
                Vector2 bank = p + side * 12f;
                if (IslandShape.Height(bank.x, bank.y) < IslandShape.LakeLevel + 0.3f && v.Count > 0)
                    return Ribbon(v, t);
                OutletEnd = p;      // остання точка, де ще є береги, — тут вода перевалиться через край
                OutletDir = dir;
                v.Add(new Vector3(p.x - side.x * half, y, p.y - side.y * half));
                v.Add(new Vector3(p.x + side.x * half, y, p.y + side.y * half));
            }
        }
        return Ribbon(v, t);
    }

    /// З'єднує пари точок (лівий/правий берег) у смугу трикутників.
    private static Mesh Ribbon(List<Vector3> v, List<int> t)
    {
        for (int i = 0; i + 3 < v.Count; i += 2)
        {
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i + 1); t.Add(i + 3); t.Add(i + 2);
        }
        return Finish("WaterOutlet", v.ToArray(), t.ToArray());
    }

    private static Mesh Finish(string name, Vector3[] v, int[] t)
    {
        Mesh m = new Mesh { name = name, vertices = v, triangles = t };
        m.RecalculateNormals();
        // Якщо трикутники вийшли «спиною» догори — перевертаємо: вода видна лише з лицьового боку.
        if (m.normals.Length > 0 && m.normals[0].y < 0f)
        {
            for (int i = 0; i < t.Length; i += 3) { int tmp = t[i]; t[i] = t[i + 1]; t[i + 1] = tmp; }
            m.triangles = t;
            m.RecalculateNormals();
        }
        m.RecalculateBounds();
        return m;
    }

    private static Material WaterMaterial(string name, Color shallow, Color deep, float depthScale, float waveScale)
    {
        Material m = IslandAssets.Material(name, "Fantasy/StylizedWater");
        m.SetColor("_ShallowColor", shallow);
        m.SetColor("_DeepColor", deep);
        m.SetFloat("_DepthScale", depthScale);
        m.SetFloat("_WaveScale", waveScale);
        m.SetColor("_SkyColor", new Color(0.80f, 0.88f, 0.96f));   // = колір туману й горизонту
        return m;
    }

    /// Шейдеру води потрібна «карта глибини сцени» — у налаштуваннях URP вона за замовчуванням вимкнена.
    /// Вмикаємо в усіх рівнях якості (PC і Mobile), інакше вода без піни й без переходу мілина→глибина.
    private static void EnableDepthTexture()
    {
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            var urp = QualitySettings.GetRenderPipelineAssetAt(i) as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (urp == null || urp.supportsCameraDepthTexture) continue;
            urp.supportsCameraDepthTexture = true;
            UnityEditor.EditorUtility.SetDirty(urp);
        }
    }

    private static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material mat)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        Setup(go, mat);
        return go;
    }

    private static void Setup(GameObject go, Material mat)
    {
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr == null) mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
