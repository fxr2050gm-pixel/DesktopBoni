using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class AnimationBundleExporter
{
    private const int MaxClipBytes = 32 * 1024 * 1024;
    private static long expandedBytes;

    public static void ImportFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        string source = Argument(args, "-desktopBoniAnimationSource"), output = Argument(args, "-desktopBoniAnimationOutput");
        try { Export(source, output); }
        catch (Exception exception)
        {
            if (!string.IsNullOrEmpty(output)) { Directory.CreateDirectory(Path.GetDirectoryName(output)); File.WriteAllText(output + ".error.txt", exception.Message); }
            throw;
        }
    }

    private static string Argument(string[] args, string key)
    {
        int index = Array.IndexOf(args, key);
        if (index < 0 || index + 1 >= args.Length) { throw new ArgumentException("Falta el argumento " + key); }
        return Path.GetFullPath(args[index + 1]);
    }

    public static void Export(string source, string output)
    {
        expandedBytes = 0;
        var data = new List<byte[]>();
        string extension = Path.GetExtension(source).ToLowerInvariant();
        if (extension == ".anim") { AddClip(data, File.ReadAllBytes(source)); }
        else if (extension == ".unitypackage") { ReadPackage(File.ReadAllBytes(source), data); }
        else if (extension == ".zip")
        {
            using (var zip = ZipFile.OpenRead(source))
            {
                foreach (var entry in zip.Entries)
                {
                    string kind = Path.GetExtension(entry.FullName).ToLowerInvariant();
                    if (kind != ".anim" && kind != ".unitypackage") { continue; }
                    if (entry.Length > 256L * 1024 * 1024) { throw new InvalidDataException("Un archivo del ZIP es demasiado grande."); }
                    byte[] bytes;
                    using (var input = entry.Open())
                    using (var memory = new MemoryStream()) { input.CopyTo(memory); bytes = memory.ToArray(); }
                    if (kind == ".anim") { AddClip(data, bytes); } else { ReadPackage(bytes, data); }
                }
            }
        }
        else { throw new InvalidDataException("El conversor acepta .anim, .unitypackage y .zip."); }
        if (data.Count == 0) { throw new InvalidDataException("El archivo no contiene animaciones .anim."); }
        if (data.Count > 128) { throw new InvalidDataException("Importá un máximo de 128 animaciones por paquete."); }

        string folder = "Assets/LocalOnly/AnimationImports/" + Path.GetFileNameWithoutExtension(output);
        Directory.CreateDirectory(folder);
        var assets = new List<string>();
        for (int index = 0; index < data.Count; index++)
        {
            string path = folder + "/Clip" + index.ToString("D3") + ".anim";
            File.WriteAllBytes(path, data[index]);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null || !clip.humanMotion || clip.legacy) { throw new InvalidDataException("Solo se admiten clips Humanoid; no se importó el paquete."); }
            if (AnimationUtility.GetAnimationEvents(clip).Length != 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0
                || AnimationUtility.GetCurveBindings(clip).Any(binding => binding.type != typeof(Animator)))
            { throw new InvalidDataException("El clip incluye eventos o dependencias ajenas al cuerpo Humanoid y no es compatible con este importador."); }
            assets.Add(path);
        }
        AssetDatabase.SaveAssets();
        string destination = Path.GetDirectoryName(output);
        Directory.CreateDirectory(destination);
        var build = new AssetBundleBuild { assetBundleName = Path.GetFileName(output), assetNames = assets.ToArray() };
        var manifest = BuildPipeline.BuildAssetBundles(destination, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
        if (manifest == null || !File.Exists(output)) { throw new InvalidOperationException("No se pudo generar el paquete de animaciones."); }
        Debug.Log($"Animaciones convertidas: {data.Count} clips Humanoid; salida={output}.");
    }

    private static void AddClip(List<byte[]> clips, byte[] bytes)
    {
        expandedBytes += bytes.Length;
        if (bytes.Length > MaxClipBytes || expandedBytes > 256L * 1024 * 1024) { throw new InvalidDataException("Las animaciones superan el límite de importación."); }
        string header = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 2048));
        if (!header.Contains("AnimationClip:") || !header.Contains("!u!74")) { throw new InvalidDataException("El archivo .anim no tiene un formato de AnimationClip compatible."); }
        clips.Add(bytes);
        if (clips.Count > 128) { throw new InvalidDataException("El paquete contiene demasiadas animaciones."); }
    }

    private static void ReadPackage(byte[] package, List<byte[]> clips)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        var assets = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var input = new GZipStream(new MemoryStream(package), CompressionMode.Decompress))
        {
            var header = new byte[512];
            long total = 0;
            while (ReadBlock(input, header))
            {
                if (header.All(value => value == 0)) { break; }
                string name = Encoding.UTF8.GetString(header, 0, 100).TrimEnd('\0');
                string sizeText = Encoding.ASCII.GetString(header, 124, 12).Trim('\0', ' ');
                long size = Convert.ToInt64(string.IsNullOrEmpty(sizeText) ? "0" : sizeText, 8);
                total += size;
                if (size < 0 || size > MaxClipBytes || total > 256L * 1024 * 1024) { throw new InvalidDataException("El paquete expandido supera el límite de importación."); }
                var bytes = new byte[(int)size];
                ReadExact(input, bytes, bytes.Length);
                int padding = (int)((512 - size % 512) % 512);
                if (padding != 0) { ReadExact(input, new byte[padding], padding); }
                int slash = name.LastIndexOf('/');
                if (slash < 0) { continue; }
                string group = name.Substring(0, slash), part = name.Substring(slash + 1);
                if (part == "pathname") { paths[group] = Encoding.UTF8.GetString(bytes).Trim('\0', '\r', '\n'); }
                else if (part == "asset") { assets[group] = bytes; }
            }
        }
        foreach (var path in paths)
        {
            if (path.Value.EndsWith(".anim", StringComparison.OrdinalIgnoreCase) && assets.TryGetValue(path.Key, out byte[] bytes))
            { AddClip(clips, bytes); }
        }
        // No package paths, scripts, metadata or other assets are extracted or executed.
    }
    private static bool ReadBlock(Stream input, byte[] bytes)
    {
        int first = input.ReadByte();
        if (first < 0) { return false; }
        bytes[0] = (byte)first;
        int offset = 1;
        while (offset < bytes.Length)
        {
            int count = input.Read(bytes, offset, bytes.Length - offset);
            if (count == 0) { throw new EndOfStreamException("El paquete está incompleto."); }
            offset += count;
        }
        return true;
    }
    private static void ReadExact(Stream input, byte[] bytes, int count)
    {
        int offset = 0;
        while (offset < count)
        {
            int read = input.Read(bytes, offset, count - offset);
            if (read == 0) { throw new EndOfStreamException("El paquete está incompleto."); }
            offset += read;
        }
    }
}
