using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    [MenuItem("Desktop Boni/Compile Windows Scripts")]
    public static void CompileWindowsScripts()
    {
        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../Verification/WindowsScripts"));
        Directory.CreateDirectory(output);
        var settings = new ScriptCompilationSettings
        {
            target = BuildTarget.StandaloneWindows64,
            group = BuildTargetGroup.Standalone,
            options = ScriptCompilationOptions.None
        };
        ScriptCompilationResult result = PlayerBuildInterface.CompilePlayerScripts(settings, output);
        if (result.assemblies == null || result.assemblies.Count == 0 ||
            !result.assemblies.Any(path => Path.GetFileName(path) == "DesktopBoni.Runtime.dll"))
        {
            throw new BuildFailedException("No se pudo compilar el código del reproductor Windows.");
        }
        Debug.Log($"Compilación Windows completada: {result.assemblies.Count} ensamblados; incluye Win32 fuera del Editor.");
    }

    [MenuItem("Desktop Boni/Build Windows")]
    public static void BuildWindows()
    {
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled && File.Exists(scene.path))
            .Select(scene => scene.path).ToArray();
        if (scenes.Length == 0)
        {
            throw new BuildFailedException("Creá la escena indicada en README.md y agregala a la lista de escenas del build.");
        }

        ProjectSetup.Configure();
        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/Windows/DesktopBoni.exe"));
        string[] arguments = Environment.GetCommandLineArgs();
        for (int index = 0; index < arguments.Length - 1; index++)
        {
            if (arguments[index] == "-desktopBoniOutput") { output = Path.GetFullPath(arguments[index + 1]); break; }
        }
        if (!string.Equals(Path.GetExtension(output), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new BuildFailedException("La ruta de salida debe terminar en .exe.");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        string aiOutput = Path.Combine(Path.GetDirectoryName(output), "AIService");
        Directory.CreateDirectory(aiOutput);
        File.Copy(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Tools", "AIService", "boni_ai_service.py")),
            Path.Combine(aiOutput, "boni_ai_service.py"), true);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(output), "AnimationTools.json"), JsonUtility.ToJson(new DesktopBoni.Config.AnimationImportTools
        { unityPath = EditorApplication.applicationPath, projectPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..")) }, true));
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new BuildFailedException($"Falló el build de Windows: {report.summary.result}.");
        }
        Debug.Log($"Build de Windows creado en {output} ({report.summary.totalSize / (1024 * 1024)} MB).");
    }
}
