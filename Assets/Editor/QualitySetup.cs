using System;
using System.Linq;
using DesktopBoni.Core;
using DesktopBoni.Window;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class QualitySetup
{
    [MenuItem("Desktop Boni/Configure Quality Trial")]
    public static void Configure()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { throw new InvalidOperationException("Salí de Play antes de configurar la calidad."); }
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            if (SceneManager.GetSceneAt(index).isDirty) { throw new InvalidOperationException("Guardá las escenas antes de configurar la calidad."); }
        }
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/Desktop.unity", OpenSceneMode.Single);
        GameObject[] roots = scene.GetRootGameObjects();
        FrameRateLimiter limiter = roots.SelectMany(root => root.GetComponentsInChildren<FrameRateLimiter>(true)).Single();
        var settings = new SerializedObject(limiter);
        settings.FindProperty("idleFrameRate").intValue = 24;
        settings.FindProperty("activeFrameRate").intValue = 30;
        settings.FindProperty("smoothEdges").boolValue = true;
        settings.ApplyModifiedPropertiesWithoutUndo();
        TransparentWindow window = roots.SelectMany(root => root.GetComponentsInChildren<TransparentWindow>(true)).Single();
        window.GetComponent<Camera>().allowMSAA = true;
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) { throw new System.IO.IOException("No se pudo guardar la calidad en la escena."); }
        ProjectSetup.Configure();
        Debug.Log("Prueba de calidad configurada: MSAA 2x, 24 FPS en reposo y 30 en movimiento. -desktopBoniLowQuality restaura el perfil anterior.");
    }
}
