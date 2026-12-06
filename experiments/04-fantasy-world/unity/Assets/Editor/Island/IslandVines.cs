using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// Ліани в джунглях — меші кодом (шейдер Fantasy/Vine): тонке стебло-стрічка з листками.
///
/// Беремо справжні дерева джунглів, які вже посадив Terrain (IslandTrees), і:
///  - з крони частини дерев звисають пасма (3–9 м, не до самої землі);
///  - між сусідніми деревами провисає дуга («ланцюгова лінія» — так висить будь-яка мотузка);
///  - з велетенського дерева спадає густа завіса.
/// Усе ділимо на квадрати 80 × 80 м — по одному мешу на квадрат: відеокарта малює ділянку одним викликом,
/// а квадрати поза кадром просто відкидає.
public static class IslandVines
{
    private const float Chunk = 80f;

    private class Part
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Color> C = new List<Color>();
        public readonly List<int> T = new List<int>();
    }

    private static readonly Dictionary<Vector2Int, Part> parts = new Dictionary<Vector2Int, Part>();
    private static System.Random rnd;

    public static void Build(Transform parent, Terrain terrain)
    {
        parts.Clear();
        rnd = new System.Random(99);
        TerrainData data = terrain.terrainData;
        int jungle = -1, giant = -1;
        for (int i = 0; i < data.treePrototypes.Length; i++)
        {
            string n = data.treePrototypes[i].prefab != null ? data.treePrototypes[i].prefab.name : "";
            if (n == "veg-jungle") jungle = i;
            if (n == "veg-giant") giant = i;
        }

        // Стовбури джунглів у метрах світу: (x, висота землі, z) і масштаб дерева.
        List<Vector4> trunks = new List<Vector4>();
        Vector3 size = data.size;
        foreach (TreeInstance t in data.treeInstances)
        {
            Vector3 w = new Vector3(t.position.x * size.x - IslandShape.Half, t.position.y * size.y + IslandShape.MinY, t.position.z * size.z - IslandShape.Half);
            if (t.prototypeIndex == jungle) trunks.Add(new Vector4(w.x, w.y, w.z, t.heightScale));
            if (t.prototypeIndex == giant) Giant(w, t.heightScale, terrain);
        }

        foreach (Vector4 t in trunks)
        {
            Vector3 foot = new Vector3(t.x, t.y, t.z);
            float h = 18f * t.w;                                   // висота дерева джунглів (див. IslandTrees)
            if (rnd.NextDouble() < 0.7)
            {
                int strands = 3 + rnd.Next(5);
                for (int i = 0; i < strands; i++)
                {
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    float r = Mathf.Lerp(1.2f, 3.2f, (float)rnd.NextDouble()) * t.w;
                    Vector3 top = foot + new Vector3(Mathf.Cos(a) * r, h * Mathf.Lerp(0.55f, 0.72f, (float)rnd.NextDouble()), Mathf.Sin(a) * r);
                    Hang(top, Mathf.Lerp(3f, 9f, (float)rnd.NextDouble()), terrain);
                }
            }
            // Дуга до найближчого сусіда (кожна пара — один раз: лише до сусіда «праворуч» за x).
            Vector4 best = Vector4.zero; float bestD = 1e9f;
            foreach (Vector4 o in trunks)
            {
                if (o.x <= t.x) continue;
                float d = Vector2.Distance(new Vector2(t.x, t.z), new Vector2(o.x, o.z));
                if (d > 5f && d < 15f && d < bestD) { bestD = d; best = o; }
            }
            if (bestD < 1e8f && rnd.NextDouble() < 0.55)
            {
                Vector3 a = foot + Vector3.up * h * Mathf.Lerp(0.5f, 0.65f, (float)rnd.NextDouble());
                Vector3 b = new Vector3(best.x, best.y, best.z) + Vector3.up * 18f * best.w * Mathf.Lerp(0.5f, 0.65f, (float)rnd.NextDouble());
                Swag(a, b, Mathf.Lerp(1.5f, 3.5f, (float)rnd.NextDouble()));
            }
        }

        Material mat = IslandAssets.Material("Vine", "Fantasy/Vine");
        GameObject root = new GameObject("Ліани");
        root.transform.SetParent(parent, false);
        int verts = 0;
        foreach (KeyValuePair<Vector2Int, Part> kv in parts)
        {
            Part p = kv.Value;
            Mesh m = new Mesh { name = "vines-" + kv.Key.x + "-" + kv.Key.y, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(p.V); m.SetNormals(p.N); m.SetColors(p.C); m.SetTriangles(p.T, 0);
            m.RecalculateBounds();
            m = IslandAssets.SaveMesh(m.name, m);
            GameObject go = new GameObject(m.name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            verts += p.V.Count;
        }
        Debug.Log("Острів: ліани — " + parts.Count + " ділянок, " + verts + " вершин");
    }

    /// Завіса з велетенського дерева: два десятки довгих пасом по колу під кроною.
    private static void Giant(Vector3 foot, float scale, Terrain terrain)
    {
        for (int i = 0; i < 26; i++)
        {
            float a = i / 26f * Mathf.PI * 2f + (float)rnd.NextDouble() * 0.2f;
            float r = Mathf.Lerp(5f, 13f, (float)rnd.NextDouble()) * scale;
            Vector3 top = foot + new Vector3(Mathf.Cos(a) * r, Mathf.Lerp(26f, 36f, (float)rnd.NextDouble()) * scale, Mathf.Sin(a) * r);
            Hang(top, Mathf.Lerp(10f, 24f, (float)rnd.NextDouble()), terrain);
        }
    }

    /// Пасмо, що звисає з точки top на length метрів (але кінець не нижче 1.2 м над землею).
    private static void Hang(Vector3 top, float length, Terrain terrain)
    {
        float ground = terrain.SampleHeight(top) + terrain.transform.position.y;
        length = Mathf.Min(length, top.y - ground - 1.2f);
        if (length < 1.5f) return;
        int n = Mathf.CeilToInt(length / 0.35f);
        Vector3[] pts = new Vector3[n + 1];
        float[] free = new float[n + 1];
        Vector2 drift = new Vector2((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f) * 0.6f;   // висить не по шнурку
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            pts[i] = top + new Vector3(drift.x * t * t, -length * t, drift.y * t * t);
            free[i] = t;                                     // що нижче, то вільніше гойдається
        }
        Strand(pts, free);
    }

    /// Дуга між двома точками, що провисає на sag метрів посередині (парабола — досить близько до ланцюгової лінії).
    private static void Swag(Vector3 a, Vector3 b, float sag)
    {
        int n = Mathf.CeilToInt(Vector3.Distance(a, b) / 0.35f);
        Vector3[] pts = new Vector3[n + 1];
        float[] free = new float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            pts[i] = Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t);
            free[i] = 4f * t * (1f - t) * 0.6f;               // посередині гойдається, кінці закріплені
        }
        Strand(pts, free);
    }

    /// Стебло (дві схрещені стрічки, щоб мало об'єм з будь-якого боку) і листки через крок.
    private static void Strand(Vector3[] pts, float[] free)
    {
        Part p = PartAt(pts[0]);
        Color stem = new Color(0.30f, 0.36f, 0.15f);
        for (int side = 0; side < 2; side++)
        {
            Vector3 across = (side == 0 ? Vector3.right : Vector3.forward) * 0.05f;
            int start = p.V.Count;
            for (int i = 0; i < pts.Length; i++)
            {
                Add(p, pts[i] - across, Vector3.Cross(across, Vector3.up).normalized, stem, free[i]);
                Add(p, pts[i] + across, Vector3.Cross(across, Vector3.up).normalized, stem, free[i]);
            }
            for (int i = 0; i < pts.Length - 1; i++)
            {
                int a = start + i * 2;
                p.T.Add(a); p.T.Add(a + 2); p.T.Add(a + 1);
                p.T.Add(a + 1); p.T.Add(a + 2); p.T.Add(a + 3);
            }
        }
        // Листки: ромбик 35 × 18 см, повернутий навмання, відтінок зеленого — свій у кожного.
        // По два на ланку (35 см): з тоншими пасмо здалеку читалось як нитка, а не як зелена ліана.
        for (int k = 2; k < pts.Length * 2; k++)
        {
            int i = k / 2;
            if (rnd.NextDouble() < 0.15) continue;            // місцями стебло голе
            float yaw = (float)rnd.NextDouble() * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(yaw), -0.35f, Mathf.Sin(yaw)).normalized;
            Vector3 side = Vector3.Cross(dir, Vector3.up).normalized * 0.09f;
            Vector3 normal = Vector3.Cross(side, dir).normalized;
            Vector3 b = pts[i];
            float g = (float)rnd.NextDouble();
            Color leaf = new Color(Mathf.Lerp(0.22f, 0.48f, g), Mathf.Lerp(0.50f, 0.78f, g), Mathf.Lerp(0.14f, 0.30f, g));
            int s = p.V.Count;
            Add(p, b, normal, leaf, free[i]);
            Add(p, b + dir * 0.16f + side, normal, leaf, free[i]);
            Add(p, b + dir * 0.35f, normal, leaf, free[i]);
            Add(p, b + dir * 0.16f - side, normal, leaf, free[i]);
            p.T.Add(s); p.T.Add(s + 1); p.T.Add(s + 2);
            p.T.Add(s); p.T.Add(s + 2); p.T.Add(s + 3);
        }
    }

    private static void Add(Part p, Vector3 v, Vector3 n, Color c, float free)
    {
        p.V.Add(v); p.N.Add(n);
        c.a = free;                                          // альфа — «вільність» для вітру в шейдері
        p.C.Add(c);
    }

    private static Part PartAt(Vector3 w)
    {
        Vector2Int key = new Vector2Int(Mathf.FloorToInt(w.x / Chunk), Mathf.FloorToInt(w.z / Chunk));
        if (!parts.TryGetValue(key, out Part p)) { p = new Part(); parts[key] = p; }
        return p;
    }
}
