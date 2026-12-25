using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace DesktopBoni.Config
{
    public sealed class PreferencesStore
    {
        private readonly string path;
        public string FilePath => path;

        public PreferencesStore(string filePath) { path = Path.GetFullPath(filePath); }

        public CompanionPreferences Load(out string error)
        {
            error = null;
            var defaults = new CompanionPreferences();
            try
            {
                if (!File.Exists(path)) { return defaults; }
                if (new FileInfo(path).Length > 65536) { throw new InvalidDataException("El archivo de ajustes es demasiado grande."); }
                string json = File.ReadAllText(path, Encoding.UTF8).Trim();
                if (!json.StartsWith("{") || !json.EndsWith("}")) { throw new InvalidDataException("El archivo de ajustes no es un objeto JSON."); }
                var loaded = new CompanionPreferences();
                JsonUtility.FromJsonOverwrite(json, loaded);
                if (loaded.Version != 1) { throw new InvalidDataException("La versión del archivo de ajustes no es compatible."); }
                loaded.NormalizeRecentModels();
                return loaded;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException || exception is ArgumentException)
            {
                error = exception.Message;
                return defaults;
            }
        }

        public bool Save(CompanionPreferences preferences, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(preferences, true), new UTF8Encoding(false));
                if (File.Exists(path)) { File.Replace(temporary, path, null); }
                else { File.Move(temporary, path); }
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
            {
                error = exception.Message;
                return false;
            }
        }
    }
}
