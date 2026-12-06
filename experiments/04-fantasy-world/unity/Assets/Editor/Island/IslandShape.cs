using UnityEngine;

/// Форма острова: «яка висота в точці (x, z)». Усе в метрах, рівень моря = 0.
///
/// Навіщо формула, а не намальована карта висот: так рельєф можна правити
/// числами (зсунути озеро, підняти пагорб) і перегенерувати за секунди,
/// а в git лежить код на кілька кілобайт, а не бінарний файл.
///
/// Карта острова — refs/gen/08_map. Північ (верх карти) = +z, схід = +x.
/// Розміри — ×1.5 від першого плану (рішення користувача 2026-12-04).
public static class IslandShape
{
    // ── загальні розміри ────────────────────────────────────────────────────
    public const float Half = 480f;          // ділянка Terrain 960 × 960 м
    public const float IslandRadius = 315f;  // острів ~630 м у поперечнику
    public const float MinY = -24f;          // найнижча точка (дно моря)
    public const float MaxY = 120f;          // найвища (запас над вершиною)

    // ── зони (координати з карти, перераховані в метри) ─────────────────────
    public static readonly Vector2 TowerHill = new Vector2(10f, 175f);   // пагорб з вежею
    public const float TowerHillTop = 82f;                               // рівна маківка під вежу
    public static readonly Vector2 Plateau = new Vector2(200f, 165f);    // брухтове плато
    public const float PlateauTop = 52f;
    public static readonly Vector2 Atrium = new Vector2(95f, 50f);       // руїна зі скляними куполами
    public const float AtriumTop = 22f;
    public static readonly Vector2 Lake = new Vector2(145f, -70f);       // озеро з хатками на палях
    public static readonly Vector2 LakeRadii = new Vector2(95f, 72f);    // півосі еліпса озера
    public const float LakeLevel = 9f;                                   // висота води в озері
    public static readonly Vector2 Jungle = new Vector2(-190f, 140f);    // джунглі з велетенським деревом
    public static readonly Vector2 Spawn = new Vector2(20f, -125f);      // звідки гравець починає

    // Каньйон — крива від підніжжя пагорба до моря на південному заході.
    // Дно нижче моря, тож у каньйон заходить морська вода: там теж можна плавати.
    public static readonly Vector2[] Canyon =
    {
        new Vector2(-40f, 110f), new Vector2(-90f, 40f), new Vector2(-120f, -40f),
        new Vector2(-150f, -120f), new Vector2(-190f, -200f), new Vector2(-250f, -290f),
    };
    public const float CanyonFloor = -4f;

    // Протока з озера до урвища на півдні (там буде водоспад у море).
    public static readonly Vector2[] Outlet =
    {
        new Vector2(130f, -135f), new Vector2(118f, -200f), new Vector2(105f, -330f),
    };

    // Пандус на плато: від атріуму вгору до селища.
    public static readonly Vector2 RampFoot = new Vector2(118f, 78f);
    public static readonly Vector2 RampTop = new Vector2(158f, 128f);

    // Бухта з пляжем — напрямок від центру (південний схід), щоб вийти в море.
    private const float BeachAngle = -40f;   // градуси, 0 = схід, проти годинникової
    private const float BeachSpread = 28f;

    private const float Seed = 37.7f;        // зсув шуму: інше число = інший візерунок берега

