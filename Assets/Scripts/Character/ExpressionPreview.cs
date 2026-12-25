using System.Collections.Generic;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Character
{
    // Exclusive, temporary ownership. Never edits expression assets or saves preferences.
    public sealed class ExpressionPreview
    {
        private readonly Vrm10Instance model;
        private readonly ExpressionCatalog catalog;
        private KeyValuePair<ExpressionKey, float>[] savedWeights;
        private LookAtInput savedLookAt;
        private VRM10ObjectLookAt.LookAtTargetTypes savedTargetType;
        private ExpressionCapability selected;
        private float weight;
        public bool Active { get; private set; }

        public ExpressionPreview(Vrm10Instance instance, ExpressionCatalog capabilities) { model = instance; catalog = capabilities; }
        public bool Begin(int index, float intensity)
        {
            if (model == null || index < 0 || index >= catalog.Entries.Count || !catalog.Entries[index].Available) { return false; }
            if (!Active)
            {
                var saved = new List<KeyValuePair<ExpressionKey, float>>();
                foreach (var pair in model.Runtime.Expression.GetWeights()) { saved.Add(pair); }
                savedWeights = saved.ToArray();
                savedLookAt = model.Runtime.LookAt.LookAtInput;
                savedTargetType = model.LookAtTargetType;
            }
            selected = catalog.Entries[index]; Active = true;
            SetIntensity(intensity); return true;
        }
        public void SetIntensity(float value)
        {
            weight = float.IsNaN(value) || float.IsInfinity(value) ? 0 : Mathf.Clamp01(value);
            if (selected != null && selected.Binary) { weight = weight >= 0.5f ? 1 : 0; }
            Apply();
        }
        public void Apply()
        {
            if (!Active || model == null) { return; }
            foreach (var pair in savedWeights) { model.Runtime.Expression.SetWeight(pair.Key, 0); }
            model.LookAtTargetType = VRM10ObjectLookAt.LookAtTargetTypes.YawPitchValue;
            model.Runtime.LookAt.SetYawPitchManually(0, 0);
            model.Runtime.Expression.SetWeight(selected.Key, weight);
            if (selected.Key.IsLookAt && model.Vrm.LookAt.LookAtType == UniGLTF.Extensions.VRMC_vrm.LookAtType.expression)
            {
                bool horizontal = selected.Key.Equals(ExpressionKey.LookLeft) || selected.Key.Equals(ExpressionKey.LookRight);
                bool negative = selected.Key.Equals(ExpressionKey.LookLeft) || selected.Key.Equals(ExpressionKey.LookDown);
                CurveMapper curve = horizontal ? model.Vrm.LookAt.HorizontalOuter
                    : negative ? model.Vrm.LookAt.VerticalDown : model.Vrm.LookAt.VerticalUp;
                float angle = curve.CurveYRangeDegree > 0 ? Mathf.Min(1, weight / curve.CurveYRangeDegree) * Mathf.Max(0.001f, curve.CurveXRangeDegree) : 0;
                angle *= negative ? -1 : 1;
                model.Runtime.LookAt.SetYawPitchManually(horizontal ? angle : 0, horizontal ? 0 : angle);
            }
        }
        public void Stop()
        {
            if (!Active) { return; }
            Active = false;
            if (model != null)
            {
                foreach (var pair in savedWeights) { model.Runtime.Expression.SetWeight(pair.Key, pair.Value); }
                model.Runtime.LookAt.LookAtInput = savedLookAt;
                model.LookAtTargetType = savedTargetType;
            }
            savedWeights = null; selected = null;
        }
    }
}
