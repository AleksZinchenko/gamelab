using System.IO;
using UnityEditor;

/// Як Unity імпортує файли героїні з Assets/Art/Hero/ (модель hero.fbx і рухи walk/run/idle/jump/swim*.fbx).
///
/// AssetPostprocessor — «правила імпорту»: Unity викликає його сам щоразу, коли файл з'являється чи змінюється.
/// Так налаштування не губляться і не треба клацати їх у вікні Inspector для кожного файла.
public class HeroImport : AssetPostprocessor
{
    public const string Dir = "Assets/Art/Hero/";

    private void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Dir)) return;
        ModelImporter imp = (ModelImporter)assetImporter;
        // Humanoid — Unity розпізнає в скелеті «людину» (стегна, коліна, плечі…). Тоді будь-який людський рух
        // підходить будь-якій людській моделі: рухи з бібліотеки Meshy «сідають» на нашу героїню (ретаргетинг).
        imp.animationType = ModelImporterAnimationType.Human;
        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        imp.materialImportMode = ModelImporterMaterialImportMode.None;   // матеріал робимо самі (IslandHero)
        imp.importAnimation = Path.GetFileNameWithoutExtension(assetPath) != "hero";
    }

    private void OnPreprocessAnimation()
    {
        if (!assetPath.StartsWith(Dir)) return;
        ModelImporter imp = (ModelImporter)assetImporter;
        string name = Path.GetFileNameWithoutExtension(assetPath);
        ModelImporterClipAnimation[] clips = imp.defaultClipAnimations;
        foreach (ModelImporterClipAnimation c in clips)
        {
            c.name = name;
            c.loopTime = name != "jump";            // стрибок — один раз, решта крутиться по колу
            // Поворот і висота тіла лишаються в самій анімації (Bake Into Pose), а рух уперед — ні:
            // переміщує героїню код, анімація лише «перебирає ногами» на місці.
            c.lockRootRotation = true;
            c.keepOriginalOrientation = true;
            c.lockRootHeightY = name != "jump";     // у стрибку висоту дає код — інакше злетить двічі вище
            c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = false;
        }
        imp.clipAnimations = clips;
    }
}
