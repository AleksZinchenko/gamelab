using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Водоспади: протока з озера → море (південне урвище) і три в каньйоні (голова і стіни), як на key art.
///
/// Кожен водоспад — стрічка (меш), що стікає по скелі трохи над її поверхнею, зі своїм шейдером
/// (Fantasy/Waterfall: струмені, піна), а внизу — бризки (система частинок) і пінна пляма на воді.
/// Terrain не вміє вертикальних стін (лише круті схили), тому вода тут — каскад по крутому схилу.
public static class IslandWaterfalls
{
    public static void Build(Transform parent)
    {
        GameObject root = new GameObject("Водоспади");
        root.transform.SetParent(parent, false);
        count = 0;

        Material fall = IslandAssets.Material("Waterfall", "Fantasy/Waterfall");
        Material spray = IslandAssets.ParticleMaterial("Spray", SoftDot());

        // 1. Протока з озера падає в море. Початок — де протока дійшла до краю урвища.
        if (IslandWater.OutletDir != Vector2.zero)
            Make(root.transform, "Водоспад протоки", IslandWater.OutletEnd, IslandWater.OutletDir,
                 IslandShape.LakeLevel - 0.05f, 10f, 0f, fall, spray);

        // 2. Каньйон: вода падає з краю (валу) до моря на дні. Край шукаємо від осі каньйону назовні.
        Vector2[] c = IslandShape.Canyon;
        Vector2 headDir = (c[0] - c[1]).normalized;                    // голова — продовження осі за кінець
        AddCanyonFall(root.transform, "Водоспад — голова каньйону", c[0], headDir, 16f, fall, spray);
        // Каньйон тече на південь (dir ≈ (−0.35, −0.94)): перпендикуляр (−dir.y, dir.x) дивиться на схід.
        Vector2 m1 = (c[1] + c[2]) * 0.5f, d1 = (c[2] - c[1]).normalized;
        AddCanyonFall(root.transform, "Водоспад — східна стіна", m1, new Vector2(-d1.y, d1.x), 9f, fall, spray);
        Vector2 m2 = (c[2] + c[3]) * 0.5f, d2 = (c[3] - c[2]).normalized;
        AddCanyonFall(root.transform, "Водоспад — західна стіна", m2, new Vector2(d2.y, -d2.x), 8f, fall, spray);
    }

    private static int count;   // номер водоспаду — для імен файлів мешів

    /// Від осі каньйону йдемо вбік: спершу дно, потім крута стіна (підйом > 1 м на метр), а де схил
    /// положчав (< 0.8 м на метр) — там край. Просто «поки росте» не годиться: на голові каньйону
    /// стіна переходить у схил пагорба з вежею, і пошук доповз би аж до вершини.
    private static void AddCanyonFall(Transform parent, string name, Vector2 axis, Vector2 outward, float width,
                                      Material fall, Material spray)
    {
        Vector2 p = axis;
        float h = IslandShape.Height(p.x, p.y);
        bool wall = false;
        // Не далі 42 м від осі: за формулою (IslandShape.CarveCanyon) дно ~16 м + стіна 24 м.
        // Без цієї межі на голові каньйону пошук ішов схилом пагорба аж до вершини (82 м).
        for (int i = 0; i < 42; i++)
        {
            Vector2 next = p + outward;
            float hn = IslandShape.Height(next.x, next.y);
            if (hn - h > 1f) wall = true;
            else if (wall && hn - h < 0.8f) break;
            p = next; h = hn;
        }
        // Трохи відступаємо від краю назад на плато — вода «виходить» з-за краю, а не з повітря.
        Vector2 start = p + outward * 2f;
        Make(parent, name, start, -outward, IslandShape.Height(start.x, start.y) + 0.4f, width, 0f, fall, spray);
    }

