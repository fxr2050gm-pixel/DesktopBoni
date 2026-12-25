using System;
using System.IO;
using DesktopBoni.Config;
using DesktopBoni.Core;
using NUnit.Framework;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class PreferencesStoreTests
    {
        [Test]
        public void SpontaneousDialogueDefaultsOnAndTheOffSettingSurvivesOtherEdits()
        {
            var loaded = new CompanionPreferences();
            JsonUtility.FromJsonOverwrite("{\"version\":1,\"autonomyEnabled\":false}", loaded);
            Assert.That(loaded.SpontaneousDialogueEnabled, Is.True);
            string json = JsonUtility.ToJson(loaded.With(spontaneousDialogue: false).With(speed: 120));
            JsonUtility.FromJsonOverwrite(json, loaded);
            Assert.That(loaded.SpontaneousDialogueEnabled, Is.False);
            Assert.That(loaded.AutonomyEnabled, Is.False);
            Assert.That(loaded.WalkSpeed, Is.EqualTo(120));
        }

        private string directory;
        private PreferencesStore store;

        [SetUp]
        public void SetUp()
        {
            directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Verification", "SettingsTests", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(directory);
            store = new PreferencesStore(Path.Combine(directory, "settings.json"));
        }

        [TearDown]
        public void TearDown() { Directory.Delete(directory, true); }

        [Test]
        public void MissingSettingsUseSafeVisibleWalkingDefaults()
        {
            CompanionPreferences preferences = store.Load(out string error);
            Assert.That(error, Is.Null);
            Assert.That(preferences.AlwaysOnTop, Is.True);
            Assert.That(preferences.WalkingPaused, Is.False);
        }

        [Test]
        public void PreferencesSurviveRepeatedSavesAndReloads()
        {
            Assert.That(store.Save(new CompanionPreferences(true, false), out string firstError), Is.True, firstError);
            CompanionPreferences first = store.Load(out string loadError);
            Assert.That(loadError, Is.Null);
            Assert.That(first.WalkingPaused, Is.True);
            Assert.That(first.AlwaysOnTop, Is.False);
            Assert.That(store.Save(new CompanionPreferences(false, true), out string secondError), Is.True, secondError);
            CompanionPreferences second = store.Load(out _);
            Assert.That(second.WalkingPaused, Is.False);
            Assert.That(second.AlwaysOnTop, Is.True);
            Assert.That(File.Exists(store.FilePath + ".tmp"), Is.False);
        }

        [TestCase("not json")]
        [TestCase("{\"version\":99}")]
        public void InvalidOrUnsupportedFilePreservesOriginalAndUsesDefaults(string json)
        {
            File.WriteAllText(store.FilePath, json);
            CompanionPreferences preferences = store.Load(out string error);
            Assert.That(error, Is.Not.Null);
            Assert.That(preferences.AlwaysOnTop, Is.True);
            Assert.That(preferences.WalkingPaused, Is.False);
            Assert.That(File.ReadAllText(store.FilePath), Is.EqualTo(json));
        }

        [Test]
        public void PartialFileKeepsDefaultsForMissingFields()
        {
            File.WriteAllText(store.FilePath, "{\"walkingPaused\":true}");
            CompanionPreferences preferences = store.Load(out string error);
            Assert.That(error, Is.Null);
            Assert.That(preferences.WalkingPaused && preferences.AlwaysOnTop, Is.True);
            Assert.That(preferences.CharacterScale, Is.EqualTo(1));
            Assert.That(preferences.WalkSpeed, Is.EqualTo(80));
            Assert.That(preferences.IdleFps, Is.EqualTo(24));
            Assert.That(preferences.ActiveFps, Is.EqualTo(30));
            Assert.That(preferences.SmoothEdges, Is.True);
        }

        [Test]
        public void FullSettingsAndModelPathSurvivePauseAndPinChanges()
        {
            var initial = new CompanionPreferences(false, true, @"E:\Personajes\Fufú.vrm", 0.8f, 120, 12, 24, false);
            Assert.That(store.Save(initial.With(pause: true, pin: false), out string error), Is.True, error);
            CompanionPreferences saved = store.Load(out _);
            Assert.That(saved.ModelPath, Is.EqualTo(initial.ModelPath));
            Assert.That(saved.CharacterScale, Is.EqualTo(0.8f));
            Assert.That(saved.WalkSpeed, Is.EqualTo(120));
            Assert.That(saved.IdleFps, Is.EqualTo(12));
            Assert.That(saved.ActiveFps, Is.EqualTo(24));
            Assert.That(saved.SmoothEdges, Is.False);
            Assert.That(saved.WalkingPaused, Is.True);
            Assert.That(saved.AlwaysOnTop, Is.False);
        }

        [Test]
        public void RecentModelsKeepTheLastThreePreviousModelsAndSurviveOtherSettingsChanges()
        {
            File.WriteAllText(store.FilePath, "{\"version\":1,\"modelPath\":\"a.vrm\"}");
            var legacy = store.Load(out _);
            Assert.That(legacy.RecentModelPaths, Is.Empty);

            var settings = legacy.WithLoadedModel("b.vrm", "a.vrm")
                .WithLoadedModel("c.vrm", "b.vrm")
                .WithLoadedModel("d.vrm", "c.vrm")
                .WithLoadedModel("e.vrm", "d.vrm")
                .WithLoadedModel("C.vrm", "e.vrm")
                .WithLoadedModel("C.vrm", "C.vrm")
                .With(speed: 120);
            Assert.That(store.Save(settings, out string error), Is.True, error);

            var saved = store.Load(out error);
            Assert.That(error, Is.Null);
            Assert.That(saved.ModelPath, Is.EqualTo("C.vrm"));
            Assert.That(saved.RecentModelPaths, Is.EqualTo(new[] { "e.vrm", "d.vrm", "b.vrm" }));
            Assert.That(saved.WalkSpeed, Is.EqualTo(120));
            Assert.That(legacy.RecentModelPaths, Is.Empty);
        }

        [Test]
        public void RemovingOneRecentModelPreservesItsFileAndTheActiveModel()
        {
            string removedPath = Path.Combine(directory, "Vivian.vrm");
            File.WriteAllText(removedPath, "Model fixture");
            var settings = new CompanionPreferences().WithLoadedModel("zhao.vrm", "cissia.vrm")
                .WithLoadedModel(removedPath, "zhao.vrm").WithLoadedModel("jufufu.vrm", removedPath);

            var updated = settings.WithoutRecentModel(removedPath.ToUpperInvariant());
            Assert.That(updated.WithoutRecentModel(removedPath), Is.SameAs(updated));
            Assert.That(store.Save(updated, out string error), Is.True, error);

            var saved = store.Load(out error);
            Assert.That(error, Is.Null);
            Assert.That(saved.ModelPath, Is.EqualTo("jufufu.vrm"));
            Assert.That(saved.RecentModelPaths, Is.EqualTo(new[] { "zhao.vrm", "cissia.vrm" }));
            Assert.That(File.ReadAllText(removedPath), Is.EqualTo("Model fixture"));
        }

        [Test]
        public void EditedJsonCannotExceedPerformanceAndPresentationLimits()
        {
            File.WriteAllText(store.FilePath, "{\"characterScale\":1000,\"walkSpeed\":-10,\"idleFps\":1000,\"activeFps\":-1}");
            var loaded = store.Load(out string error);
            Assert.That(error, Is.Null);
            Assert.That(loaded.CharacterScale, Is.EqualTo(1.2f));
            Assert.That(loaded.WalkSpeed, Is.EqualTo(20));
            Assert.That(loaded.IdleFps, Is.EqualTo(24));
            Assert.That(loaded.ActiveFps, Is.EqualTo(24), "Active FPS must never be lower than idle FPS.");
            var invalid = new CompanionPreferences(false, true, scale: float.NaN, speed: float.PositiveInfinity);
            Assert.That(invalid.CharacterScale, Is.EqualTo(1));
            Assert.That(invalid.WalkSpeed, Is.EqualTo(80));
        }

        [Test]
        public void SettingsSuspendMovementAndClosingPreservesUserPause()
        {
            var state = new DesktopControlState(false, true);
            state.Apply(DesktopBoni.Window.DesktopCommand.ToggleMenu);
            state.Apply(DesktopBoni.Window.DesktopCommand.OpenSettings);
            Assert.That(state.MenuOpen, Is.False);
            Assert.That(state.SettingsOpen && state.MovementSuspended, Is.True);
            state.Apply(DesktopBoni.Window.DesktopCommand.CloseMenu);
            Assert.That(state.SettingsOpen, Is.True, "Focus transitions from the menu must not close settings.");
            state.Apply(DesktopBoni.Window.DesktopCommand.CloseSettings);
            Assert.That(state.MovementSuspended, Is.False);
            Assert.That(state.WalkingPaused, Is.True);
        }

        [Test]
        public void RestoringPreferencesNeverStartsHiddenOrWithAnOpenMenu()
        {
            var preferences = new CompanionPreferences(true, false);
            var state = new DesktopControlState(false, preferences.WalkingPaused, preferences.AlwaysOnTop);
            Assert.That(state.WalkingPaused, Is.True);
            Assert.That(state.Pinned || state.Hidden || state.MenuOpen, Is.False);
        }
    }
}
