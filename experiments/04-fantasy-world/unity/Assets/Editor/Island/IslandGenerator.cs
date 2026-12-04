using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Генератор острова: пункт меню «Fantasy → Острів → Згенерувати».
///
/// Будує сцену Assets/Scenes/Island.unity з нуля: Terrain, вода, небо й задній фон,
/// позначки зон, камера огляду. Структурні зміни робимо в коді й перегенеровуємо —
/// так світ завжди можна відтворити, а в git лежить код, а не важка сцена.
public static class IslandGenerator
{
    private const string ScenePath = "Assets/Scenes/Island.unity";

    [MenuItem("Fantasy/Острів/Згенерувати")]
    public static void Generate()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("Острів: вийди з Play — у Play-режимі сцену генерувати не можна.");
            return;
        }

        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            EditorUtility.DisplayProgressBar("Острів", "Нова сцена…", 0.05f);
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            IslandAssets.EnsureFolder(IslandAssets.Root);

            GameObject root = new GameObject("Острів");

            EditorUtility.DisplayProgressBar("Острів", "Рельєф і фарбування землі…", 0.15f);
            IslandTerrain.Build(root.transform);

            EditorUtility.DisplayProgressBar("Острів", "Вода…", 0.65f);
            IslandWater.Build(root.transform);

            EditorUtility.DisplayProgressBar("Острів", "Небо, туман, далекі острови, хмари…", 0.75f);
            IslandBackdrop.Build(root.transform);

            EditorUtility.DisplayProgressBar("Острів", "Позначки зон…", 0.9f);
            IslandMarkers.Build(root.transform);

            BuildCamera(root.transform);

            IslandAssets.MarkMaterialsDirty();   // властивості міняли вже після створення асетів — інакше не запишуться
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            WriteReport(clock.Elapsed.TotalSeconds);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    /// Камера огляду: з моря на півдні, дивиться на острів і вежу.
    private static void BuildCamera(Transform parent)
    {
        GameObject go = new GameObject("Камера огляду");
        go.tag = "MainCamera";
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(40f, 140f, -560f);
        go.transform.LookAt(new Vector3(0f, 30f, 60f));
        Camera cam = go.AddComponent<Camera>();
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 6000f;   // далекі острови до 3 км + хмари — щоб не обрізались
        cam.fieldOfView = 50f;
        go.AddComponent<AudioListener>();
    }

    /// Звіт у файл (консоль MCP обрізає довгі повідомлення): висоти ключових точок, туман, час.
    private static void WriteReport(double seconds)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Острів — звіт генерації " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        sb.AppendLine(string.Format("Час: {0:0.0} с", seconds));
        sb.AppendLine("Висоти (м над морем):");
        Point(sb, "старт гравця", IslandShape.Spawn);
        Point(sb, "вершина з вежею", IslandShape.TowerHill);
        Point(sb, "плато", IslandShape.Plateau);
        Point(sb, "атріум", IslandShape.Atrium);
        Point(sb, "центр озера (дно)", IslandShape.Lake);
        Point(sb, "джунглі", IslandShape.Jungle);
        Point(sb, "низ пандуса", IslandShape.RampFoot);
        Point(sb, "верх пандуса", IslandShape.RampTop);
        for (int i = 0; i < IslandShape.Canyon.Length; i++) Point(sb, "каньйон " + i, IslandShape.Canyon[i]);
        float d = RenderSettings.fogDensity;
        sb.AppendLine("Туман (частка «затягнутого»): 300 м — " + Fog(d, 300f) + ", 1 км — " + Fog(d, 1000f)
                      + ", 2 км — " + Fog(d, 2000f) + ", 3 км — " + Fog(d, 3000f));

        string path = IslandAssets.Root + "/report.txt";
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        Debug.Log("Острів згенеровано за " + seconds.ToString("0.0") + " с. Звіт — " + path);
    }

    private static void Point(StringBuilder sb, string name, Vector2 p)
    {
        sb.AppendLine(string.Format("  {0,-20} ({1,5:0}, {2,5:0}) → {3,6:0.0}", name, p.x, p.y, IslandShape.Height(p.x, p.y)));
    }

    private static string Fog(float density, float dist)
    {
        float k = density * dist;
        return ((1f - Mathf.Exp(-k * k)) * 100f).ToString("0") + " %";
    }
}

/// Спільне для всіх частин генератора: папка для похідних асетів, матеріали, меші.
/// Усе тут лягає в Assets/Generated (не в git — відновлюється генератором).
public static class IslandAssets
{
    public const string Root = "Assets/Generated/Island";

    public static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    /// Матеріал з будь-яким шейдером, збережений як асет (інакше він «вшивається» в сцену).
    public static Material Material(string name, string shader)
    {
        Shader sh = Shader.Find(shader);
        if (sh == null) Debug.LogError("Острів: нема шейдера " + shader);
        EnsureFolder(Root + "/Materials");
        string rel = Root + "/Materials/" + name + ".mat";
        AssetDatabase.DeleteAsset(rel);
        Material m = new Material(sh) { name = name };
        AssetDatabase.CreateAsset(m, rel);
        return m;
    }

    /// Непрозорий матеріал URP Lit.
    public static Material Opaque(string name, Color color, float smoothness)
    {
        Material m = Material(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        return m;
    }

    /// Напівпрозорий матеріал URP Lit (вода, скло). Прозорість — альфа кольору.
    public static Material Transparent(string name, Color color, float smoothness)
    {
        Material m = Opaque(name, color, smoothness);
        m.SetFloat("_Surface", 1f);                                   // 1 = Transparent
        m.SetFloat("_Blend", 0f);                                     // 0 = Alpha (звичайне змішування)
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);                                    // прозоре не пише глибину
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }

    /// Позначає всі матеріали генератора зміненими, щоб SaveAssets записав їх на диск.
    public static void MarkMaterialsDirty()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Root + "/Materials" }))
            EditorUtility.SetDirty(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)));
    }

    /// Однотонна текстура-заглушка (поки нема справжньої).
    public static Texture2D SolidTexture(string name, Color color)
    {
        EnsureFolder(Root + "/Textures");
        string rel = Root + "/Textures/" + name + ".asset";
        AssetDatabase.DeleteAsset(rel);
        Texture2D t = new Texture2D(4, 4);
        Color[] px = new Color[16];
        for (int i = 0; i < px.Length; i++) px[i] = color;
        t.SetPixels(px);
        t.Apply();
        AssetDatabase.CreateAsset(t, rel);
        return t;
    }

    /// Зберігає меш як асет і повертає збережену копію.
    public static Mesh SaveMesh(string name, Mesh mesh)
    {
        EnsureFolder(Root + "/Meshes");
        string rel = Root + "/Meshes/" + name + ".asset";
        AssetDatabase.DeleteAsset(rel);
        AssetDatabase.CreateAsset(mesh, rel);
        return mesh;
    }
}
