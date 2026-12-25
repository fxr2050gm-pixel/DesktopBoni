using UnityEditor;
using UnityEditor.VersionControl;
using UnityEngine;
using UnityEngine.Rendering;

public static class ProjectSetup
{
    [MenuItem("Desktop Boni/Configure Project")]
    public static void Configure()
    {
        EditorSettings.serializationMode = SerializationMode.ForceText;
        VersionControlSettings.mode = "Visible Meta Files";
        PlayerSettings.companyName = "DesktopBoni";
        PlayerSettings.productName = "Desktop Boni";
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        PlayerSettings.useFlipModelSwapchain = false;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 480;
        PlayerSettings.defaultScreenHeight = 640;
        PlayerSettings.resizableWindow = false;
        PlayerSettings.runInBackground = true;
        PlayerSettings.visibleInBackground = true;
        PlayerSettings.forceSingleInstance = true;
        PlayerSettings.allowFullscreenSwitch = false;
        PlayerSettings.SplashScreen.show = false;
        QualitySettings.vSyncCount = 0;
        QualitySettings.antiAliasing = 2;
        QualitySettings.shadows = ShadowQuality.Disable;
        QualitySettings.globalTextureMipmapLimit = 0;
        GraphicsSettings.defaultRenderPipeline = null;
        QualitySettings.renderPipeline = null;
        IncludeRuntimeShaders();
        AssetDatabase.SaveAssets();
        Debug.Log("Proyecto configurado: Built-in, DX11, Windows x64/Mono, MSAA 2x y sin VSync.");
    }

    private static void IncludeRuntimeShaders()
    {
        // Runtime-loaded VRMs have no scene materials to keep their shaders in a player build.
        Object graphicsAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0];
        var settings = new SerializedObject(graphicsAsset);
        SerializedProperty shaders = settings.FindProperty("m_AlwaysIncludedShaders");
        foreach (string shaderName in new[] { "Standard", "UniGLTF/UniUnlit", "VRM/MToon", "VRM10/MToon10" })
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) { throw new System.InvalidOperationException($"Falta el shader de VRM: {shaderName}"); }
            bool included = false;
            for (int index = 0; index < shaders.arraySize; index++)
            {
                if (shaders.GetArrayElementAtIndex(index).objectReferenceValue == shader) { included = true; break; }
            }
            if (included) { continue; }
            int position = shaders.arraySize;
            shaders.InsertArrayElementAtIndex(position);
            shaders.GetArrayElementAtIndex(position).objectReferenceValue = shader;
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
    }
}
