using DesktopBoni.Character;
using NUnit.Framework;
using UniGLTF.Extensions.VRMC_vrm;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class FacialCompatibilityTests
    {
        [Test]
        public void DifferentBlendShapeIndicesMayConflictButSeparateVerticesRemainIndependent()
        {
            var root = new GameObject("Facial regions test");
            var model = root.AddComponent<Vrm10Instance>(); model.UpdateType = Vrm10Instance.UpdateTypes.None;
            var avatar = ScriptableObject.CreateInstance<VRM10Object>(); model.Vrm = avatar;
            var happy = ScriptableObject.CreateInstance<VRM10Expression>();
            var blink = ScriptableObject.CreateInstance<VRM10Expression>();
            var relaxed = ScriptableObject.CreateInstance<VRM10Expression>();
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            try
            {
                mesh.AddBlendShapeFrame("one", 100, new[] { Vector3.up, Vector3.zero, Vector3.zero }, null, null);
                mesh.AddBlendShapeFrame("two", 100, new[] { Vector3.right, Vector3.zero, Vector3.zero }, null, null);
                mesh.AddBlendShapeFrame("three", 100, new[] { Vector3.zero, Vector3.up, Vector3.zero }, null, null);
                root.AddComponent<SkinnedMeshRenderer>().sharedMesh = mesh;
                happy.MorphTargetBindings = new[] { new MorphTargetBinding { RelativePath = "", Index = 0, Weight = 1 } };
                blink.MorphTargetBindings = new[] { new MorphTargetBinding { RelativePath = "", Index = 1, Weight = 1 } };
                relaxed.MorphTargetBindings = new[] { new MorphTargetBinding { RelativePath = "", Index = 2, Weight = 1 } };
                avatar.Expression.Happy = happy; avatar.Expression.Blink = blink; avatar.Expression.Relaxed = relaxed;
                var rules = new FacialCompatibility(model);
                Assert.That(rules.Overlap(ExpressionKey.Happy, ExpressionKey.Blink), Is.True);
                Assert.That(rules.Overlap(ExpressionKey.Relaxed, ExpressionKey.Blink), Is.False);
                Assert.That(rules.Overlap(ExpressionKey.Happy, ExpressionKey.Relaxed), Is.False);
                happy.OverrideLookAt = ExpressionOverrideType.block;
                Assert.That(rules.HeadLookMultiplier(ExpressionKey.Happy, .01f), Is.Zero);
                Assert.That(rules.HeadLookMultiplier(ExpressionKey.Happy, 0), Is.EqualTo(1));
                happy.OverrideLookAt = ExpressionOverrideType.blend;
                Assert.That(rules.HeadLookMultiplier(ExpressionKey.Happy, .35f), Is.EqualTo(.65f).Within(.001f));
                happy.OverrideLookAt = ExpressionOverrideType.none;
                Assert.That(rules.HeadLookMultiplier(ExpressionKey.Happy, 1), Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(root); Object.DestroyImmediate(mesh); Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(happy); Object.DestroyImmediate(blink); Object.DestroyImmediate(relaxed);
            }
        }
    }
}
