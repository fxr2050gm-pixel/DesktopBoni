using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DesktopBoni.Character;
using UnityEngine;

namespace DesktopBoni.Config
{
    public sealed class FacialProfileStore
    {
        private readonly string path;
        private bool writable = true;
        public FacialProfileStore(string folder, string identity)
        {
            if (identity == null || identity.Length != 64) { throw new ArgumentException("Identidad VRM inválida."); }
            foreach (char c in identity) { if (!Uri.IsHexDigit(c)) { throw new ArgumentException("Identidad VRM inválida."); } }
            path = Path.Combine(folder, identity.ToLowerInvariant() + ".json");
        }
        public static string Identify(string modelPath)
        {
            using (var file = File.OpenRead(modelPath))
            using (var hash = SHA256.Create())
            { return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
        }
        public FacialProfile Load(ExpressionCatalog catalog, out string error)
        {
            error = null;
            try
            {
                if (!File.Exists(path)) { return FacialProfile.Defaults(catalog); }
                if (new FileInfo(path).Length > 65536) { throw new InvalidDataException("Perfil facial demasiado grande."); }
                var profile = FacialProfile.Parse(File.ReadAllText(path, Encoding.UTF8));
                if (profile == null || !profile.HasValidValues()) { throw new InvalidDataException("Perfil facial incompatible o incompleto."); }
                return profile;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException || exception is ArgumentException)
            {
                writable = false; error = exception.Message;
                return new FacialProfile(); // Do not silently replace unreadable user assignments with defaults.
            }
        }
        public bool Save(FacialProfile profile, out string error)
        {
            error = null;
            if (!writable) { error = "El perfil existente no se pudo leer; se conserva sin sobrescribirlo."; return false; }
            try
            {
                if (!profile.HasValidValues()) { throw new InvalidDataException("Perfil facial inválido."); }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(profile, true), new UTF8Encoding(false));
                if (File.Exists(path)) { File.Replace(temporary, path, null); }
                else { File.Move(temporary, path); }
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException || exception is ArgumentException)
            { error = exception.Message; return false; }
        }
    }
}
