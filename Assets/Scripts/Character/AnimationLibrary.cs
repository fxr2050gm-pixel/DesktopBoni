using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace DesktopBoni.Character
{
    public sealed class AnimationLibrary : IDisposable
    {
        private readonly List<string> ids = new List<string>(), labels = new List<string>();
        private readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> allLabels = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, AssetBundle> bundles = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);
        private bool disposed;
        public string[] Ids => ids.ToArray();
        public string[] Labels => labels.ToArray();
        public AnimationLibrary(CharacterAnimationProfile profile)
        {
            AnimationClip[] defaults = { profile.Idle, profile.Walk, profile.Drag, profile.Fall, profile.Sit, profile.IdleVariation };
            for (int index = 0; index < 6; index++) { Add("default:" + (AnimationSlot)index, "Original · " + Core.AnimationSettingsView.SlotNames[index], defaults[index]); }
            Add("default:WalkBackward", "Sin asignar · Retroceder", profile.Walk);
            Add("default:WalkSide", "Sin asignar · Pasos laterales", profile.Walk);
        }
        private void Add(string id, string label, AnimationClip clip)
        {
            if (clip == null || !clip.humanMotion || clip.legacy || clip.events.Length > 0 || clips.ContainsKey(id)) { return; }
            ids.Add(id); labels.Add(label);
            clips.Add(id, clip); allLabels.Add(id, label);
        }
        public AnimationClip Find(string id) => id != null && clips.TryGetValue(id, out AnimationClip clip) ? clip : null;
        public AnimationClip FindImportedByName(string name)
        {
            foreach (string id in ids)
            {
                if (id.StartsWith("bundle:", StringComparison.Ordinal) && clips[id].name == name) { return clips[id]; }
            }
            return null;
        }
        public string Label(string id)
        {
            return id != null && allLabels.TryGetValue(id, out string label) ? label : "Original";
        }
        public async Task LoadBundleAsync(string file)
        {
            string full = Path.GetFullPath(file);
            if (bundles.ContainsKey(full)) { return; }
            var request = AssetBundle.LoadFromFileAsync(full);
            while (!request.isDone) { await Task.Yield(); }
            AssetBundle bundle = request.assetBundle;
            if (bundle == null) { throw new InvalidDataException("No se pudo abrir el paquete de animaciones."); }
            if (disposed) { bundle.Unload(true); return; }
            int count = ids.Count;
            var previousIds = new HashSet<string>(clips.Keys, StringComparer.Ordinal);
            try
            {
                string[] assets = bundle.GetAllAssetNames();
                Array.Sort(assets, StringComparer.Ordinal);
                foreach (string asset in assets)
                {
                    var load = bundle.LoadAssetAsync<AnimationClip>(asset);
                    while (!load.isDone) { await Task.Yield(); }
                    if (disposed) { bundle.Unload(true); return; }
                    var clip = load.asset as AnimationClip;
                    if (clip == null) { continue; }
                    string id = "bundle:" + Path.GetFileNameWithoutExtension(full) + ":" + asset;
                    Add(id, FriendlyName(clip.name), clip);
                }
                if (ids.Count == count) { throw new InvalidDataException("El paquete no contiene clips Humanoid válidos sin eventos."); }
                bundles.Add(full, bundle);
            }
            catch
            {
                foreach (string id in new List<string>(clips.Keys))
                {
                    if (previousIds.Contains(id)) { continue; }
                    clips.Remove(id); allLabels.Remove(id);
                }
                while (ids.Count > count)
                {
                    clips.Remove(ids[ids.Count - 1]); allLabels.Remove(ids[ids.Count - 1]); ids.RemoveAt(ids.Count - 1); labels.RemoveAt(labels.Count - 1);
                }
                bundle.Unload(true); throw;
            }
        }
        private static string FriendlyName(string name)
        {
            switch (name)
            {
                case "座り": return "Sentado · Biais47";
                case "手持ち無沙汰": return "Reposo inquieto · Biais47";
                case "睡魔": return "Somnolencia · Biais47";
                default: return name;
            }
        }
        public void Dispose()
        {
            disposed = true;
            foreach (AssetBundle bundle in bundles.Values) { bundle.Unload(true); }
            bundles.Clear(); clips.Clear(); allLabels.Clear(); ids.Clear(); labels.Clear();
        }
    }
}
