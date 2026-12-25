using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DesktopBoni.Config
{
    [Serializable]
    public sealed class CompanionPreferences
    {
        internal const int RecentModelLimit = 3;
        private static readonly char[] InvalidPathCharacters = Path.GetInvalidPathChars();
        [SerializeField] private int version = 1;
        [SerializeField] private bool walkingPaused;
        [SerializeField] private bool alwaysOnTop = true;
        [SerializeField] private string modelPath = "";
        [SerializeField] private string[] recentModelPaths = Array.Empty<string>();
        [SerializeField] private float characterScale = 1;
        [SerializeField] private float walkSpeed = 80;
        [SerializeField] private int idleFps = 24;
        [SerializeField] private int activeFps = 30;
        [SerializeField] private bool smoothEdges = true;
        [SerializeField] private bool blinkEnabled = true;
        [SerializeField] private bool gazeEnabled = true;
        [SerializeField] private bool expressionsEnabled = true;
        [SerializeField] private bool autonomyEnabled = true;
        [SerializeField] private bool spontaneousDialogueEnabled = true;
        [SerializeField] private int voiceKey;
        // Zero attenuation preserves the original loudness for existing settings.
        [SerializeField] private int speechAttenuation;
        public int SpeechVolume => 100 - Mathf.Clamp(speechAttenuation, 0, 100);
        public int VoiceKey => VoiceShortcut.Validate(voiceKey);
        [SerializeField] private AnimationAssignments animations = new AnimationAssignments();
        public int Version => version;
        public bool WalkingPaused => walkingPaused;
        public bool AlwaysOnTop => alwaysOnTop;
        public string ModelPath => modelPath ?? "";
        public IReadOnlyList<string> RecentModelPaths => recentModelPaths;
        public float CharacterScale => FiniteClamp(characterScale, 0.6f, 1.2f, 1);
        public float WalkSpeed => FiniteClamp(walkSpeed, 20, 160, 80);
        public int IdleFps => Mathf.Clamp(idleFps, 10, 24);
        public int ActiveFps => Mathf.Clamp(activeFps, Mathf.Max(15, IdleFps), 30);
        public bool SmoothEdges => smoothEdges;
        public bool BlinkEnabled => blinkEnabled;
        public bool GazeEnabled => gazeEnabled;
        public bool ExpressionsEnabled => expressionsEnabled;
        public bool AutonomyEnabled => autonomyEnabled;
        public bool SpontaneousDialogueEnabled => spontaneousDialogueEnabled;
        public AnimationAssignments Animations { get { if (animations == null) { animations = new AnimationAssignments(); } return animations; } }

        public CompanionPreferences() { }
        public CompanionPreferences(bool pauseWalking, bool pinWindow, string localModel = "", float scale = 1,
            float speed = 80, int restingFps = 24, int movingFps = 30, bool antialiasing = true,
            bool blinking = true, bool gaze = true, bool expressions = true, bool autonomy = true,
            AnimationAssignments animationChoices = null, bool spontaneousDialogue = true)
        {
            walkingPaused = pauseWalking;
            alwaysOnTop = pinWindow;
            modelPath = localModel ?? "";
            characterScale = scale;
            walkSpeed = speed;
            idleFps = restingFps;
            activeFps = movingFps;
            smoothEdges = antialiasing;
            blinkEnabled = blinking; gazeEnabled = gaze; expressionsEnabled = expressions; autonomyEnabled = autonomy;
            spontaneousDialogueEnabled = spontaneousDialogue;
            animations = animationChoices ?? new AnimationAssignments();
        }

        private static float FiniteClamp(float value, float min, float max, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);

        public CompanionPreferences WithLoadedModel(string path, string previousPath)
        {
            var updated = With(model: path);
            updated.NormalizeRecentModels(previousPath);
            return updated;
        }

        public CompanionPreferences WithoutRecentModel(string path)
        {
            string[] remaining = Array.FindAll(recentModelPaths,
                recent => !string.Equals(recent, path, StringComparison.OrdinalIgnoreCase));
            if (remaining.Length == recentModelPaths.Length) { return this; }
            var updated = With();
            updated.recentModelPaths = remaining;
            return updated;
        }

        internal void NormalizeRecentModels(string previousPath = null)
        {
            var recent = new List<string>(RecentModelLimit);
            Add(previousPath);
            if (recentModelPaths != null)
            {
                foreach (string path in recentModelPaths)
                {
                    if (recent.Count == RecentModelLimit) { break; }
                    Add(path);
                }
            }
            recentModelPaths = recent.ToArray();

            void Add(string path)
            {
                const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".vrm", comparison)
                    || path.IndexOfAny(InvalidPathCharacters) >= 0 || string.Equals(path, ModelPath, comparison)) { return; }
                foreach (string existing in recent)
                { if (string.Equals(existing, path, comparison)) { return; } }
                recent.Add(path);
            }
        }

        public CompanionPreferences With(bool? pause = null, bool? pin = null, string model = null, float? scale = null,
            float? speed = null, int? restingFps = null, int? movingFps = null, bool? antialiasing = null,
            bool? blinking = null, bool? gaze = null, bool? expressions = null, bool? autonomy = null,
            AnimationAssignments animationChoices = null, bool? spontaneousDialogue = null, int? shortcut = null, int? speechVolume = null) =>
            new CompanionPreferences(pause ?? WalkingPaused, pin ?? AlwaysOnTop, model ?? ModelPath,
                scale ?? CharacterScale, speed ?? WalkSpeed, restingFps ?? IdleFps, movingFps ?? ActiveFps, antialiasing ?? SmoothEdges,
                blinking ?? BlinkEnabled, gaze ?? GazeEnabled, expressions ?? ExpressionsEnabled, autonomy ?? AutonomyEnabled,
                animationChoices ?? Animations, spontaneousDialogue ?? SpontaneousDialogueEnabled)
            { recentModelPaths = this.recentModelPaths, voiceKey = VoiceShortcut.Validate(shortcut ?? VoiceKey),
              speechAttenuation = 100 - Mathf.Clamp(speechVolume ?? SpeechVolume, 0, 100) };
    }
}
