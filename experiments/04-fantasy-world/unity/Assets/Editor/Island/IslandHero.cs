using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// Героїня на старті острова: капсула керування (HeroController), модель з Meshy з аніматором і камера від третьої особи.
/// Якщо моделі ще нема (Assets/Art/Hero/hero.fbx — не в git, важка), замість неї — біла капсула, керування те саме.
public static class IslandHero
{
    private const float Height = 1.62f;   // зріст, м — такий самий задавали скелету в Meshy

    public static void Build(Transform parent, Terrain terrain)
    {
        // Старт: точка Spawn, на висоті землі. Дивимось на північ — на острів і вежу.
        Vector2 s = IslandShape.Spawn;
        Vector3 pos = new Vector3(s.x, 0f, s.y);
        pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y + 0.05f;

        GameObject hero = new GameObject("Героїня");
        hero.transform.SetParent(parent, false);
        hero.transform.SetPositionAndRotation(pos, Quaternion.identity);

        // Капсула CharacterController: низ — біля ступнів (центр на половині зросту).
        CharacterController cc = hero.AddComponent<CharacterController>();
        cc.height = Height;
        cc.radius = 0.28f;
        cc.center = new Vector3(0f, Height * 0.5f + 0.02f, 0f);
        cc.slopeLimit = 50f;        // крутіші схили — не вилізти (для скель буде лазіння)
        cc.stepOffset = 0.4f;       // сходинки й каміння до 40 см переступає сама
        cc.skinWidth = 0.03f;
        cc.minMoveDistance = 0f;

        HeroController ctl = hero.AddComponent<HeroController>();
        ctl.Animator = Visual(hero.transform);

        GameObject camGo = new GameObject("Камера героя");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(parent, false);
        camGo.transform.SetPositionAndRotation(pos + new Vector3(0f, 2.5f, -5f), Quaternion.Euler(15f, 0f, 0f));
        Camera cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.15f;
        cam.farClipPlane = 6000f;   // як в оглядовій: далекі острови й хмари
        cam.fieldOfView = 55f;
        camGo.AddComponent<AudioListener>();
        HeroCamera hc = camGo.AddComponent<HeroCamera>();
        hc.Target = hero.transform;
        ctl.CameraTransform = camGo.transform;
    }

    /// Модель з аніматором — або капсула-заглушка. Повертає Animator (для капсули — null).
    private static Animator Visual(Transform hero)
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(HeroImport.Dir + "hero.fbx");
        if (model == null)
        {
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            cap.name = "Заглушка (нема Art/Hero/hero.fbx)";
            Object.DestroyImmediate(cap.GetComponent<Collider>());   // зіткнення дає CharacterController
            cap.transform.SetParent(hero, false);
            cap.transform.localPosition = new Vector3(0f, Height * 0.5f, 0f);
            cap.transform.localScale = new Vector3(0.56f, Height * 0.5f, 0.56f);
            return null;
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(model, hero);
        inst.name = "Модель";
        // Масштаб не чіпаємо: Meshy вже зробив модель 1.62 м з точкою опори під ступнями (перевірено по вершинах).
        // Межі (bounds) анімованої моделі для цього не годяться — Unity бере їх із запасом.

        // Шейдер той самий, що в дерев (Fantasy/Foliage), без вітру: м'яке «мальоване» світло, тіньовий бік синюватий —
        // героїня в одному стилі зі світом. Стандартний URP Lit давав «пластиковий» вигляд і не тримав чергу (нижче).
        Material mat = IslandAssets.Material("Hero", "Fantasy/Foliage");
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(HeroImport.Dir + "hero.png");
        if (tex != null) mat.SetTexture("_BaseMap", tex);
        mat.SetFloat("_WindStrength", 0f);
        mat.SetFloat("_Height", Height);
        // Черга 2999 — малюємо після того, як Unity зняв «карту глибини» сцени (її бере шейдер води), але перед водою (3000).
        // Інакше вода бачить занурене тіло як мілке дно й малює на ньому білу піну. А так тіло під водою
        // просто тоноване водою, як і має бути. (URP Lit цю чергу при імпорті скидає на 2000 — тому свій шейдер.)
        mat.renderQueue = 2999;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);   // інакше пізніший імпорт «губить» текстуру (граблі з деревами)
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
        {
            Material[] mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
            if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;   // межі не відстають від анімації — не зникає на краю кадру
        }

        Animator anim = inst.GetComponent<Animator>();
        if (anim == null) anim = inst.AddComponent<Animator>();
        anim.runtimeAnimatorController = Controller();
        anim.applyRootMotion = false;   // рухає код, а не анімація
        return anim;
    }

    /// Аніматор — «схема станів»: на землі (стоїть/йде/біжить за швидкістю), стрибок, плавання.
    private static AnimatorController Controller()
    {
        string path = IslandAssets.Root + "/Hero.controller";
        AssetDatabase.DeleteAsset(path);
        AnimatorController ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Swimming", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
        AnimatorStateMachine sm = ac.layers[0].stateMachine;

        // Blend tree — «змішувач»: за швидкістю плавно переходить між стоянням, ходою і бігом.
        AnimatorState ground = ac.CreateBlendTreeInController("На землі", out BlendTree loco, 0);
        Blend(loco, ("idle", 0f), ("walk", 2.2f), ("run", 6f));
        AnimatorState swim = ac.CreateBlendTreeInController("Плаває", out BlendTree swimTree, 0);
        Blend(swimTree, ("swim_idle", 0f), ("swim", 2.4f));
        AnimatorState jump = sm.AddState("Стрибок");
        jump.motion = Clip("jump");
        sm.defaultState = ground;

        // Переходи: умова → куди. duration — скільки секунд два рухи змішуються (без різкого «перескоку»).
        AnimatorStateTransition t = ground.AddTransition(jump);
        t.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
        t.hasExitTime = false; t.duration = 0.08f;
        t = jump.AddTransition(ground);
        t.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        t.hasExitTime = false; t.duration = 0.15f;
        t = sm.AddAnyStateTransition(swim);
        t.AddCondition(AnimatorConditionMode.If, 0f, "Swimming");
        t.canTransitionToSelf = false; t.hasExitTime = false; t.duration = 0.3f;
        t = swim.AddTransition(ground);
        t.AddCondition(AnimatorConditionMode.IfNot, 0f, "Swimming");
        t.hasExitTime = false; t.duration = 0.3f;
        return ac;
    }

    private static void Blend(BlendTree tree, params (string clip, float speed)[] items)
    {
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        foreach ((string clip, float speed) in items)
        {
            AnimationClip c = Clip(clip);
            if (c != null) tree.AddChild(c, speed);
        }
    }

    /// Кліп з файла Art/Hero/<name>.fbx (усередині FBX кліп — під-асет, шукаємо його серед усіх).
    private static AnimationClip Clip(string name)
    {
        string p = HeroImport.Dir + name + ".fbx";
        if (!File.Exists(p)) { Debug.LogWarning("Героїня: нема руху " + p); return null; }
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(p))
            if (o is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
        return null;
    }
}
