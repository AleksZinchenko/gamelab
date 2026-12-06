using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Живність: готує меші й матеріали і ставить у сцену «Живність» зі скриптом Wildlife (рух — уже в грі).
///  - метелики — меш кодом: тільце й чотири крильця, забарвлення у вершинах (кілька варіантів);
///  - птах і риба — моделі Meshy (Assets/Art/Critters/<назва>/), розвернуті так, щоб ніс дивився на +z,
///    а крила лежали вздовж x (так їх розуміє шейдер Fantasy/Critter).
public static class IslandLife
{
    private const string Dir = "Assets/Art/Critters/";

    // Забарвлення метеликів: (середина крила, край крила).
    private static readonly Color[,] Wings =
    {
        { new Color(1.00f, 0.55f, 0.10f), new Color(0.25f, 0.10f, 0.05f) },   // помаранчевий з темним краєм
        { new Color(0.30f, 0.60f, 1.00f), new Color(0.10f, 0.15f, 0.45f) },   // блакитний
        { new Color(1.00f, 0.92f, 0.35f), new Color(0.95f, 0.70f, 0.15f) },   // лимонниця
        { new Color(0.98f, 0.97f, 0.94f), new Color(0.55f, 0.55f, 0.60f) },   // біланка
        { new Color(0.95f, 0.45f, 0.70f), new Color(0.45f, 0.15f, 0.40f) },   // рожевий
    };

    public static void Build(Transform parent)
    {
        GameObject go = new GameObject("Живність");
        go.transform.SetParent(parent, false);
        Wildlife w = go.AddComponent<Wildlife>();

        List<Mesh> bm = new List<Mesh>();
        for (int i = 0; i < Wings.GetLength(0); i++) bm.Add(IslandAssets.SaveMesh("butterfly-" + i, Butterfly(Wings[i, 0], Wings[i, 1])));
        w.ButterflyMeshes = bm.ToArray();
        w.ButterflyMaterial = Critter("Butterfly", null, true, 0.01f, 0.9f, 0.55f, 14f, 0f, 0f, 1f);

        // Птах: розмах крил ~1.3 м. Модель міряємо за шириною (крила), а не за висотою.
        if (CritterModel("bird", 1.3f, out Mesh bird, out Texture2D birdTex))
        {
            w.BirdMesh = bird;
            w.BirdMaterial = Critter("Bird", birdTex, false, 0.12f, 0.55f, 0.05f, 6f, 1f, 0f, 1f);
        }
        // Риба: ~40 см завдовжки, вигинається хвостом.
        if (CritterModel("fish", 0.4f, out Mesh fish, out Texture2D fishTex))
        {
            w.FishMesh = fish;
            w.FishMaterial = Critter("Fish", fishTex, false, 10f, 0f, 0f, 0f, 0f, 0.05f, 0.4f);
        }
    }

    private static Material Critter(string name, Texture2D tex, bool vertexColor, float body, float flap, float bias,
                                    float flapSpeed, float glide, float wiggle, float length)
    {
        Material m = IslandAssets.Material(name, "Fantasy/Critter");
        if (tex != null) m.SetTexture("_BaseMap", tex);   // нема текстури — шейдер бере білу
        m.SetFloat("_UseVertexColor", vertexColor ? 1f : 0f);
        m.SetFloat("_Body", body);
        m.SetFloat("_FlapAmp", flap);
        m.SetFloat("_FlapBias", bias);
        m.SetFloat("_FlapSpeed", flapSpeed);
        m.SetFloat("_Glide", glide);
        m.SetFloat("_WiggleAmp", wiggle);
        m.SetFloat("_Length", length);
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    /// Модель Meshy → розміром size по найдовшій горизонтальній осі, ніс на +z, крила/плавці вздовж x.
    /// Найдовша вісь моделі — у птаха розмах (має стати x), у риби довжина (має стати z).
    private static bool CritterModel(string name, float size, out Mesh mesh, out Texture2D tex)
    {
        if (!IslandTrees.Model(Dir, name, 1f, false, out mesh, out tex)) return false;
        Vector3[] v = mesh.vertices, n = mesh.normals;
        Bounds b = mesh.bounds;
        bool longX = b.size.x >= b.size.z;
        // Птахові потрібна найдовша вісь уздовж x, рибі — уздовж z. Якщо не так — повертаємо на 90°.
        bool turn = name == "bird" ? !longX : longX;
        float k = size / Mathf.Max(b.size.x, b.size.z);
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 p = v[i] * k, q = n[i];
            if (turn) { p = new Vector3(-p.z, p.y, p.x); q = new Vector3(-q.z, q.y, q.x); }
            v[i] = p; n[i] = q;
        }
        mesh.vertices = v; mesh.normals = n;
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return true;
    }

    /// Метелик: тільце вздовж z і два крила (переднє більше, заднє менше) з кожного боку, пласко в площині xz.
    /// Колір: біля тільця — middle, до краю — edge. Шейдер махає всім, що далі 1 см від осі.
    private static Mesh Butterfly(Color middle, Color edge)
    {
        List<Vector3> v = new List<Vector3>();
        List<Color> c = new List<Color>();
        List<int> t = new List<int>();
        Color dark = new Color(0.12f, 0.10f, 0.08f);
        // Тільце — тонкий ромб 2 × 5 см.
        int s0 = v.Count;
        v.Add(new Vector3(0f, 0f, 0.025f)); v.Add(new Vector3(0.006f, 0f, 0f)); v.Add(new Vector3(0f, 0f, -0.03f)); v.Add(new Vector3(-0.006f, 0f, 0f));
        for (int i = 0; i < 4; i++) c.Add(dark);
        t.Add(s0); t.Add(s0 + 1); t.Add(s0 + 2); t.Add(s0); t.Add(s0 + 2); t.Add(s0 + 3);

        foreach (float side in new[] { 1f, -1f })
        {
            Lobe(v, c, t, side, new Vector2(0.032f, 0.014f), 0.034f, 0.026f, middle, edge);    // переднє крило
            Lobe(v, c, t, side, new Vector2(0.024f, -0.014f), 0.024f, 0.02f, middle, edge);    // заднє крило
        }
        Mesh m = new Mesh { name = "Butterfly" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
        Vector3[] n = new Vector3[v.Count];
        for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
        m.normals = n;
        m.uv = new Vector2[v.Count];
        m.RecalculateBounds();
        return m;
    }

    /// Крильце — «віяло» з 12 точок навколо центру (овал), центр біля тільця, щоб махалось від кореня.
    private static void Lobe(List<Vector3> v, List<Color> c, List<int> t, float side, Vector2 centre, float rx, float rz, Color middle, Color edge)
    {
        int root = v.Count;
        v.Add(new Vector3(side * 0.012f, 0f, centre.y * 0.3f)); c.Add(middle);
        const int n = 12;
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f;
            v.Add(new Vector3(side * (centre.x + Mathf.Cos(a) * rx), 0f, centre.y + Mathf.Sin(a) * rz));
            c.Add(Color.Lerp(middle, edge, 0.75f));
        }
        for (int i = 0; i < n; i++)
        {
            t.Add(root); t.Add(root + 1 + i); t.Add(root + 1 + (i + 1) % n);
        }
    }
}
