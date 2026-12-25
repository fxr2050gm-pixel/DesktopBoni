using System;
using System.IO;
using DesktopBoni.Character;
using UnityEditor;
using UnityEngine;

public static class FloorRestSetup
{
    public const string ClipPath = "Assets/LocalOnly/Booth6323476/FloorRest.anim";

    public static void Prepare()
    {
        var source = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Booth6323476/Sleepy.anim");
        if (source == null || !source.humanMotion || source.legacy)
        { throw new InvalidDataException("Falta el clip Humanoid Somnolencia de Biais47."); }

        var copy = UnityEngine.Object.Instantiate(source);
        copy.name = CharacterAnimationController.FloorRestClipName;
        var settings = AnimationUtility.GetAnimationClipSettings(copy);
        settings.loopTime = false;
        settings.loopBlend = false;
        AnimationUtility.SetAnimationClipSettings(copy, settings);
        var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        if (saved == null) { AssetDatabase.CreateAsset(copy, ClipPath); saved = copy; }
        else
        {
            EditorUtility.CopySerialized(copy, saved);
            UnityEngine.Object.DestroyImmediate(copy);
        }
        // Unity can use the asset file name when creating a new clip.
        saved.name = CharacterAnimationController.FloorRestClipName;
        EditorUtility.SetDirty(saved);
        AssetDatabase.SaveAssets();
        NigredouWaveSetup.Preview(saved, CompanionActivity.FloorRest, "Verification/FloorRest");
        AnimationBundleExporter.Export(ClipPath, Path.GetFullPath("UserData/Animations/biais47-floor-rest-6323476.bonianim"));
    }
}
