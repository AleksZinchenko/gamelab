using System.Collections.Generic;
using UnityEngine;

/// Живність острова: метелики над травою біля героїні, зграї птахів у небі, риби в озері.
///
/// Усе тут — «дешевий» рух за формулами, без фізики й без штучного інтелекту: метелик кружляє довкола
/// своєї точки, зграя летить по колу, риба плаває навколо свого місця. Махи крил і вигин риби
/// робить шейдер Fantasy/Critter, тож кожну істоту код лише переставляє й повертає.
/// Метелики «живуть» тільки поруч із героїнею: ті, що відстали, з'являються знову попереду —
/// так 30 метеликів здаються цілим полем (той самий прийом у великих відкритих іграх).
public class Wildlife : MonoBehaviour
{
    [Header("Метелики")]
    public Mesh[] ButterflyMeshes;          // кілька забарвлень
    public Material ButterflyMaterial;
    public int ButterflyCount = 30;

    [Header("Птахи")]
    public Mesh BirdMesh;
    public Material BirdMaterial;
    public int Flocks = 5;

    [Header("Риби")]
    public Mesh FishMesh;
    public Material FishMaterial;
    public int FishCount = 26;

    private class Critter
    {
        public Transform T;
        public Vector3 Anchor;              // метелик — точка, довкола якої кружляє; риба — центр її кола
        public float Phase, Speed, Radius, Depth, Dir;
        public Vector3 Last;
    }

    private class Flock
    {
        public Vector3 Center, Target;      // центр кола і куди він поволі зсувається
        public float Radius, Height, Speed, Dir, Angle, Retarget, Y;
        public readonly List<Critter> Birds = new List<Critter>();
    }

    private readonly List<Critter> butterflies = new List<Critter>(), fish = new List<Critter>();
    private readonly List<Flock> flocks = new List<Flock>();
    private Transform hero;
    private Terrain terrain;
    private WaterSurface lake;

    private void Start()
    {
        terrain = Terrain.activeTerrain;
        HeroController h = FindFirstObjectByType<HeroController>();
        hero = h != null ? h.transform : Camera.main.transform;
        foreach (WaterSurface w in WaterSurface.All) if (w.Radii.x > 0f) lake = w;

        if (ButterflyMeshes != null && ButterflyMeshes.Length > 0 && ButterflyMaterial != null)
            for (int i = 0; i < ButterflyCount; i++)
            {
                Critter c = Spawn("Метелик", ButterflyMeshes[i % ButterflyMeshes.Length], ButterflyMaterial);
                PlaceButterfly(c, Random.Range(3f, 30f));
                butterflies.Add(c);
            }

        if (BirdMesh != null && BirdMaterial != null)
            for (int f = 0; f < Flocks; f++)
            {
                Flock fl = new Flock
                {
                    Radius = Random.Range(40f, 150f), Height = Random.Range(35f, 80f), Speed = Random.Range(9f, 13f),
                    Dir = Random.value < 0.5f ? -1f : 1f, Angle = Random.value * Mathf.PI * 2f,
                };
                fl.Center = fl.Target = RandomIslandPoint();
                int n = Random.Range(4, 8);
                for (int i = 0; i < n; i++)
                {
                    Critter b = Spawn("Птах", BirdMesh, BirdMaterial);
                    // Місце в зграї: ключем назад-убік від ведучого + трохи навмання.
                    b.Anchor = new Vector3((i % 2 == 0 ? 1f : -1f) * (i + 1) / 2 * 2.5f + Random.Range(-1f, 1f),
                                           Random.Range(-1.5f, 1.5f), -(i + 1) / 2 * 3f + Random.Range(-1f, 1f));
                    b.Phase = Random.value * 10f;
                    b.T.localScale = Vector3.one * Random.Range(0.85f, 1.15f);
                    fl.Birds.Add(b);
                }
                flocks.Add(fl);
            }

        if (FishMesh != null && FishMaterial != null && lake != null)
            for (int i = 0; i < FishCount; i++)
            {
                Critter c = Spawn("Риба", FishMesh, FishMaterial);
                c.Phase = Random.value * Mathf.PI * 2f;
                c.Speed = Random.Range(0.6f, 1.3f);
                c.Dir = Random.value < 0.5f ? -1f : 1f;
                c.T.localScale = Vector3.one * Random.Range(0.7f, 1.3f);
                PlaceFish(c);
                fish.Add(c);
            }
    }

