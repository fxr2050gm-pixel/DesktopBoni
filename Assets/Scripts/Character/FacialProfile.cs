using System;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Character
{
    [Serializable]
    public sealed class FacialProfile
    {
        [SerializeField] private int version = 1;
        [SerializeField] private string[] expressions = new string[6];
        [SerializeField] private float[] intensities = { .35f, .35f, .35f, .3f, .15f, .35f };
        public bool Valid => version == 1 && expressions != null && expressions.Length == 6
            && intensities != null && intensities.Length == 6;
        public string Expression(FacialEmotion emotion) => expressions[(int)emotion] ?? "";
        public float Intensity(FacialEmotion emotion) => intensities[(int)emotion];
        public static string Id(ExpressionCapability entry) => (entry.Custom ? "custom:" : "preset:") + entry.Name;
        public static bool CanAssign(ExpressionCapability entry) => entry != null && entry.Available && (entry.Custom
            || entry.Key.Equals(ExpressionKey.Happy) || entry.Key.Equals(ExpressionKey.Sad)
            || entry.Key.Equals(ExpressionKey.Angry) || entry.Key.Equals(ExpressionKey.Surprised)
            || entry.Key.Equals(ExpressionKey.Relaxed));
        public ExpressionCapability Resolve(FacialEmotion emotion, ExpressionCatalog catalog)
        {
            string id = Expression(emotion);
            foreach (var entry in catalog.Entries)
            { if (CanAssign(entry) && Id(entry) == id) { return entry; } }
            return null;
        }
        public void Assign(FacialEmotion emotion, ExpressionCapability entry, float intensity)
        {
            if ((int)emotion < 0 || (int)emotion >= 6) { throw new ArgumentOutOfRangeException(nameof(emotion)); }
            if (entry != null && !CanAssign(entry)) { throw new ArgumentException("La expresión no puede asignarse a una emoción."); }
            if (float.IsNaN(intensity) || float.IsInfinity(intensity)) { throw new ArgumentException("Intensidad no válida."); }
            expressions[(int)emotion] = entry == null ? "" : Id(entry);
            intensities[(int)emotion] = entry != null && entry.Binary ? (intensity > 0 ? 1 : 0) : Mathf.Clamp01(intensity);
        }
        public bool HasValidValues()
        {
            if (!Valid) { return false; }
            foreach (float value in intensities)
            { if (float.IsNaN(value) || float.IsInfinity(value) || value < 0 || value > 1) { return false; } }
            return true;
        }
        public FacialProfile Copy() => JsonUtility.FromJson<FacialProfile>(JsonUtility.ToJson(this));
        public static FacialProfile Parse(string json)
        {
            var profile = new FacialProfile { version = 0, expressions = null, intensities = null };
            JsonUtility.FromJsonOverwrite(json, profile);
            return profile;
        }
        public static FacialProfile Defaults(ExpressionCatalog catalog)
        {
            var profile = new FacialProfile();
            var keys = new[] { ExpressionKey.Happy, ExpressionKey.Sad, ExpressionKey.Angry, ExpressionKey.Surprised, ExpressionKey.Relaxed };
            for (int i = 0; i < keys.Length; i++)
            {
                foreach (var entry in catalog.Entries)
                { if (!entry.Custom && entry.Available && entry.Key.Equals(keys[i])) { profile.Assign((FacialEmotion)i, entry, profile.intensities[i]); break; } }
            }
            return profile;
        }
    }
}
