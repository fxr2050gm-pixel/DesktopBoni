using System;
using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Core;
using DesktopBoni.Window;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ControlsSetup
{
    [MenuItem("Desktop Boni/Configure Controls")]
    public static void Configure()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { throw new InvalidOperationException("Salí de Play antes de configurar los controles."); }
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            if (SceneManager.GetSceneAt(index).isDirty) { throw new InvalidOperationException("Guardá las escenas antes de configurar los controles."); }
        }
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/Desktop.unity", OpenSceneMode.Single);
        GameObject[] roots = scene.GetRootGameObjects();
        FrameRateLimiter limiter = roots.SelectMany(root => root.GetComponentsInChildren<FrameRateLimiter>(true)).Single();
        TransparentWindow window = roots.SelectMany(root => root.GetComponentsInChildren<TransparentWindow>(true)).Single();
        DesktopMovement movement = roots.SelectMany(root => root.GetComponentsInChildren<DesktopMovement>(true)).Single();
        DesktopMenu menu = limiter.GetComponent<DesktopMenu>();
        if (menu == null) { menu = limiter.gameObject.AddComponent<DesktopMenu>(); }
        DesktopControls controls = limiter.GetComponent<DesktopControls>();
        if (controls == null) { controls = limiter.gameObject.AddComponent<DesktopControls>(); }
        DesktopSettings settings = limiter.GetComponent<DesktopSettings>();
        if (settings == null) { settings = limiter.gameObject.AddComponent<DesktopSettings>(); }
        LocalVrmLoader loader = roots.SelectMany(root => root.GetComponentsInChildren<LocalVrmLoader>(true)).Single();
        var serialized = new SerializedObject(controls);
        serialized.FindProperty("desktopWindow").objectReferenceValue = window;
        serialized.FindProperty("movement").objectReferenceValue = movement;
        serialized.FindProperty("frameRateLimiter").objectReferenceValue = limiter;
        serialized.FindProperty("menu").objectReferenceValue = menu;
        serialized.FindProperty("settingsPanel").objectReferenceValue = settings;
        serialized.FindProperty("modelLoader").objectReferenceValue = loader;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) { throw new System.IO.IOException("No se pudieron guardar los controles."); }
        AssetDatabase.SaveAssets();
        Debug.Log("Panel compacto y bandeja configurados, sin chat, voz ni paquetes adicionales.");
    }
}
