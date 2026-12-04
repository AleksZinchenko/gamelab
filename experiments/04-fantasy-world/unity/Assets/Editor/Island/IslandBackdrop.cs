using UnityEngine;
using UnityEngine.Rendering;

/// Задній фон: небо, сонце, повітря (туман), далекі острови й гори, хмари.
///
/// Як це працює в стилізованих іграх (BotW, Genshin): світ не закінчується краєм острова,
/// за ним — шари, що йдуть углиб:
///   острів → море до горизонту → далекі острови (1.5–3 км) → хмари → небо.
/// Глибину дає «повітряна перспектива»: що далі, то блідіше й синіше. Її робить туман
/// у кольорі неба біля горизонту — тоді далекі гори «тонуть» у небі без видимого краю.
public static class IslandBackdrop
{
    // Колір повітря = колір неба біля горизонту (інакше видно межу, де туман стикається з небом).
    private static readonly Color Haze = new Color(0.80f, 0.88f, 0.96f);
    private const float FogDensity = 0.00045f;   // туман ExponentialSquared: 500 м — 5 %, 2 км — 55 %, 3 км — 84 %

    /// Далекі острови: кут (0 = схід, 90 = північ), відстань, радіус основи, висота — у метрах.
    private static readonly Vector4[] FarIslands =
    {
        new Vector4(100f, 1800f, 420f, 260f),   // гора на півночі, за вежею (як на key art)
        new Vector4(130f, 2700f, 650f, 380f),   // найдальша, найвища — на північному заході
        new Vector4(62f, 2300f, 380f, 180f),
        new Vector4(18f, 1500f, 200f, 70f),
        new Vector4(-32f, 2100f, 320f, 120f),
        new Vector4(-105f, 1750f, 260f, 90f),
        new Vector4(-160f, 2400f, 520f, 220f),
        new Vector4(172f, 1450f, 180f, 60f),
    };

    public static void Build(Transform parent)
    {
        Light sun = BuildSun(parent);
        BuildSky(-sun.transform.forward);   // небу потрібен напрямок НА сонце, щоб намалювати диск там, звідки світло

        GameObject far = new GameObject("Далекі острови");
        far.transform.SetParent(parent, false);
        Material farMat = IslandAssets.Opaque("Far-Islands", new Color(0.33f, 0.52f, 0.36f), 0f);
        for (int i = 0; i < FarIslands.Length; i++)
        {
            Vector4 f = FarIslands[i];
            float a = f.x * Mathf.Deg2Rad;
            Mesh mesh = IslandAssets.SaveMesh("far-island-" + i, MoundMesh(f.z, f.w, i * 13.7f));
            GameObject go = new GameObject("Острів " + (i + 1));
            go.transform.SetParent(far.transform, false);
            go.transform.position = new Vector3(Mathf.Cos(a) * f.y, 0f, Mathf.Sin(a) * f.y);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = farMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;   // тіні на 2 км ніхто не побачить, а коштують
        }

        BuildClouds(parent);
    }

    // ── небо і світло ───────────────────────────────────────────────────────

    private static void BuildSky(Vector3 towardSun)
    {
        // Своє небо-градієнт (Assets/Art/Shaders/SkyGradient.shader). Вбудоване «процедурне»
        // давало біля горизонту жовто-зелену смугу, якої в мальованому стилі нема.
        Material sky = IslandAssets.Material("Sky", "Fantasy/SkyGradient");
        sky.SetColor("_Zenith", new Color(0.20f, 0.42f, 0.92f));    // насичена блакить, як на key art
        sky.SetColor("_Horizon", Haze);                              // горизонт = туман: гори тонуть без краю
        sky.SetColor("_Ground", Haze);                               // під горизонтом (за краєм моря) — теж
        sky.SetFloat("_Falloff", 0.45f);
        sky.SetVector("_SunDir", towardSun);
        RenderSettings.skybox = sky;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;   // густішає плавно: близьке чітке, дальнє тоне
        RenderSettings.fogColor = Haze;
        RenderSettings.fogDensity = FogDensity;

        // Розсіяне світло з трьох боків: небо зверху, горизонт збоку, земля знизу.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.74f, 0.92f);
        RenderSettings.ambientEquatorColor = new Color(0.72f, 0.78f, 0.76f);
        RenderSettings.ambientGroundColor = new Color(0.38f, 0.40f, 0.30f);
    }

