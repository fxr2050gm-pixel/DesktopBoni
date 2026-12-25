using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Character
{
    // Resolve keys when the profile changes; no lookup or allocation in the frame loop.
    public sealed class FacialEmotionPlayer
    {
        private readonly ExpressionCapability[] entries = new ExpressionCapability[7];
        private readonly float[] weights = new float[7];
        private readonly float[] targets = new float[7];
        private readonly bool[,] conflicts = new bool[7, 7];
        private readonly bool[] blinkConflicts = new bool[7], lookConflicts = new bool[7];
        private static readonly ExpressionKey MouthKey = ExpressionKey.Aa;
        private readonly bool[] mouthConflicts = new bool[7];
        private readonly bool hasMouth;
        private float mouthRoom = 1, mouthWeight;
        private readonly FacialCompatibility compatibility;
        private static readonly int[] Priority = { 3, 6, 0, 4, 1, 2, 5 };
        public bool AllowBlink { get; private set; } = true;
        public float EyeLookMultiplier { get; private set; } = 1;
        public float HeadLookMultiplier { get; private set; } = 1;
        private readonly Vrm10Instance model;
        private readonly FacialProfile profile;
        public FacialEmotionPlayer(Vrm10Instance model, FacialProfile profile, ExpressionCatalog catalog, FacialCompatibility rules = null)
        {
            this.model = model; this.profile = profile;
            foreach (var entry in catalog.Entries)
            {
                if (entry.Key.Equals(MouthKey)) { hasMouth = entry.MorphBindings > 0 && !entry.Binary; break; }
            }
            compatibility = rules ?? new FacialCompatibility(model);
            for (int i = 0; i < 6; i++) { entries[i] = profile.Resolve((FacialEmotion)i, catalog); }
            RefreshConflicts();
        }
        private float reactionIntensity;
        public void SetReaction(ExpressionCapability entry, float intensity)
        {
            if (entries[6] != null) { model.Runtime.Expression.SetWeight(entries[6].Key, 0); }
            weights[6] = 0; entries[6] = entry; reactionIntensity = entry != null && entry.Binary ? 1 : Mathf.Clamp01(intensity);
            RefreshConflicts();
        }
        private void RefreshConflicts()
        {
            for (int i = 0; i < 7; i++)
            {
                if (entries[i] == null) { continue; }
                var key = entries[i].Key;
                mouthConflicts[i] = hasMouth && compatibility.Overlap(key, MouthKey);
                blinkConflicts[i] = compatibility.Overlap(key, ExpressionKey.Blink) || compatibility.Overlap(key, ExpressionKey.BlinkLeft) || compatibility.Overlap(key, ExpressionKey.BlinkRight);
                lookConflicts[i] = compatibility.Overlap(key, ExpressionKey.LookUp) || compatibility.Overlap(key, ExpressionKey.LookDown)
                    || compatibility.Overlap(key, ExpressionKey.LookLeft) || compatibility.Overlap(key, ExpressionKey.LookRight);
                for (int j = 0; j < 7; j++)
                { conflicts[i, j] = entries[j] != null && !key.Equals(entries[j].Key) && compatibility.Overlap(key, entries[j].Key); }
            }
        }
        public void Tick(float seconds, float happy, float relaxed, float surprised, float reaction = 0)
        {
            float blend = 1 - Mathf.Exp(-8 * seconds);
            for (int i = 0; i < 7; i++)
            {
                float target = i == (int)FacialEmotion.Happy ? happy : i == (int)FacialEmotion.Relaxed ? relaxed
                    : i == (int)FacialEmotion.Surprised ? surprised : i == 6 ? reaction : 0;
                targets[i] = entries[i] == null ? 0 : Mathf.Clamp01(target) * (i == 6 ? reactionIntensity : profile.Intensity((FacialEmotion)i));
            }
            for (int rank = 0; rank < Priority.Length; rank++)
            {
                int i = Priority[rank];
                if (targets[i] <= 0) { continue; }
                for (int lower = rank + 1; lower < Priority.Length; lower++)
                { if (conflicts[i, Priority[lower]]) { targets[Priority[lower]] = 0; } }
            }
            for (int i = 0; i < 7; i++)
            {
                float target = targets[i];
                for (int j = 0; j < 7; j++)
                { if (conflicts[i, j] && weights[j] > .001f) { target = 0; } }
                weights[i] = Mathf.Lerp(weights[i], target, blend);
                if (weights[i] < .001f && target == 0) { weights[i] = 0; }
            }
            mouthRoom = 1;
            AllowBlink = true; EyeLookMultiplier = HeadLookMultiplier = 1;
            for (int i = 0; i < 7; i++)
            {
                if (entries[i] == null) { continue; }
                bool duplicate = false;
                for (int j = 0; j < i; j++) { if (entries[j] != null && entries[j].Key.Equals(entries[i].Key)) { duplicate = true; break; } }
                if (duplicate) { continue; }
                float weight = weights[i];
                for (int j = 0; j < 7; j++)
                { if (entries[j] != null && entries[j].Key.Equals(entries[i].Key)) { weight = Mathf.Max(weight, weights[j]); } }
                if (entries[i].Binary) { weight = weight >= .5f ? 1 : 0; }
                model.Runtime.Expression.SetWeight(entries[i].Key, weight);
                if (mouthConflicts[i]) { mouthRoom = Mathf.Max(0, mouthRoom - weight); }
                if (weight > 0 && blinkConflicts[i]) { AllowBlink = false; }
                if (weight > 0 && lookConflicts[i]) { EyeLookMultiplier = 0; }
                HeadLookMultiplier -= 1 - compatibility.HeadLookMultiplier(entries[i].Key, weight);
            }
            HeadLookMultiplier = Mathf.Clamp01(HeadLookMultiplier);
        }
        public void SetMouth(float opening)
        {
            if (!hasMouth) { return; }
            float next = Mathf.Clamp01(opening) * mouthRoom;
            if (next == 0 && mouthWeight == 0) { return; }
            model.Runtime.Expression.SetWeight(MouthKey, next);
            mouthWeight = next;
        }
        public void Clear()
        {
            SetMouth(0);
            mouthRoom = 1;
            AllowBlink = true; EyeLookMultiplier = HeadLookMultiplier = 1;
            for (int i = 0; i < 7; i++)
            { if (entries[i] != null) { model.Runtime.Expression.SetWeight(entries[i].Key, 0); } weights[i] = 0; }
        }
    }
}
