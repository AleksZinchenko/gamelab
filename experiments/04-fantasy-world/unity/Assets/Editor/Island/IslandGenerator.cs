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
        laps.Clear();
        lastLap = 0;
        try
        {
            EditorUtility.DisplayProgressBar("Острів", "Нова сцена…", 0.05f);
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            IslandAssets.EnsureFolder(IslandAssets.Root);

            GameObject root = new GameObject("Острів");

            EditorUtility.DisplayProgressBar("Острів", "Рельєф і фарбування землі…", 0.15f);
            Terrain terrain = IslandTerrain.Build(root.transform);
            Lap("рельєф і фарбування", clock);

            // Трава й дерева — поза «пакетом» нижче: їм треба одразу готові префаби (Terrain бере меші з них).
            EditorUtility.DisplayProgressBar("Острів", "Трава й квіти…", 0.5f);
            IslandGrass.Build(terrain);
            Lap("трава", clock);

            EditorUtility.DisplayProgressBar("Острів", "Дерева й кущі…", 0.55f);
            IslandTrees.PrepareModels();   // нові моделі Meshy — налаштувати імпорт до «пакета» (там переімпорт не працює)
            IslandTrees.Build(terrain);
            Lap("дерева", clock);

            // Героїня — теж поза пакетом: аніматор і матеріал мають бути готовими одразу.
            EditorUtility.DisplayProgressBar("Острів", "Героїня…", 0.6f);
            IslandHero.Build(root.transform, terrain);
            Lap("героїня", clock);

            // Далі десятки дрібних асетів (меші хмар, островів, водоспадів, матеріали). Без «пакета»
            // Unity імпортує кожен одразу по запису (~0.3 с штука) — це давало 13 с лише на небо і фон.
            // StartAssetEditing відкладає імпорт до StopAssetEditing — тоді все імпортується разом.
            // Рельєф — поза пакетом: йому треба одразу перечитати щойно збережений асет TerrainData.
            AssetDatabase.StartAssetEditing();
            try
            {
                EditorUtility.DisplayProgressBar("Острів", "Вода…", 0.65f);
                IslandWater.Build(root.transform);
                IslandWaterfalls.Build(root.transform);   // після води: бере з неї край протоки
                Lap("вода і водоспади", clock);

                IslandVines.Build(root.transform, terrain);   // після дерев: ліани чіпляються до дерев джунглів
                Lap("ліани", clock);

                EditorUtility.DisplayProgressBar("Острів", "Каміння, колоди, живність…", 0.7f);
                IslandProps.Build(root.transform, terrain);
                IslandLife.Build(root.transform);
                Lap("каміння і живність", clock);

                EditorUtility.DisplayProgressBar("Острів", "Небо, туман, далекі острови, хмари…", 0.75f);
                IslandBackdrop.Build(root.transform);
                Lap("небо і фон", clock);

                EditorUtility.DisplayProgressBar("Острів", "Позначки зон…", 0.9f);
                IslandMarkers.Build(root.transform);

                BuildCamera(root.transform);
                Lap("позначки і камера", clock);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();   // тут Unity імпортує все відкладене
            }
            Lap("імпорт асетів", clock);

            IslandAssets.MarkMaterialsDirty();   // властивості міняли вже після створення асетів — інакше не запишуться
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Lap("збереження", clock);
            WriteReport(clock.Elapsed.TotalSeconds);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // Час етапів для звіту: генерація має вкладатись у ~25 с, інакше MCP-виклик обривається
    // за таймаутом (~30 с) і клієнт запускає генерацію вдруге. Так видно, який етап гальмує.
    private static readonly StringBuilder laps = new StringBuilder();
    private static double lastLap;

    private static void Lap(string stage, System.Diagnostics.Stopwatch clock)
    {
        double now = clock.Elapsed.TotalSeconds;
        laps.AppendLine(string.Format("  {0,-22} {1,5:0.0} с", stage, now - lastLap));
        lastLap = now;
    }

    /// Камера огляду: з моря на півдні, дивиться на острів і вежу.
    /// Вимкнена: у грі головна — «Камера героя». Цю вмикаємо руками, щоб глянути на острів здалеку.
    private static void BuildCamera(Transform parent)
    {
        GameObject go = new GameObject("Камера огляду");
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(40f, 140f, -560f);
        go.transform.LookAt(new Vector3(0f, 30f, 60f));
        Camera cam = go.AddComponent<Camera>();
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 6000f;   // далекі острови до 3 км + хмари — щоб не обрізались
        cam.fieldOfView = 50f;
    }

    /// Звіт у файл (консоль MCP обрізає довгі повідомлення): висоти ключових точок, туман, час.
    private static void WriteReport(double seconds)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Острів — звіт генерації " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        sb.AppendLine(string.Format("Час: {0:0.0} с", seconds));
        sb.Append(laps);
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

    /// Матеріал для частинок і плям (бризки, піна): URP Particles/Unlit, прозорий, з м'якою текстурою.
    public static Material ParticleMaterial(string name, Texture2D tex)
    {
        Material m = Material(name, "Universal Render Pipeline/Particles/Unlit");
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent + 20;   // поверх води й водоспаду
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
