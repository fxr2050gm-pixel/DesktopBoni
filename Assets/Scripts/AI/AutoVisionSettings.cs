using System;
using System.IO;
using UnityEngine;

namespace DesktopBoni.AI
{
    [Serializable]
    public sealed class AutoVisionSettings
    {
        private static readonly int[] Minutes = { 1, 5, 10, 15, 30, 60 };
        private static readonly int[] Limits = { 1, 3, 5, 10, 20, 40 };
        [SerializeField] private int version = 1;
        [SerializeField] private bool enabled, primary, remote;
        [SerializeField] private int minutes = 15, limit = 5, day, used;
        private string path;
        private bool failed;
        public int Revision { get; private set; }
        public bool Enabled => enabled && !failed;
        public bool Remote => remote && Enabled;
        public bool Primary => primary;
        public int Interval => minutes * 60;
        public string Result { get; set; } = "";
        private static int Today
        {
            get { var now = DateTime.Today; return now.Year * 10000 + now.Month * 100 + now.Day; }
        }
        private int Count => Today > day ? 0 : used;
        public string Status => failed ? "Visión detenida. Revisá el archivo AI/auto-vision.json." :
            $"Hoy · {Count} de {limit} intentos     " + (Count >= limit ? "Límite alcanzado hasta mañana." : Result);
        public string Label(int i) => i switch
        {
            0 => "Visión espontánea   ·   " + (Enabled ? "Activada" : "Desactivada"),
            1 => "Monitor   ·   " + (primary ? "Principal" : "Del personaje"),
            2 => $"Intervalo   ·   {minutes} min",
            3 => $"Límite diario   ·   {limit}",
            _ => "Enviar automáticamente a DeepSeek   ·   " + (remote ? "Sí" : "No")
        };

        public void Load(string root)
        {
            try
            {
                path = Path.Combine(root, "auto-vision.json");
                if (!File.Exists(path)) { return; }
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), this);
                failed = version != 1 || Array.IndexOf(Minutes, minutes) < 0 || Array.IndexOf(Limits, limit) < 0
                    || used < 0 || used > 40 || day < 0 || (used > 0 && day == 0);
            }
            catch (Exception) { failed = true; }
        }

        public void Change(int i)
        {
            if (failed) { return; }
            switch (i)
            {
                case 0: enabled = !enabled; if (!enabled) { remote = false; } break;
                case 1: primary = !primary; break;
                case 2: minutes = Minutes[(Array.IndexOf(Minutes, minutes) + 1) % Minutes.Length]; break;
                case 3: limit = Limits[(Array.IndexOf(Limits, limit) + 1) % Limits.Length]; break;
                case 4:
                    if (!enabled) { Result = "Activá primero la visión espontánea."; return; }
                    remote = !remote; break;
                default: return;
            }
            Revision++;
            Result = "Cambios guardados.";
            Save();
        }

        public bool Available => Enabled && Count < limit;
        public bool Reserve()
        {
            if (!Available) { return false; }
            int today = Today;
            if (today > day) { day = today; used = 0; }
            used++;
            return Save();
        }

        private bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(this, true));
                if (File.Exists(path)) { File.Replace(temp, path, null); }
                else { File.Move(temp, path); }
                return true;
            }
            catch (Exception) { failed = true; return false; }
        }
    }
}
