using System;
using System.Collections.Generic;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Character
{
    // Build once on import. Mesh buffers and lookup maps are released after this scan.
    public sealed class ExpressionCatalog
    {
        public static readonly ExpressionCatalog Empty = new ExpressionCatalog(Array.Empty<ExpressionCapability>());
        public IReadOnlyList<ExpressionCapability> Entries { get; }
        public int AvailableCount { get; }
        public int CustomCount { get; }
        public string Summary { get; }
        private ExpressionCatalog(ExpressionCapability[] entries)
        {
            Entries = Array.AsReadOnly(entries);
            foreach (var entry in entries)
            {
                if (!entry.Available) { continue; }
                AvailableCount++; if (entry.Custom) { CustomCount++; }
            }
            Summary = AvailableCount + " disponibles · " + CustomCount + " personalizadas\n"
                + (entries.Length - AvailableCount) + " sin vínculos efectivos";
        }

        public static ExpressionCatalog Build(Vrm10Instance model)
        {
            if (model == null || model.Vrm == null) { return Empty; }
            var effective = new Dictionary<Mesh, bool[]>();
            var materials = new List<Material>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer)) { continue; }
                foreach (var material in renderer.sharedMaterials)
                { if (material != null && !materials.Contains(material)) { materials.Add(material); } }
            }
            var entries = new List<ExpressionCapability>();
            foreach (var pair in model.Vrm.Expression.Clips)
            {
                var clip = pair.Clip;
                int morphs = 0, materialCount = 0;
                foreach (var binding in clip.MorphTargetBindings)
                {
                    if (!Finite(binding.Weight) || binding.Weight <= 0 || binding.Weight > 1) { continue; }
                    Transform node = string.IsNullOrEmpty(binding.RelativePath) ? model.transform : model.transform.Find(binding.RelativePath);
                    var renderer = node != null ? node.GetComponent<SkinnedMeshRenderer>() : null;
                    Mesh mesh = renderer != null ? renderer.sharedMesh : null;
                    if (mesh == null || binding.Index < 0 || binding.Index >= mesh.blendShapeCount) { continue; }
                    if (!effective.TryGetValue(mesh, out bool[] shapes))
                    { shapes = ScanMesh(mesh); effective.Add(mesh, shapes); }
                    if (shapes[binding.Index]) { morphs++; }
                }
                foreach (var binding in clip.MaterialColorBindings)
                {
                    string property = ColorProperty(binding.BindType.ToString());
                    if (property == null || !Finite(binding.TargetValue)) { continue; }
                    foreach (var material in materials)
                    {
                        if (material.name == binding.MaterialName && material.HasProperty(property)
                            && (material.GetVector(property) - binding.TargetValue).sqrMagnitude > 0.000000000001f)
                        { materialCount++; break; }
                    }
                }
                foreach (var binding in clip.MaterialUVBindings)
                {
                    if (!Finite(binding.ScalingOffset)) { continue; }
                    foreach (var material in materials)
                    {
                        if (material.name != binding.MaterialName || !material.HasProperty("_MainTex")) { continue; }
                        Vector2 scale = material.mainTextureScale, offset = material.mainTextureOffset;
                        if ((new Vector4(scale.x, scale.y, offset.x, offset.y) - binding.ScalingOffset).sqrMagnitude > 0.000000000001f)
                        { materialCount++; break; }
                    }
                }
                entries.Add(new ExpressionCapability(model.Vrm.Expression.CreateKey(clip), pair.Preset == ExpressionPreset.custom,
                    clip.IsBinary, morphs, materialCount));
            }
            return new ExpressionCatalog(entries.ToArray());
        }

        private static bool[] ScanMesh(Mesh mesh)
        {
            var result = new bool[mesh.blendShapeCount];
            if (!mesh.isReadable) { return result; }
            var positions = new Vector3[mesh.vertexCount];
            var normals = new Vector3[mesh.vertexCount];
            var tangents = new Vector3[mesh.vertexCount];
            for (int shape = 0; shape < result.Length; shape++)
            {
                for (int frame = 0; frame < mesh.GetBlendShapeFrameCount(shape) && !result[shape]; frame++)
                {
                    float weight = mesh.GetBlendShapeFrameWeight(shape, frame);
                    if (!Finite(weight) || weight <= 0) { continue; }
                    mesh.GetBlendShapeFrameVertices(shape, frame, positions, normals, tangents);
                    for (int vertex = 0; vertex < positions.Length; vertex++)
                    {
                        if (Nonzero(positions[vertex]) || Nonzero(normals[vertex]) || Nonzero(tangents[vertex]))
                        { result[shape] = true; break; }
                    }
                }
            }
            return result;
        }
        private static bool Nonzero(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z) && value.sqrMagnitude > 0.000000000001f;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector4 value) => Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w);
        private static string ColorProperty(string type)
        {
            switch (type)
            {
                case "color": return "_Color";
                case "emissionColor": return "_EmissionColor";
                case "shadeColor": return "_ShadeColor";
                case "rimColor": return "_RimColor";
                case "outlineColor": return "_OutlineColor";
                case "matcapColor": return "_MatcapColor";
                default: return null;
            }
        }
    }
}
