using System;
using System.IO;
using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Core;
using NUnit.Framework;
using UniGLTF;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class ExpressionCatalogTests
    {
        [TestCase(0, 1f, true)]
        [TestCase(0, 0f, false)]
        [TestCase(0, float.NaN, false)]
        [TestCase(1, 1f, false)]
        [TestCase(2, 1f, false)]
        [TestCase(-1, 1f, false)]
        public void AvailabilityRequiresAValidNonzeroDeformation(int index, float weight, bool expected)
        {
            var root = new GameObject("Catalog test");
            var model = root.AddComponent<Vrm10Instance>();
            model.UpdateType = Vrm10Instance.UpdateTypes.None;
            var avatar = ScriptableObject.CreateInstance<VRM10Object>(); model.Vrm = avatar;
            var clip = ScriptableObject.CreateInstance<VRM10Expression>(); avatar.Expression.Happy = clip;
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            mesh.AddBlendShapeFrame("Effective", 100, new[] { Vector3.up * 0.01f, Vector3.zero, Vector3.zero }, null, null);
            mesh.AddBlendShapeFrame("Empty", 100, new Vector3[3], null, null);
            root.AddComponent<SkinnedMeshRenderer>().sharedMesh = mesh;
            clip.MorphTargetBindings = new[] { new MorphTargetBinding { RelativePath = "", Index = index, Weight = weight } };
            try { Assert.That(ExpressionCatalog.Build(model).Entries.Single().Available, Is.EqualTo(expected)); }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(mesh); UnityEngine.Object.DestroyImmediate(clip); UnityEngine.Object.DestroyImmediate(avatar); }
        }

        [TestCase(false, false)]
        [TestCase(true, true)]
        public void MaterialOnlyExpressionMustChangeAnExistingProperty(bool change, bool expected)
        {
            var root = new GameObject("Material test");
            var model = root.AddComponent<Vrm10Instance>(); model.UpdateType = Vrm10Instance.UpdateTypes.None;
            var avatar = ScriptableObject.CreateInstance<VRM10Object>(); model.Vrm = avatar;
            var clip = ScriptableObject.CreateInstance<VRM10Expression>(); clip.name = "Material gesture"; avatar.Expression.CustomClips.Add(clip);
            var material = new Material(Shader.Find("Standard")) { name = "Face", color = Color.white };
            root.AddComponent<MeshRenderer>().sharedMaterial = material;
            clip.MaterialColorBindings = new[] { new MaterialColorBinding { MaterialName = "Face", BindType = UniGLTF.Extensions.VRMC_vrm.MaterialColorType.color, TargetValue = change ? Vector4.zero : Vector4.one } };
            try
            {
                var entry = ExpressionCatalog.Build(model).Entries.Single();
                Assert.That(entry.Available, Is.EqualTo(expected)); Assert.That(entry.Custom, Is.True);
                clip.MaterialColorBindings[0].MaterialName = "Missing";
                Assert.That(ExpressionCatalog.Build(model).AvailableCount, Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(material); UnityEngine.Object.DestroyImmediate(clip); UnityEngine.Object.DestroyImmediate(avatar); }
        }

        [TestCase("vivian", 12, 0)]
        [TestCase("jufufu", 16, 3)]
        [TestCase("zhao", 15, 2)]
        [TestCase("janedoe", 0, 0)]
        [TestCase("cissia", 14, 0)]
        [TestCase("yidhari", 14, 1)]
        public void LocalModelMatchesAuditAndPreviewRestoresWeights(string name, int available, int customs)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../" + name + ".vrm"));
            if (!File.Exists(path)) { Assert.Ignore("Requiere el VRM local " + name); }
            Vrm10Instance model = null;
            try
            {
                model = Vrm10.LoadPathAsync(path, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                    showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
                model.UpdateType = Vrm10Instance.UpdateTypes.None;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var catalog = ExpressionCatalog.Build(model); timer.Stop();
                Debug.Log($"Expression scan {name}: {timer.ElapsedMilliseconds} ms; {catalog.AvailableCount} available.");
                Assert.That(catalog.AvailableCount, Is.EqualTo(available)); Assert.That(catalog.CustomCount, Is.EqualTo(customs));
                var compatibility = new FacialCompatibility(model);
                var profile = FacialProfile.Defaults(catalog);
                Assert.That(profile.Expression(FacialEmotion.Playful), Is.Empty, "Never guess a custom emotion.");
                if (name == "vivian") { Assert.That(profile.Resolve(FacialEmotion.Surprised, catalog), Is.Null); }
                if (name == "janedoe") { Assert.That(profile.Resolve(FacialEmotion.Happy, catalog), Is.Null); }
                foreach (var entry in catalog.Entries.Where(FacialProfile.CanAssign))
                {
                    var mapped = new FacialProfile();
                    mapped.Assign(FacialEmotion.Happy, entry, .4f);
                    mapped.Assign(FacialEmotion.Relaxed, entry, .7f);
                    var restored = FacialProfile.Parse(JsonUtility.ToJson(mapped));
                    Assert.That(restored.Resolve(FacialEmotion.Happy, catalog), Is.SameAs(entry));
                    Assert.That(restored.Resolve(FacialEmotion.Happy, ExpressionCatalog.Empty), Is.Null);
                    var player = new FacialEmotionPlayer(model, restored, catalog, compatibility);
                    player.Tick(10, 1, 1, 0);
                    Assert.That(model.Runtime.Expression.GetWeight(entry.Key), Is.EqualTo(entry.Binary ? 1 : .7f).Within(.001f), "Shared mappings must use max, not overwrite or add.");
                    if (name == "cissia" && entry.Key.Equals(ExpressionKey.Happy))
                    { Assert.That(player.AllowBlink, Is.False, "Cissia smile must not add procedural blink on overlapping vertices."); }
                    player.Clear();
                    Assert.That(player.AllowBlink, Is.True); Assert.That(player.HeadLookMultiplier, Is.EqualTo(1));
                    Assert.That(model.Runtime.Expression.GetWeight(entry.Key), Is.Zero, "Replacing or clearing a profile must release owned keys.");
                }
                if (name == "jufufu")
                {
                    var speaker = new FacialEmotionPlayer(model, profile, catalog, compatibility);
                    speaker.Tick(.04f, 0, 0, 0);
                    speaker.SetMouth(.55f);
                    Assert.That(model.Runtime.Expression.GetWeight(ExpressionKey.Aa), Is.EqualTo(.55f).Within(.001f));
                    speaker.SetMouth(0);
                    Assert.Zero(model.Runtime.Expression.GetWeight(ExpressionKey.Aa));
                    speaker.SetMouth(.5f);
                    speaker.Clear();
                    Assert.Zero(model.Runtime.Expression.GetWeight(ExpressionKey.Aa));
                }
                var happyEntry = profile.Resolve(FacialEmotion.Happy, catalog);
                var surpriseEntry = profile.Resolve(FacialEmotion.Surprised, catalog);
                if (happyEntry != null && surpriseEntry != null && compatibility.Overlap(happyEntry.Key, surpriseEntry.Key))
                {
                    var player = new FacialEmotionPlayer(model, profile, catalog, compatibility);
                    player.Tick(1, 1, 0, 0);
                    for (int frame = 0; frame < 60; frame++)
                    {
                        player.Tick(.05f, 1, 0, 1);
                        Assert.That(model.Runtime.Expression.GetWeight(happyEntry.Key) > .001f
                            && model.Runtime.Expression.GetWeight(surpriseEntry.Key) > .001f, Is.False, "Conflicting expressions must leave before the next enters.");
                    }
                    Assert.That(model.Runtime.Expression.GetWeight(surpriseEntry.Key), Is.GreaterThan(.1f));
                    player.Clear();
                }
                var pat = new HeadPatReaction(catalog.Entries);
                var patPlayer = new FacialEmotionPlayer(model, profile, catalog, compatibility);
                string profileBefore = JsonUtility.ToJson(profile);
                for (int i = 0; i < 4; i++)
                {
                    if (!pat.TryBegin(i * 5, i % 2 == 0 ? .1f : .9f, out var selected)) { continue; }
                    if (name == "zhao" && i % 2 == 1) { Assert.That(selected.Key.Name, Is.EqualTo("XD")); }
                    patPlayer.SetReaction(selected, .75f);
                    patPlayer.Tick(10, 0, 0, 0, 1);
                    Assert.That(model.Runtime.Expression.GetWeight(selected.Key), Is.EqualTo(.75f).Within(.001f));
                    patPlayer.Tick(10, 0, 0, 0, 0);
                    Assert.That(model.Runtime.Expression.GetWeight(selected.Key), Is.Zero);
                }
                patPlayer.Clear();
                Assert.That(JsonUtility.ToJson(profile), Is.EqualTo(profileBefore));
                var view = new ExpressionSettingsView(); view.Bind(catalog, 7);
                var preview = new ExpressionPreview(model, catalog);
                if (available == 0)
                {
                    Assert.That(view.Selected, Is.Null); Assert.That(preview.Begin(0, 1), Is.False); return;
                }
                var original = model.Runtime.Expression.GetWeights().Keys.ToDictionary(key => key, key => 0.17f);
                foreach (var pair in original) { model.Runtime.Expression.SetWeight(pair.Key, pair.Value); }
                model.Runtime.LookAt.SetYawPitchManually(12, -7);
                for (int i = 0; i < catalog.Entries.Count; i++)
                {
                    if (!catalog.Entries[i].Available) { continue; }
                    Assert.That(preview.Begin(i, 0.35f), Is.True);
                    preview.Apply(); model.Runtime.Process();
                    Assert.That(model.Runtime.Expression.ActualWeights[catalog.Entries[i].Key], Is.EqualTo(0.35f).Within(0.001f), catalog.Entries[i].Name);
                    if (!catalog.Entries[i].Key.Equals(ExpressionKey.Blink))
                    { Assert.That(model.Runtime.Expression.ActualWeights[ExpressionKey.Blink], Is.Zero, "Preview must isolate blink, including Cissia happy."); }
                }
                preview.Stop(); model.Runtime.Process();
                Assert.That(preview.Active, Is.False);
                foreach (var pair in original) { Assert.That(model.Runtime.Expression.GetWeight(pair.Key), Is.EqualTo(pair.Value)); }
                Assert.That(model.Runtime.LookAt.Yaw, Is.EqualTo(12)); Assert.That(model.Runtime.LookAt.Pitch, Is.EqualTo(-7));
                preview.Stop();
                view.Bind(ExpressionCatalog.Empty, 8);
                Assert.That(view.Selected, Is.Null); Assert.That(view.Previewing, Is.False); Assert.That(view.Revision, Is.EqualTo(8));
            }
            finally { if (model != null) { UnityEngine.Object.DestroyImmediate(model.gameObject); } }
        }
    }
}