    /// Головна функція: висота землі в точці світу.
    public static float Height(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float angle = Mathf.Atan2(z, x) * Mathf.Rad2Deg;

        // 1. Берег. Радіус острова «гуляє» з кутом — інакше вийде ідеальне коло.
        float dx = r > 0.01f ? x / r : 1f, dz = r > 0.01f ? z / r : 0f;
        float coastR = IslandRadius * (1f + 0.12f * Fbm(dx * 1.7f + Seed, dz * 1.7f + Seed, 3)
                                          + 0.04f * Fbm(dx * 5f + Seed, dz * 5f, 2));
        coastR *= Mathf.Lerp(1f, 0.92f, Mathf.Abs(dz));    // острів трохи ширший зі сходу на захід
        float s = r / coastR;                              // 1.0 = лінія берега

        // Бухта: на південному сході берег пологий (пляж), скрізь інде — урвища.
        float beach = 1f - Smooth(Mathf.Abs(Mathf.DeltaAngle(angle, BeachAngle)) / BeachSpread);
        float cliffWidth = Mathf.Lerp(0.06f, 0.22f, beach);
        float land01 = 1f - Smooth((s - 0.97f) / cliffWidth);  // 1 = суша, 0 = море

        // 2. Суша: луки ~14 м з легкими пагорбами, на північ земля піднімається.
        float land = 14f + 4f * Fbm(x / 120f, z / 120f, 3) + 10f * Smooth((z + 50f) / 250f);
        // На пляжі суша сходить майже до води.
        land = Mathf.Lerp(land, 1.2f, beach * Smooth((s - 0.72f) / 0.25f));
        // Горбики й насипи на луках: де дрібний шум «вистрибує» над порогом — округлий горб 0.5–2 м.
        // Великий шум вирішує, де луки горбисті, а де рівні: так горби купчаться, а не вкривають усе рівномірно.
        land += Hillocks(x, z) * (1f - beach);

        // 3. Зони.
        land = AddCanyonRims(land, x, z);
        land = AddTowerHill(land, x, z);
        land = AddJungle(land, x, z);
        land = AddAtrium(land, x, z);
        land = AddPlateau(land, x, z);
        land = CarveLake(land, x, z);
        land = CarveChannel(land, x, z, Outlet, 4f, 6f, LakeLevel - 1.4f);

        // 4. Морське дно: біля берега мілина, далі глибше.
        float seabed = Mathf.Lerp(-2.5f, -16f, Smooth((s - 0.98f) / 0.35f)) + 1.5f * Fbm(x / 40f, z / 40f, 2);

        float h = Mathf.Lerp(seabed, land, land01);

        // 5. Каньйон ріже і сушу, і берег — тому після змішування з морем.
        h = CarveCanyon(h, x, z);

        return Mathf.Clamp(h, MinY + 0.5f, MaxY - 0.5f);
    }

    // ── зони окремо ─────────────────────────────────────────────────────────

    private static float Hillocks(float x, float z)
    {
        float n = Mathf.PerlinNoise(x / 13f + 71.3f, z / 13f + 12.9f);      // дрібні «пухирі» ~10–15 м
        float bump = Mathf.Max(0f, n - 0.6f) / 0.4f;                         // лише верхівки шуму → окремі горби
        float where = Smooth((Mathf.PerlinNoise(x / 90f + 3.1f, z / 90f + 8.4f) - 0.35f) / 0.3f);   // горбисті ділянки
        return 2.2f * bump * bump * (3f - 2f * bump) * where;                // плавний профіль горба (smoothstep)
    }

    private static float AddTowerHill(float h, float x, float z)
    {
        float d = Vector2.Distance(new Vector2(x, z), TowerHill);
        // «Дзвін»: косинус від 1 у центрі до 0 на радіусі 150 м. Схил ≤ ~35° — по ньому можна йти.
        float bell = d < 150f ? 0.5f + 0.5f * Mathf.Cos(Mathf.PI * d / 150f) : 0f;
        float hill = h + 64f * bell + 3f * bell * Fbm(x / 30f, z / 30f, 2);
        // Маківку зрізаємо рівно — на ній стоятиме вежа.
        return d < 150f ? Mathf.Min(Mathf.Max(h, hill), TowerHillTop) : h;
    }

    /// Вал уздовж каньйону: земля обабіч піднімається на ~22 м і плавно спадає за 30–110 м від осі.
    /// Без нього каньйон був глибиною 15–20 м — «рів», а не ущелина з водоспадами, як на key art.
    private static float AddCanyonRims(float h, float x, float z)
    {
        float d = DistToPolyline(new Vector2(x, z), Canyon);
        float rim = 1f - Smooth((d - 30f) / 80f);
        return h + 22f * rim * (0.85f + 0.3f * Fbm(x / 70f + 11f, z / 70f, 2));
    }

    private static float AddJungle(float h, float x, float z)
    {
        // Кілька горбів під джунглями + дрібна «нерівність» лісу.
        h += Bump(x, z, new Vector2(-190f, 170f), 110f, 22f);
        h += Bump(x, z, new Vector2(-245f, 60f), 80f, 14f);
        h += Bump(x, z, new Vector2(-125f, 235f), 70f, 12f);
        float inJungle = 1f - Smooth((Vector2.Distance(new Vector2(x, z), Jungle) - 150f) / 60f);
        return h + 5f * inJungle * Fbm(x / 25f + 9f, z / 25f, 2);
    }

    private static float AddAtrium(float h, float x, float z)
    {
        float d = Vector2.Distance(new Vector2(x, z), Atrium);
        // Пологий горб, а зверху рівний майданчик під руїну.
        float mound = h + Bump(x, z, Atrium, 75f, 9f);
        float flat = 1f - Smooth((d - 32f) / 14f);
        return Mathf.Lerp(mound, AtriumTop, flat);
    }

