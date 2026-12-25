using System.Collections.Generic;
using UniGLTF.Extensions.VRMC_vrm;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Character
{
    // Conservative spatial overlap, computed once per loaded avatar, never from expression names.
    public sealed class FacialCompatibility
    {
        private readonly Dictionary<(ExpressionKey, ExpressionKey), bool> overlaps = new Dictionary<(ExpressionKey, ExpressionKey), bool>();
        private readonly Dictionary<ExpressionKey, VRM10Expression> clips = new Dictionary<ExpressionKey, VRM10Expression>();
        public FacialCompatibility(Vrm10Instance model)
        {
            var regions = new Dictionary<ExpressionKey, Dictionary<string, HashSet<int>>>();
            var uncertain = new HashSet<ExpressionKey>();
            var shapes = new Dictionary<(Mesh, int), int[]>();
            foreach (var pair in model.Vrm.Expression.Clips)
            {
                ExpressionKey key = model.Vrm.Expression.CreateKey(pair.Clip);
                clips[key] = pair.Clip;
                var affected = new Dictionary<string, HashSet<int>>(); regions[key] = affected;
                foreach (var binding in pair.Clip.MorphTargetBindings)
                {
                    if (binding.Weight <= 0 || float.IsNaN(binding.Weight)) { continue; }
                    string path = binding.RelativePath ?? "";
                    Transform node = path.Length == 0 ? model.transform : model.transform.Find(path);
                    Mesh mesh = node != null ? node.GetComponent<SkinnedMeshRenderer>()?.sharedMesh : null;
                    if (mesh == null || binding.Index < 0 || binding.Index >= mesh.blendShapeCount) { continue; }
                    if (!mesh.isReadable) { uncertain.Add(key); continue; }
                    if (!shapes.TryGetValue((mesh, binding.Index), out int[] indices))
                    {
                        var vertices = new HashSet<int>();
                        var positions = new Vector3[mesh.vertexCount];
                        var normals = new Vector3[mesh.vertexCount];
                        var tangents = new Vector3[mesh.vertexCount];
                        for (int frame = 0; frame < mesh.GetBlendShapeFrameCount(binding.Index); frame++)
                        {
                            mesh.GetBlendShapeFrameVertices(binding.Index, frame, positions, normals, tangents);
                            for (int i = 0; i < positions.Length; i++)
                            { if (positions[i].sqrMagnitude > 1e-12f || normals[i].sqrMagnitude > 1e-12f || tangents[i].sqrMagnitude > 1e-12f) { vertices.Add(i); } }
                        }
                        indices = new int[vertices.Count]; vertices.CopyTo(indices); shapes[(mesh, binding.Index)] = indices;
                    }
                    string region = "mesh:" + path;
                    if (!affected.TryGetValue(region, out var set)) { set = new HashSet<int>(); affected.Add(region, set); }
                    set.UnionWith(indices);
                }
                foreach (var binding in pair.Clip.MaterialColorBindings)
                { affected["color:" + binding.MaterialName + ":" + binding.BindType] = new HashSet<int> { 0 }; }
                foreach (var binding in pair.Clip.MaterialUVBindings)
                { affected["uv:" + binding.MaterialName] = new HashSet<int> { 0 }; }
            }
            foreach (var first in regions)
            {
                foreach (var second in regions)
                {
                    bool conflict = uncertain.Contains(first.Key) || uncertain.Contains(second.Key);
                    foreach (var region in first.Value)
                    { if (second.Value.TryGetValue(region.Key, out var other) && region.Value.Overlaps(other)) { conflict = true; break; } }
                    overlaps[(first.Key, second.Key)] = conflict;
                }
            }
        }
        public bool Overlap(ExpressionKey a, ExpressionKey b) => overlaps.TryGetValue((a, b), out bool conflict) && conflict;
        public float HeadLookMultiplier(ExpressionKey key, float weight)
        {
            if (!clips.TryGetValue(key, out var clip)) { return 1; }
            if (clip.OverrideLookAt == ExpressionOverrideType.block) { return weight > 0 ? 0 : 1; }
            return clip.OverrideLookAt == ExpressionOverrideType.blend ? 1 - Mathf.Clamp01(weight) : 1;
        }
    }
}
