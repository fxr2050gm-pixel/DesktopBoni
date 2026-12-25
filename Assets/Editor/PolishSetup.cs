using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Core;
using DesktopBoni.Window;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PolishSetup
{
    [MenuItem("Desktop Boni/Configure Character Polish")]
    public static void Configure()
    {
        AnimationSetup.Configure();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        var loader = roots.SelectMany(root => root.GetComponentsInChildren<LocalVrmLoader>(true)).Single();
        var window = roots.SelectMany(root => root.GetComponentsInChildren<TransparentWindow>(true)).Single();
        var controls = roots.SelectMany(root => root.GetComponentsInChildren<DesktopControls>(true)).Single();
        var animation = new SerializedObject(loader.GetComponent<CharacterAnimationController>());
        var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>(AnimationSetup.ProfilePath);
        if (profile == null) { throw new System.InvalidOperationException("Falta el perfil de animaciones."); }
        animation.FindProperty("profile").objectReferenceValue = profile;
        animation.ApplyModifiedPropertiesWithoutUndo();
        var behavior = loader.GetComponent<CompanionBehavior>();
        if (behavior == null) { behavior = loader.gameObject.AddComponent<CompanionBehavior>(); }
        var serialized = new SerializedObject(behavior);
        serialized.FindProperty("loader").objectReferenceValue = loader;
        serialized.FindProperty("movement").objectReferenceValue = loader.GetComponent<DesktopMovement>();
        serialized.FindProperty("animationController").objectReferenceValue = loader.GetComponent<CharacterAnimationController>();
        serialized.FindProperty("desktopWindow").objectReferenceValue = window;
        serialized.FindProperty("viewCamera").objectReferenceValue = window.GetComponent<Camera>();
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var serializedControls = new SerializedObject(controls);
        serializedControls.FindProperty("behavior").objectReferenceValue = behavior;
        serializedControls.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) { throw new System.IO.IOException("No se pudo guardar el pulido del personaje."); }
        AssetDatabase.SaveAssets();
        Debug.Log("Pulido configurado: parpadeo, mirada, expresiones y actividades espontáneas; clips agrupados en CompanionProfile.");
    }
}