    private static float AddPlateau(float h, float x, float z)
    {
        Vector2 p = new Vector2(x, z);
        float d = Vector2.Distance(p, Plateau);
        // Столова гора (mesa): рівний верх, круті боки. Радіус «гуляє», щоб край був нерівний.
        float edge = 95f * (1f + 0.1f * Fbm(x / 50f + 3f, z / 50f, 2));
        float top = PlateauTop + 1.5f * Fbm(x / 20f, z / 20f, 2);
        float mesa = 1f - Smooth((d - edge) / 16f);
        h = Mathf.Max(h, Mathf.Lerp(h, top, mesa));

        // Пандус — дорога на плато: уздовж відрізка висота міняється рівно, від підніжжя до верху.
        float t;
        float dr = DistToSegment(p, RampFoot, RampTop, out t);
        float rampH = Mathf.Lerp(AtriumTop - 2f, PlateauTop, t);
        float onRamp = 1f - Smooth((dr - 6f) / 8f);
        // Біля самого підніжжя пандус плавно «виростає» із землі, а не починається сходинкою.
        return Mathf.Lerp(h, rampH, onRamp * Smooth(t * 6f));
    }

    /// Еліптична «відстань» до центру озера: 1 = лінія води.
    public static float LakeQ(float x, float z)
    {
        float ex = (x - Lake.x) / LakeRadii.x, ez = (z - Lake.y) / LakeRadii.y;
        float q = Mathf.Sqrt(ex * ex + ez * ez);
        return q * (1f + 0.08f * Fbm(x / 35f + 5f, z / 35f + 5f, 2));
    }

    private static float CarveLake(float h, float x, float z)
    {
        float q = LakeQ(x, z);
        // Навколо озера — неглибока чаша з берегом на ~1.5 м над водою.
        float shore = LakeLevel + 1.5f;
        h = Mathf.Lerp(shore, h, Smooth((q - 1f) / 0.45f));
        // Дно: біля берега мілко (видно пісок крізь воду), у центрі ~5.5 м глибини.
        float bed = LakeLevel - 0.6f - 5f * (1f - Mathf.Min(1f, q * q));
        return q < 1.05f ? Mathf.Min(h, Mathf.Lerp(bed, h, Smooth((q - 0.95f) / 0.1f))) : h;
    }

    private static float CarveChannel(float h, float x, float z, Vector2[] line, float half, float bank, float floor)
    {
        float d = DistToPolyline(new Vector2(x, z), line);
        float k = Smooth((d - half) / bank);
        return Mathf.Min(h, Mathf.Lerp(floor, h, k));
    }

    private static float CarveCanyon(float h, float x, float z)
    {
        float d = DistToPolyline(new Vector2(x, z), Canyon);
        // Ширина дна «гуляє» 12–20 м; стінки круті (~60°) — це скелі, а не схил.
        float half = 16f + 4f * Fbm(x / 60f, z / 60f + 7f, 2);
        float k = Smooth((d - half) / 24f);
        float carved = Mathf.Lerp(CanyonFloor + 1.5f * Fbm(x / 15f, z / 15f, 2), h, Mathf.Pow(k, 0.7f));
        return Mathf.Min(h, carved);
    }

    // ── допоміжне ───────────────────────────────────────────────────────────

    /// Плавний перехід 0→1 на відрізку t ∈ [0, 1] (smoothstep). Поза ним — 0 або 1.
    public static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    /// Горб-«дзвін» висотою height і радіусом radius.
    private static float Bump(float x, float z, Vector2 c, float radius, float height)
    {
        float d = Vector2.Distance(new Vector2(x, z), c);
        return d < radius ? height * (0.5f + 0.5f * Mathf.Cos(Mathf.PI * d / radius)) : 0f;
    }

    /// Фрактальний шум (fBm — кілька шарів шуму Перліна різного масштабу). Повертає приблизно −1…1.
    public static float Fbm(float x, float z, int octaves)
    {
        float sum = 0f, amp = 1f, norm = 0f, f = 1f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * (Mathf.PerlinNoise(x * f + 101.3f + i * 17.1f, z * f + 57.9f + i * 31.7f) * 2f - 1f);
            norm += amp;
            amp *= 0.5f;
            f *= 2.03f;
        }
        return sum / norm;
    }

    public static float DistToSegment(Vector2 p, Vector2 a, Vector2 b, out float t)
    {
        Vector2 ab = b - a;
        t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }

    public static float DistToPolyline(Vector2 p, Vector2[] line)
    {
        float best = float.MaxValue, t;
        for (int i = 0; i < line.Length - 1; i++)
            best = Mathf.Min(best, DistToSegment(p, line[i], line[i + 1], out t));
        return best;
    }
}
