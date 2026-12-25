using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Window;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MovementSetup
{
    [MenuItem("Desktop Boni/Configure Movement")]
    public static void Configure()
    {
        AnimationSetup.Configure();
        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.GetRootGameObjects();
        LocalVrmLoader loader = roots.SelectMany(root => root.GetComponentsInChildren<LocalVrmLoader>(true)).Single();
        TransparentWindow window = roots.SelectMany(root => root.GetComponentsInChildren<TransparentWindow>(true)).Single();
        DesktopMovement movement = loader.GetComponent<DesktopMovement>();
        if (movement == null) { movement = loader.gameObject.AddComponent<DesktopMovement>(); }
        var serialized = new SerializedObject(movement);
        serialized.FindProperty("desktopWindow").objectReferenceValue = window;
        serialized.FindProperty("viewCamera").objectReferenceValue = window.GetComponent<Camera>();
        serialized.FindProperty("loader").objectReferenceValue = loader;
        serialized.FindProperty("animationController").objectReferenceValue = loader.GetComponent<CharacterAnimationController>();
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) { throw new System.IO.IOException("No se pudo guardar el movimiento en la escena."); }
        AssetDatabase.SaveAssets();
        Debug.Log("Movimiento configurado: Idle, Walk, Drag, Fall y Sit; barra de tareas y ventanas como apoyos.");
    }
}
