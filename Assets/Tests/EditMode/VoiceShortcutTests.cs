using DesktopBoni.Config;
using NUnit.Framework;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class VoiceShortcutTests
    {
        [TestCase(-5, 0)]
        [TestCase(0, 0)]
        [TestCase(47, 47)]
        [TestCase(120, 100)]
        public void SpeechVolumePreservesOldDefaultsAndSurvivesModelChanges(int value, int expected)
        {
            var old = JsonUtility.FromJson<CompanionPreferences>("{}");
            Assert.AreEqual(100, old.SpeechVolume);
            var changed = old.With(speechVolume: value).WithLoadedModel("two.vrm", "one.vrm").With(scale: 1.1f);
            Assert.AreEqual(expected, JsonUtility.FromJson<CompanionPreferences>(JsonUtility.ToJson(changed)).SpeechVolume);
        }

        [TestCase(112, "F1")]
        [TestCase(119, "F8")]
        [TestCase(122, "F11")]
        [TestCase(256 + 86, "Ctrl + Mayús + V")]
        public void KeepsShortcutAcrossSettingsAndModelChanges(int key, string label)
        {
            var prefs = new CompanionPreferences().With(shortcut: key).WithLoadedModel("two.vrm", "one.vrm").With(scale: 1.1f);
            var restored = JsonUtility.FromJson<CompanionPreferences>(JsonUtility.ToJson(prefs));
            Assert.That(restored.VoiceKey, Is.EqualTo(key));
            Assert.That(VoiceShortcut.Label(key), Is.EqualTo(label));
            Assert.That(restored.With(shortcut: 0).VoiceKey, Is.Zero);
        }

        [TestCase(13)]
        [TestCase(27)]
        [TestCase(65)]
        [TestCase(123)]
        [TestCase(-1)]
        public void InvalidKeysCannotEnableVoice(int value)
        {
            Assert.That(VoiceShortcut.Validate(value), Is.Zero);
            Assert.That(new CompanionPreferences().VoiceKey, Is.Zero);
        }

        [Test]
        public void ReleaseAnyRequiredKeyStopsCombo()
        {
            int combo = VoiceShortcut.FromKey(86, true, true);
            Assert.That(VoiceShortcut.Releases(combo, 17), Is.True);
            Assert.That(VoiceShortcut.Releases(combo, 16), Is.True);
            Assert.That(VoiceShortcut.Releases(combo, 86), Is.True);
            Assert.That(VoiceShortcut.Releases(combo, 65), Is.False);
            Assert.That(VoiceShortcut.Releases(119, 17), Is.False);
            Assert.That(VoiceShortcut.FromKey(86, true, false), Is.Zero);
        }
    }
}
