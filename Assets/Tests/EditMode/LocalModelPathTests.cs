using System;
using System.IO;
using DesktopBoni.Character;
using NUnit.Framework;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class LocalModelPathTests
    {
        [TestCase("https://example.com/avatar.vrm")]
        [TestCase("http://example.com/avatar.vrm")]
        [TestCase(@"\\server\models\avatar.vrm")]
        [TestCase("//server/models/avatar.vrm")]
        [TestCase("")]
        public void RejectsRemoteAndEmptyPaths(string path)
        {
            Assert.Throws<ArgumentException>(() => LocalModelPath.Resolve(path, Application.dataPath));
        }

        [Test]
        public void ResolvesLocalUnicodeFileAndRejectsOtherExtensions()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Verification", "ModelPathTests", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "personaje con acento á.VRM");
                File.WriteAllBytes(path, Array.Empty<byte>());
                Assert.That(LocalModelPath.Resolve(Path.GetFileName(path), folder), Is.EqualTo(path));
                string wrong = Path.Combine(folder, "avatar.fbx");
                File.WriteAllBytes(wrong, Array.Empty<byte>());
                Assert.Throws<FileNotFoundException>(() => LocalModelPath.Resolve(wrong, folder));
                Assert.Throws<FileNotFoundException>(() => LocalModelPath.Resolve(Path.Combine(folder, "missing.vrm"), folder));
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public void ChangingWalkSpeedKeepsCurrentPositionAndState()
        {
            var motion = new CharacterMotion(new MotionLimits(0, 1000, 0, 1000), 200, 80, 1500, (min, max) => min);
            motion.BeginWalking(1, 5);
            motion.Tick(1);
            Assert.That(motion.X, Is.EqualTo(280));
            motion.SetWalkSpeed(120);
            Assert.That(motion.X, Is.EqualTo(280));
            motion.Tick(1);
            Assert.That(motion.X, Is.EqualTo(400));
            Assert.That(motion.State, Is.EqualTo(CharacterState.Walk));
        }
    }
}