    private Critter Spawn(string name, Mesh mesh, Material mat)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // дрібні й рухливі — тіні не варті ціни
        return new Critter { T = go.transform, Phase = Random.value * 10f };
    }

    private void Update()
    {
        float t = Time.time, dt = Time.deltaTime;

        // Метелики: петляють довкола своєї точки, то вище, то нижче, різко міняючи напрям («пурхають»).
        foreach (Critter c in butterflies)
        {
            if ((c.Anchor - hero.position).sqrMagnitude > 38f * 38f) PlaceButterfly(c, Random.Range(15f, 32f));
            float p = c.Phase;
            Vector3 target = c.Anchor + new Vector3(Mathf.Sin(t * 0.7f + p) * 2.2f + Mathf.Sin(t * 2.3f + p * 2f) * 0.5f,
                                                    0.9f + 0.5f * Mathf.Sin(t * 1.3f + p) + 0.2f * Mathf.Sin(t * 5.1f + p),
                                                    Mathf.Cos(t * 0.55f + p * 1.3f) * 2.2f + Mathf.Cos(t * 2.9f + p) * 0.5f);
            target.y += Ground(target);
            c.T.position = target;
            Face(c, target, 0.1f);
        }

        // Птахи: зграя летить по колу, центр кола поволі пливе по острову; у повороті птах нахиляється (крен).
        foreach (Flock f in flocks)
        {
            f.Retarget -= dt;
            if (f.Retarget <= 0f) { f.Target = RandomIslandPoint(); f.Retarget = Random.Range(30f, 60f); }
            f.Center = Vector3.MoveTowards(f.Center, f.Target, 2f * dt);
            f.Angle += f.Dir * f.Speed / f.Radius * dt;
            Vector3 lead = f.Center + new Vector3(Mathf.Cos(f.Angle) * f.Radius, 0f, Mathf.Sin(f.Angle) * f.Radius);
            // Висота — над морем, але не нижче ніж 25 м над землею (над пагорбом вежі зграя плавно набирає висоту).
            float wantY = Mathf.Max(f.Height, Ground(lead) + 25f);
            f.Y = f.Y == 0f ? wantY : Mathf.Lerp(f.Y, wantY, 0.5f * dt);
            lead.y = f.Y;
            Vector3 fwd = new Vector3(-Mathf.Sin(f.Angle), 0f, Mathf.Cos(f.Angle)) * f.Dir;
            Quaternion rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(0f, 0f, -f.Dir * 18f);
            foreach (Critter b in f.Birds)
            {
                Vector3 bob = Vector3.up * Mathf.Sin(t * 0.8f + b.Phase) * 0.8f;
                b.T.SetPositionAndRotation(lead + rot * b.Anchor + bob, rot);
            }
        }

        // Риби: кола під поверхнею; героїня поруч — риба тікає (центр кола відскакує від неї).
        foreach (Critter c in fish)
        {
            Vector3 away = c.Anchor - hero.position; away.y = 0f;
            if (away.sqrMagnitude < 4.5f * 4.5f)
            {
                Vector3 moved = c.Anchor + away.normalized * 6f;
                if (DeepEnough(moved, 1.1f)) c.Anchor = moved;
                c.Speed = Mathf.Min(c.Speed * 1.5f, 4f);   // ривок
            }
            c.Speed = Mathf.MoveTowards(c.Speed, 1f, 0.5f * dt);
            c.Phase += c.Dir * c.Speed / c.Radius * dt;
            Vector3 pos = c.Anchor + new Vector3(Mathf.Cos(c.Phase) * c.Radius, 0f, Mathf.Sin(c.Phase) * c.Radius);
            pos.y = lake.Level - c.Depth + Mathf.Sin(t * 0.6f + c.Radius) * 0.08f;
            c.T.position = pos;
            Face(c, pos, 1f);
        }
    }

    /// Повертає носом туди, куди рухається (дивимось на зсув від минулого кадру).
    private static void Face(Critter c, Vector3 pos, float flat)
    {
        Vector3 d = pos - c.Last;
        c.Last = pos;
        d.y *= 1f - flat;                                    // риба тримається горизонтально, метелик — майже
        if (d.sqrMagnitude > 1e-6f) c.T.rotation = Quaternion.Slerp(c.T.rotation, Quaternion.LookRotation(d), 0.25f);
    }

    private void PlaceButterfly(Critter c, float dist)
    {
        // Спершу пробуємо попереду героїні (туди вона дивиться — там і має бути життя), далі — будь-де довкола.
        for (int i = 0; i < 12; i++)
        {
            float a = i < 6 ? Random.Range(-70f, 70f) : Random.Range(0f, 360f);
            Vector3 p = hero.position + Quaternion.Euler(0f, hero.eulerAngles.y + a, 0f) * Vector3.forward * dist;
            float g = Ground(p);
            bool wet = WaterSurface.LevelAt(p, out float lvl) && g < lvl + 0.3f;
            if (!wet) { c.Anchor = new Vector3(p.x, 0f, p.z); c.Phase = Random.value * 10f; c.Last = c.Anchor; return; }
        }
    }

    private void PlaceFish(Critter c)
    {
        for (int i = 0; i < 30; i++)
        {
            Vector2 r = Random.insideUnitCircle * 0.8f;
            Vector3 p = new Vector3(lake.Center.x + r.x * lake.Radii.x / 1.15f, 0f, lake.Center.y + r.y * lake.Radii.y / 1.15f);
            if (!DeepEnough(p, 1.3f)) continue;
            c.Anchor = p;
            c.Radius = Random.Range(1.5f, 5f);
            c.Depth = Random.Range(0.35f, 0.8f);
            return;
        }
        c.Anchor = new Vector3(lake.Center.x, 0f, lake.Center.y);
        c.Radius = 3f; c.Depth = 0.6f;
    }

    private bool DeepEnough(Vector3 p, float depth) => lake.Covers(p) && Ground(p) < lake.Level - depth;

    private float Ground(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;

    private static Vector3 RandomIslandPoint()
    {
        Vector2 r = Random.insideUnitCircle * 220f;
        return new Vector3(r.x, 0f, r.y);
    }
}
