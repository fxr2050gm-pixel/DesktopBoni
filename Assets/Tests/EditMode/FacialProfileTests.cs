using System;
using System.IO;
using DesktopBoni.Character;
using DesktopBoni.Config;
using NUnit.Framework;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class FacialProfileTests
    {
        private string folder;
        private static readonly string Identity = new string('a', 64);
        private static ExpressionCapability Happy => new ExpressionCapability(ExpressionKey.Happy, false, false, 1, 0);
        [SetUp] public void SetUp()
        {
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Verification/FacialProfileTests", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(folder);
        }
        [TearDown] public void TearDown() { Directory.Delete(folder, true); }

        [Test] public void RenamingOrMovingIdenticalModelKeepsIdentity()
        {
            string first = Path.Combine(folder, "first.vrm"), renamed = Path.Combine(folder, "renamed.vrm");
            File.WriteAllBytes(first, new byte[] { 1, 2, 3 });
            string identity = FacialProfileStore.Identify(first);
            File.Move(first, renamed);
            Assert.That(FacialProfileStore.Identify(renamed), Is.EqualTo(identity));
            File.WriteAllBytes(renamed, new byte[] { 1, 2, 4 });
            Assert.That(FacialProfileStore.Identify(renamed), Is.Not.EqualTo(identity));
        }
        [Test] public void AssignmentsPersistAcrossRestartAndStaySeparatePerModel()
        {
            var profile = new FacialProfile(); profile.Assign(FacialEmotion.Playful, Happy, .42f);
            var store = new FacialProfileStore(folder, Identity);
            Assert.That(store.Save(profile, out var error), Is.True, error);
            var restored = new FacialProfileStore(folder, Identity).Load(ExpressionCatalog.Empty, out error);
            Assert.That(error, Is.Null);
            Assert.That(restored.Expression(FacialEmotion.Playful), Is.EqualTo(FacialProfile.Id(Happy)));
            Assert.That(restored.Intensity(FacialEmotion.Playful), Is.EqualTo(.42f));
            var other = new FacialProfileStore(folder, new string('b', 64)).Load(ExpressionCatalog.Empty, out error);
            Assert.That(other.Expression(FacialEmotion.Playful), Is.Empty);
            restored.Assign(FacialEmotion.Playful, null, 0);
            Assert.That(store.Save(restored, out error), Is.True, error);
            Assert.That(store.Load(ExpressionCatalog.Empty, out error).Expression(FacialEmotion.Playful), Is.Empty);
        }
        [TestCase("{}")]
        [TestCase("{\"version\":1}")]
        [TestCase("not json")]
        [TestCase("{\"version\":2,\"expressions\":[\"\",\"\",\"\",\"\",\"\",\"\"],\"intensities\":[0,0,0,0,0,0]}")]
        public void InvalidOrFutureProfileIsNotOverwritten(string json)
        {
            string path = Path.Combine(folder, Identity + ".json"); File.WriteAllText(path, json);
            var store = new FacialProfileStore(folder, Identity);
            var profile = store.Load(ExpressionCatalog.Empty, out var error);
            Assert.That(error, Is.Not.Null);
            Assert.That(profile.Expression(FacialEmotion.Happy), Is.Empty);
            Assert.That(store.Save(new FacialProfile(), out error), Is.False);
            Assert.That(File.ReadAllText(path), Is.EqualTo(json));
        }
        [Test] public void MissingOrProceduralExpressionsCannotBeAssigned()
        {
            var profile = new FacialProfile();
            Assert.Throws<ArgumentException>(() => profile.Assign(FacialEmotion.Happy,
                new ExpressionCapability(ExpressionKey.Happy, false, false, 0, 0), 1));
            Assert.Throws<ArgumentException>(() => profile.Assign(FacialEmotion.Happy,
                new ExpressionCapability(ExpressionKey.Blink, false, false, 1, 0), 1));
            Assert.Throws<ArgumentException>(() => profile.Assign(FacialEmotion.Happy, Happy, float.NaN));
        }
        [Test] public void BinaryAssignmentsUseOnOffAndCopyDoesNotMutateOriginal()
        {
            var profile = new FacialProfile();
            profile.Assign(FacialEmotion.Happy, new ExpressionCapability(ExpressionKey.Happy, false, true, 1, 0), .35f);
            Assert.That(profile.Intensity(FacialEmotion.Happy), Is.EqualTo(1));
            var copy = profile.Copy(); copy.Assign(FacialEmotion.Happy, null, 0);
            Assert.That(profile.Expression(FacialEmotion.Happy), Is.Not.Empty);
            Assert.That(copy.Expression(FacialEmotion.Happy), Is.Empty);
        }
    }
}