    private static Light BuildSun(Transform parent)
    {
        GameObject go = new GameObject("Сонце");
        go.transform.SetParent(parent, false);
        // Тепле надвечірнє сонце з південного заходу, ~42° над горизонтом.
        go.transform.rotation = Quaternion.Euler(42f, 35f, 0f);
        Light sun = go.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.93f, 0.80f);
        sun.intensity = 1.15f;   // 1.35 пересвічувало траву в жовте
        sun.shadows = LightShadows.Soft;
        RenderSettings.sun = sun;
        return sun;
    }

    // ── далекі острови ──────────────────────────────────────────────────────

    /// Горб-острів: сітка, висота спадає від центру до краю, з шумом; край занурений у море.
    private static Mesh MoundMesh(float radius, float height, float seed)
    {
        const int n = 72;
        Vector3[] v = new Vector3[(n + 1) * (n + 1)];
        for (int zi = 0; zi <= n; zi++)
            for (int xi = 0; xi <= n; xi++)
            {
                float x = (xi / (float)n * 2f - 1f) * radius;
                float z = (zi / (float)n * 2f - 1f) * radius;
                float r = Mathf.Sqrt(x * x + z * z) / radius;
                float shape = Mathf.Pow(Mathf.Clamp01(1f - r), 1.4f);
                float noise = 0.7f + 0.6f * Mathf.PerlinNoise(x / radius * 2.5f + seed, z / radius * 2.5f + seed);
                // Гребені: 1 − |2·шум − 1| дає гострі «хребти» там, де шум проходить через середину.
                float ridge = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(x / radius * 4f + seed * 2f, z / radius * 4f) - 1f);
                float y = r < 1f ? height * shape * noise * (0.55f + 0.6f * ridge) : -30f;
                v[zi * (n + 1) + xi] = new Vector3(x, y - 8f, z);   // −8: підніжжя під водою, без «щілини»
            }

        int[] t = new int[n * n * 6];
        int k = 0;
        for (int zi = 0; zi < n; zi++)
            for (int xi = 0; xi < n; xi++)
            {
                int i = zi * (n + 1) + xi;
                t[k++] = i; t[k++] = i + n + 1; t[k++] = i + 1;
                t[k++] = i + 1; t[k++] = i + n + 1; t[k++] = i + n + 2;
            }

        Mesh m = new Mesh { name = "FarIsland", vertices = v, triangles = t };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // ── хмари ───────────────────────────────────────────────────────────────

    /// Пухкі «мультяшні» хмари з кількох сплюснутих куль, зліплених в один меш.
    /// Висять кільцем 900–2600 м від острова — так вони і над головою, і біля горизонту.
    private static void BuildClouds(Transform parent)
    {
        GameObject root = new GameObject("Хмари");
        root.transform.SetParent(parent, false);

        Material mat = IslandAssets.Opaque("Clouds", Color.white, 0f);
        mat.EnableKeyword("_EMISSION");                                  // власне світіння —
        mat.SetColor("_EmissionColor", new Color(0.42f, 0.46f, 0.55f)); // щоб тіньовий бік був блакитним, а не сірим

        Mesh sphere = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
        System.Random rnd = new System.Random(2026);

        const int count = 26;
        for (int c = 0; c < count; c++)
        {
            // Кожна хмара — 6–11 куль: велика в центрі, менші по боках, низ пласкіший.
            int puffs = 6 + rnd.Next(6);
            CombineInstance[] parts = new CombineInstance[puffs];
            float width = 90f + (float)rnd.NextDouble() * 160f;
            for (int p = 0; p < puffs; p++)
            {
                float u = (p / (float)(puffs - 1)) * 2f - 1f;                      // −1…1 уздовж хмари
                float size = width * (0.55f - 0.25f * Mathf.Abs(u)) * (0.8f + 0.4f * (float)rnd.NextDouble());
                Vector3 pos = new Vector3(u * width * 0.55f, size * 0.25f * (1f - Mathf.Abs(u)),
                                          ((float)rnd.NextDouble() - 0.5f) * width * 0.3f);
                parts[p].mesh = sphere;
                parts[p].transform = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(size, size * 0.62f, size));
            }
            Mesh mesh = new Mesh { name = "Cloud" };
            mesh.CombineMeshes(parts, true, true);
            mesh = IslandAssets.SaveMesh("cloud-" + c, mesh);

            float angle = (float)rnd.NextDouble() * Mathf.PI * 2f;
            float dist = 900f + (float)rnd.NextDouble() * 1700f;
            float alt = 260f + (float)rnd.NextDouble() * 260f;
            GameObject go = new GameObject("Хмара " + (c + 1));
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(Mathf.Cos(angle) * dist, alt, Mathf.Sin(angle) * dist);
            go.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
