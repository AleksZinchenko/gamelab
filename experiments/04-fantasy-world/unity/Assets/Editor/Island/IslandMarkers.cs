using UnityEngine;

/// Позначки зон: прості блоки на місцях майбутніх будівель і орієнтирів.
///
/// Це «блокаут» (blockout) — так у геймдеві спершу перевіряють масштаб і відстані:
/// сірі коробки замість будинків. Чи видно вежу з озера? Чи далеко до плато?
/// Справжні моделі (Meshy image-to-3D) стануть на ці самі місця пізніше.
public static class IslandMarkers
{
    public static void Build(Transform parent)
    {
        GameObject root = new GameObject("Позначки (блокаут)");
        root.transform.SetParent(parent, false);
        Transform r = root.transform;

        Material stone = IslandAssets.Opaque("Mark-Stone", new Color(0.78f, 0.76f, 0.70f), 0.1f);
        Material rust = IslandAssets.Opaque("Mark-Rust", new Color(0.62f, 0.36f, 0.22f), 0.2f);
        Material wood = IslandAssets.Opaque("Mark-Wood", new Color(0.55f, 0.40f, 0.26f), 0.05f);
        Material leaf = IslandAssets.Opaque("Mark-Leaf", new Color(0.25f, 0.55f, 0.22f), 0f);
        Material glass = IslandAssets.Transparent("Mark-Glass", new Color(0.55f, 0.90f, 0.95f, 0.45f), 0.95f);

        // Вежа — скляна колона на маківці пагорба (рішення 2026-12-04). ~70 м над вершиною.
        Vector2 t = IslandShape.TowerHill;
        Block(r, "Вежа (скляна колона)", PrimitiveType.Cylinder, Ground(t, 0f) + Vector3.up * 35f, new Vector3(14f, 35f, 14f), glass);
        Block(r, "Вежа — каркас", PrimitiveType.Cylinder, Ground(t, 0f) + Vector3.up * 35f, new Vector3(3f, 35f, 3f), rust);

        // Атріум — руїна з трьома скляними куполами.
        Vector2 a = IslandShape.Atrium;
        Block(r, "Атріум", PrimitiveType.Cube, Ground(a, 7f), new Vector3(44f, 14f, 28f), stone);
        Block(r, "Купол великий", PrimitiveType.Sphere, Ground(a, 14f) + new Vector3(0f, 0f, 0f), new Vector3(20f, 20f, 20f), glass);
        Block(r, "Купол лівий", PrimitiveType.Sphere, Ground(a, 14f) + new Vector3(-15f, 0f, 2f), new Vector3(12f, 12f, 12f), glass);
        Block(r, "Купол правий", PrimitiveType.Sphere, Ground(a, 14f) + new Vector3(15f, 0f, 2f), new Vector3(12f, 12f, 12f), glass);

        // Хатки на палях по краю озера.
        Vector2 c = IslandShape.Lake, lr = IslandShape.LakeRadii;
        float[] angles = { 100f, 60f, 20f, -25f, -70f };
        for (int i = 0; i < angles.Length; i++)
        {
            float rad = angles[i] * Mathf.Deg2Rad;
            Vector2 p = c + new Vector2(Mathf.Cos(rad) * lr.x * 0.88f, Mathf.Sin(rad) * lr.y * 0.88f);
            Vector3 pos = new Vector3(p.x, IslandShape.LakeLevel + 3.5f, p.y);
            Block(r, "Хатка на палях " + (i + 1), PrimitiveType.Cube, pos, new Vector3(6f, 4f, 6f), wood);
        }

        // Брухтове селище на плато + вітряк.
        Vector2 pl = IslandShape.Plateau;
        System.Random rnd = new System.Random(7);
        for (int i = 0; i < 7; i++)
        {
            Vector2 p = pl + new Vector2((float)rnd.NextDouble() * 110f - 55f, (float)rnd.NextDouble() * 110f - 55f);
            Block(r, "Хижа з брухту " + (i + 1), PrimitiveType.Cube, Ground(p, 2.5f), new Vector3(7f, 5f, 6f), rust);
        }
        Block(r, "Вітряк", PrimitiveType.Cylinder, Ground(pl + new Vector2(35f, 30f), 9f), new Vector3(2f, 9f, 2f), rust);

        // Велетенське дерево в джунглях: стовбур + крона.
        // Коли є справжня модель з Meshy (IslandTrees садить її сам) — заглушка не потрібна.
        Vector2 tree = IslandTrees.GiantTree;
        if (!System.IO.File.Exists("Assets/Art/Vegetation/giant/giant.fbx"))
        {
            Block(r, "Велетенське дерево — стовбур", PrimitiveType.Cylinder, Ground(tree, 20f), new Vector3(12f, 20f, 12f), wood);
            Block(r, "Велетенське дерево — крона", PrimitiveType.Sphere, Ground(tree, 46f), new Vector3(70f, 32f, 70f), leaf);
        }

        // Віадук через каньйон (схід-захід) з опорами. Висота полотна — по вищому з берегів.
        Vector2 v0 = new Vector2(-170f, -30f), v1 = new Vector2(-70f, -50f);
        float deck = Mathf.Max(IslandShape.Height(v0.x, v0.y), IslandShape.Height(v1.x, v1.y)) + 2f;
        Vector2 vm = (v0 + v1) * 0.5f;
        GameObject span = Block(r, "Віадук — полотно", PrimitiveType.Cube, new Vector3(vm.x, deck, vm.y),
            new Vector3(Vector2.Distance(v0, v1), 2f, 7f), stone);
        span.transform.rotation = Quaternion.Euler(0f, -Mathf.Atan2(v1.y - v0.y, v1.x - v0.x) * Mathf.Rad2Deg, 0f);
        for (int i = 1; i < 5; i++)
        {
            Vector2 p = Vector2.Lerp(v0, v1, i / 5f);
            float bottom = IslandShape.Height(p.x, p.y);
            float hgt = deck - bottom;
            if (hgt > 3f)
                Block(r, "Віадук — опора " + i, PrimitiveType.Cube, new Vector3(p.x, bottom + hgt * 0.5f, p.y), new Vector3(5f, hgt, 5f), stone);
        }

        // Точка старту гравця — невеликий стовпчик, щоб знайти її в сцені.
        Block(r, "Старт гравця", PrimitiveType.Cylinder, Ground(IslandShape.Spawn, 1f), new Vector3(1f, 1f, 1f), rust);
    }

    /// Точка на землі (висота з IslandShape) + підйом.
    private static Vector3 Ground(Vector2 p, float lift)
    {
        return new Vector3(p.x, IslandShape.Height(p.x, p.y) + lift, p.y);
    }

    private static GameObject Block(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }
}