    /// Стрічка-каскад: від start у напрямку dir, над поверхнею землі, до рівня води внизу.
    private static void Make(Transform parent, string name, Vector2 start, Vector2 dir, float topY, float width,
                             float bottomY, Material fall, Material spray)
    {
        dir = dir.normalized;
        Vector2 side = new Vector2(-dir.y, dir.x);
        List<Vector3> centre = new List<Vector3>();
        float y = topY;
        Vector2 p = start;
        for (int i = 0; i < 400; i++)
        {
            float ground = IslandShape.Height(p.x, p.y);
            // Вода не тече вгору: висота лише спадає. Над скелею — 0.9 м, щоб не «тонула» в Terrain
            // (Terrain — сітка з кроком ~1 м, між вузлами він трохи відрізняється від формули).
            y = Mathf.Min(y, Mathf.Max(ground + 0.9f, bottomY));
            centre.Add(new Vector3(p.x, y, p.y));
            if (ground < bottomY - 0.3f) break;     // дійшли до води внизу
            p += dir * 0.5f;
        }
        if (centre.Count < 3) return;

        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = IslandAssets.SaveMesh("waterfall-" + (++count), Ribbon(centre, side, width));
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = fall;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Внизу: бризки і пінна пляма на воді.
        Vector3 bottom = centre[centre.Count - 1];
        Splash(go.transform, new Vector3(bottom.x, bottomY + 0.05f, bottom.z), width, spray);
    }

    /// Меш стрічки. UV: x поперек 0…1, y — метри вздовж течії, z — 0…1 від верху до низу (див. Waterfall.shader).
    private static Mesh Ribbon(List<Vector3> centre, Vector2 side, float width)
    {
        int n = centre.Count;
        Vector3 s = new Vector3(side.x, 0f, side.y);
        Vector3[] v = new Vector3[n * 2];
        List<Vector3> uv = new List<Vector3>(n * 2);
        int[] t = new int[(n - 1) * 6];

        float total = 0f;
        for (int i = 1; i < n; i++) total += Vector3.Distance(centre[i - 1], centre[i]);
        float run = 0f;
        for (int i = 0; i < n; i++)
        {
            if (i > 0) run += Vector3.Distance(centre[i - 1], centre[i]);
            float w = width * (0.5f + 0.15f * run / total);           // донизу стрічка трохи ширшає
            v[i * 2] = centre[i] - s * w;
            v[i * 2 + 1] = centre[i] + s * w;
            uv.Add(new Vector3(0f, run, run / total));
            uv.Add(new Vector3(1f, run, run / total));
        }
        for (int i = 0; i < n - 1; i++)
        {
            int a = i * 2;
            t[i * 6] = a; t[i * 6 + 1] = a + 2; t[i * 6 + 2] = a + 1;
            t[i * 6 + 3] = a + 1; t[i * 6 + 4] = a + 2; t[i * 6 + 5] = a + 3;
        }
        Mesh m = new Mesh { name = "Waterfall", vertices = v, triangles = t };
        m.SetUVs(0, uv);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// Бризки (система частинок) + пінна пляма на воді під водоспадом.
    private static void Splash(Transform parent, Vector3 pos, float width, Material spray)
    {
        GameObject go = new GameObject("Бризки");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);       // конус частинок дивиться вгору

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.prewarm = true;                                            // одразу «в розпалі», а не з нуля
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(width * 0.25f, width * 0.55f);
        main.startColor = new Color(1f, 1f, 1f, 0.45f);
        main.gravityModifier = 0.15f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;

        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = 10f + width * 2f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = width * 0.35f;

        // Частинка росте і тане: бризки перетворюються на легку мряку.
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));
        ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
        colour.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        colour.color = g;

        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = spray;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Пінна пляма: пласкі «круги» тієї ж м'якої текстури на поверхні води.
        GameObject foam = GameObject.CreatePrimitive(PrimitiveType.Quad);
        foam.name = "Піна під водоспадом";
        Object.DestroyImmediate(foam.GetComponent<Collider>());
        foam.transform.SetParent(parent, false);
        foam.transform.position = pos + Vector3.up * 0.03f;
        foam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        foam.transform.localScale = new Vector3(width * 2.2f, width * 2.2f, 1f);
        foam.GetComponent<MeshRenderer>().sharedMaterial = spray;
    }

    /// М'яка біла «пляма» 64×64: непрозора в центрі, прозора до краю. Текстура для бризок і піни.
    private static Texture2D SoftDot()
    {
        const int n = 64;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                px[y * n + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            }
        t.SetPixels(px);
        t.Apply();
        IslandAssets.EnsureFolder(IslandAssets.Root + "/Textures");
        string rel = IslandAssets.Root + "/Textures/soft-dot.asset";
        AssetDatabase.DeleteAsset(rel);
        AssetDatabase.CreateAsset(t, rel);
        return t;
    }
}
