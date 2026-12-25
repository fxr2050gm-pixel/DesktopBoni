using System;
using System.IO;
using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Core;
using DesktopBoni.Window;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class PrototypeSceneSetup
{
    private const string ScenePath = "Assets/Scenes/Desktop.unity";

    [MenuItem("Desktop Boni/Create Prototype Scene")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            throw new InvalidOperationException("Salí de Play antes de crear la escena.");
        }
        if (File.Exists(ScenePath))
        {
            throw new InvalidOperationException("Desktop.unity ya existe. Abrila desde Assets/Scenes para conservar tus cambios.");
        }
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            if (SceneManager.GetSceneAt(index).isDirty)
            {
                throw new InvalidOperationException("Guardá los cambios de las escenas abiertas antes de continuar.");
            }
        }

        ProjectSetup.Configure();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0, 0.9f, -3);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 1.1f;
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 20;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.clear;
        camera.allowHDR = false;
        camera.allowMSAA = true;
        cameraObject.AddComponent<TransparentWindow>();

        var appObject = new GameObject("App");
        FrameRateLimiter limiter = appObject.AddComponent<FrameRateLimiter>();
        var characterObject = new GameObject("Character");
        LocalVrmLoader loader = characterObject.AddComponent<LocalVrmLoader>();
        var serializedLoader = new SerializedObject(loader);
        serializedLoader.FindProperty("modelPath").stringValue =
            string.Empty;
        serializedLoader.FindProperty("frameRateLimiter").objectReferenceValue = limiter;
        serializedLoader.ApplyModifiedPropertiesWithoutUndo();

        var lightObject = new GameObject("Directional Light");
        lightObject.transform.rotation = Quaternion.Euler(40, -30, 0);
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1;
        light.shadows = LightShadows.None;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.6f, 0.6f, 0.6f);
        RenderSettings.skybox = null;

        Directory.CreateDirectory("Assets/Scenes");
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
        {
            throw new IOException("No se pudo guardar la escena de prueba.");
        }
        if (!EditorBuildSettings.scenes.Any(entry => entry.path == ScenePath))
        {
            EditorBuildSettings.scenes = EditorBuildSettings.scenes
                .Concat(new[] { new EditorBuildSettingsScene(ScenePath, true) }).ToArray();
        }
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = characterObject;
        Debug.Log("Escena de prueba creada y registrada en el build: Assets/Scenes/Desktop.unity.");
    }
}
