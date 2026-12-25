using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace DesktopBoni.Config
{
    public static class AnimationImportService
    {
        public static async Task<string> ImportAsync(string source, string destination)
        {
            string path = Path.GetFullPath(source);
            if (path.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Network)
            { throw new ArgumentException("Elegí un archivo de un disco local."); }
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".anim" && extension != ".zip" && extension != ".unitypackage" && extension != ".bonianim")
            { throw new ArgumentException("Elegí .anim, .unitypackage, .zip o .bonianim."); }
            if (!File.Exists(path) || new FileInfo(path).Length > 256L * 1024 * 1024)
            { throw new InvalidDataException("No se encuentra el archivo o supera el límite de 256 MB."); }
            Directory.CreateDirectory(destination);
            string hash;
            using (var sha = SHA256.Create())
            using (var input = File.OpenRead(path))
            { hash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant(); }
            string output = Path.Combine(destination, hash + ".bonianim");
            if (File.Exists(output)) { return output; }
            if (extension == ".bonianim") { File.Copy(path, output); return output; }
            string configurationPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AnimationTools.json"));
            AnimationImportTools config;
#if UNITY_EDITOR
            config = new AnimationImportTools { unityPath = UnityEditor.EditorApplication.applicationPath, projectPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..")) };
            throw new InvalidOperationException("Para convertir archivos cerrá el Editor y usá Tools/Unity.ps1 -Action ImportAnimations. En Play podés cargar un .bonianim ya convertido.");
#else
            if (!File.Exists(configurationPath)) { throw new FileNotFoundException("Falta la configuración del conversor de animaciones."); }
            config = JsonUtility.FromJson<AnimationImportTools>(File.ReadAllText(configurationPath));
#endif
            if (config == null || !File.Exists(config.unityPath) || !Directory.Exists(config.projectPath))
            { throw new InvalidOperationException("La importación de .anim y paquetes requiere el Unity configurado para este proyecto."); }
            if (File.Exists(Path.Combine(config.projectPath, "Temp", "UnityLockfile")))
            { throw new InvalidOperationException("Cerrá el Editor de Unity antes de importar. Boni puede seguir abierto."); }
            string cache = Path.Combine(config.projectPath, ".cache", "temp");
            Directory.CreateDirectory(cache);
            string log = Path.Combine(destination, hash + ".import.log");
            var info = new ProcessStartInfo
            {
                FileName = config.unityPath, WorkingDirectory = config.projectPath, UseShellExecute = false,
                CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = string.Join(" ", new[] { "-batchmode", "-nographics", "-quit", "-projectPath", Quote(config.projectPath),
                    "-logFile", Quote(log), "-executeMethod", "AnimationBundleExporter.ImportFromCommandLine",
                    "-desktopBoniAnimationSource", Quote(path), "-desktopBoniAnimationOutput", Quote(output) })
            };
            info.EnvironmentVariables["TEMP"] = cache;
            info.EnvironmentVariables["TMP"] = cache;
            info.EnvironmentVariables["UPM_CACHE_ROOT"] = Path.Combine(config.projectPath, ".cache", "upm");
            using (var process = Process.Start(info))
            {
                if (process == null) { throw new InvalidOperationException("No se pudo iniciar el conversor."); }
                await Task.Run(() => process.WaitForExit());
                if (process.ExitCode != 0 || !File.Exists(output))
                {
                    string errorFile = output + ".error.txt";
                    string message = File.Exists(errorFile) ? File.ReadAllText(errorFile) : "Unity no pudo completar la conversión. Revisá el registro de importación en UserData/Animations.";
                    throw new InvalidOperationException(message);
                }
            }
            return output;
        }

        public static string Quote(string value)
        {
            if (value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0) { throw new ArgumentException("El argumento contiene caracteres inválidos."); }
            var result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char character in value)
            {
                if (character == '\\') { slashes++; continue; }
                if (character == '"') { result.Append('\\', slashes * 2 + 1); result.Append(character); }
                else { result.Append('\\', slashes); result.Append(character); }
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }
    }
}
