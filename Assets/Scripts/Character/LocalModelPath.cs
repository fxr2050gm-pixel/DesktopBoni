using System;
using System.IO;

namespace DesktopBoni.Character
{
    public static class LocalModelPath
    {
        public static string Resolve(string value, string baseDirectory)
        {
            if (string.IsNullOrWhiteSpace(value)) { throw new ArgumentException("Elegí un archivo VRM local."); }
            if (Uri.TryCreate(value, UriKind.Absolute, out Uri uri) && !uri.IsFile)
            { throw new ArgumentException("Solo se permiten archivos VRM locales."); }
            string path = Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(baseDirectory, value));
            if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)
                || new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Network)
            { throw new ArgumentException("El modelo debe estar en un disco local."); }
            if (!string.Equals(Path.GetExtension(path), ".vrm", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            { throw new FileNotFoundException("No se encuentra un archivo .vrm en la ruta elegida.", path); }
            return path;
        }
    }
}
