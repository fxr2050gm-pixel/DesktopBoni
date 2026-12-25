using System.IO;
using System.Threading;
using DesktopBoni.Core;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class WhisperDictationTests
    {
        [TestCase("", "¿Qué tal?", "¿Qué tal?")]
        [TestCase("Hola", "  ¿Cómo\nestás? ", "Hola ¿Cómo estás?")]
        [TestCase("Hola ", " mundo ", "Hola mundo")]
        [TestCase("Hola", "  ", "Hola")]
        public void KeepsDraft(string draft, string speech, string expected)
        {
            Assert.That(WhisperDictation.Append(draft, speech), Is.EqualTo(expected));
        }

        [Test]
        public void SilenceDoesNotStartWhisper()
        {
            Assert.That(WhisperDictation.Recognize("", new byte[32000], CancellationToken.None).Result, Is.Empty);
        }

        [Test]
        public void LocalSpanishFixtureWhenInstalled()
        {
            string root = Path.GetDirectoryName(UnityEngine.Application.dataPath);
            string folder = Path.Combine(root, "UserData", "Whisper");
            string sample = Path.Combine(root, "Verification", "voz.wav");
            if (!WhisperDictation.Available(folder) || !File.Exists(sample)) { Assert.Ignore("Optional local voice fixture"); }
            using (var reader = new BinaryReader(File.OpenRead(sample)))
            {
                reader.BaseStream.Position = 12;
                while (reader.ReadInt32() != 0x61746164)
                {
                    int size = reader.ReadInt32();
                    reader.BaseStream.Position += size + (size & 1);
                }
                var pcm = reader.ReadBytes(reader.ReadInt32());
                string result = WhisperDictation.Recognize(folder, pcm, CancellationToken.None).GetAwaiter().GetResult();
                Assert.That(result, Does.Contain("español"));
                Assert.That(result, Does.Contain("luna"));
            }
        }
    }
}
