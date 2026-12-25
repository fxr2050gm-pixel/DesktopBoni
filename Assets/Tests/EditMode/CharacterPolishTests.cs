using System;
using System.IO;
using DesktopBoni.Character;
using DesktopBoni.Config;
using NUnit.Framework;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class CharacterPolishTests
    {
        [Test]
        public void SavedSceneConnectsAnimationProfileAndBehavior()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Desktop.unity");
            try
            {
                CharacterAnimationController animation = null;
                CompanionBehavior behavior = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (animation == null) { animation = root.GetComponentInChildren<CharacterAnimationController>(true); }
                    if (behavior == null) { behavior = root.GetComponentInChildren<CompanionBehavior>(true); }
                }
                Assert.That(animation, Is.Not.Null);
                Assert.That(behavior, Is.Not.Null);
                var serialized = new SerializedObject(animation);
                Assert.That(AssetDatabase.GetAssetPath(serialized.FindProperty("profile").objectReferenceValue),
                    Is.EqualTo("Assets/Animations/CompanionProfile.asset"));
                Assert.That(animation.IdleVariationDuration, Is.GreaterThan(0));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void BlinkFullyClosesThenReturnsToOpenAt24Fps()
        {
            var blink = new BlinkCycle((min, max) => min);
            float maximum = 0, last = 0;
            for (int frame = 0; frame < 80; frame++)
            {
                last = blink.Tick(1f / 24, true);
                Assert.That(last, Is.InRange(0, 1));
                maximum = Mathf.Max(maximum, last);
            }
            Assert.That(maximum, Is.EqualTo(1));
            Assert.That(last, Is.EqualTo(0));
        }

        [Test]
        public void DisablingMidBlinkImmediatelyOpensEyes()
        {
            var blink = new BlinkCycle((min, max) => min);
            blink.Tick(2.5f, true); blink.Tick(0.1f, true);
            Assert.That(blink.Tick(0, false), Is.EqualTo(0));
            Assert.That(blink.Tick(0.1f, true), Is.EqualTo(0));
        }

        [TestCase(1000, -1000, 1, 1)]
        [TestCase(-1000, 1000, -1, -1)]
        [TestCase(100, 100, 0, 0)]
        public void GazeUsesClientCoordinatesAndClampsEveryScreenEdge(float x, float y, float expectedX, float expectedY)
        {
            Vector2 result = GazeMath.FromClientPoint(new Vector2(x, y), new Vector2(100, 100), new Vector2(200, 200));
            Assert.That(result.x, Is.EqualTo(expectedX));
            Assert.That(result.y, Is.EqualTo(expectedY));
        }

        [Test]
        public void OldPreferencesEnablePolishAndChangesPreserveAllOtherFields()
        {
            var original = new CompanionPreferences(true, false, "avatar.vrm", 0.8f, 90, 12, 25, false);
            Assert.That(original.BlinkEnabled && original.GazeEnabled && original.ExpressionsEnabled && original.AutonomyEnabled, Is.True);
            var disabled = original.With(blinking: false, gaze: false, expressions: false, autonomy: false);
            var roundTrip = new CompanionPreferences();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(disabled), roundTrip);
            Assert.That(roundTrip.BlinkEnabled || roundTrip.GazeEnabled || roundTrip.ExpressionsEnabled || roundTrip.AutonomyEnabled, Is.False);
            Assert.That(roundTrip.ModelPath, Is.EqualTo(original.ModelPath));
            Assert.That(roundTrip.CharacterScale, Is.EqualTo(original.CharacterScale));
            Assert.That(roundTrip.SmoothEdges, Is.False);
            Assert.That(roundTrip.WalkingPaused, Is.True);
        }

        [Test]
        public void LocalVrmSupportsBlinkExpressionsAndEyeGazeWithIdleVariation()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../jufufu.vrm"));
            if (!File.Exists(path)) { Assert.Ignore("Requiere el VRM local, excluido del repositorio."); }
            Vrm10Instance model = null;
            try
            {
                model = Vrm10.LoadPathAsync(path, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                    showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
                Assert.That(model.Vrm.Expression.Blink.MorphTargetBindings.Length, Is.GreaterThan(0));
                var runtime = model.Runtime;
                model.LookAtTargetType = VRM10ObjectLookAt.LookAtTargetTypes.YawPitchValue;
                runtime.Expression.SetWeight(ExpressionKey.Blink, 1);
                runtime.LookAt.SetYawPitchManually(20, 10);
                runtime.Process();
                Assert.That(runtime.Expression.ActualWeights[ExpressionKey.Blink], Is.GreaterThan(0.9f));
                Assert.That(runtime.LookAt.Yaw, Is.EqualTo(20));
                runtime.Expression.SetWeight(ExpressionKey.Blink, 0);
                runtime.Expression.SetWeight(ExpressionKey.Happy, 0.35f);
                runtime.Process();
                Assert.That(runtime.Expression.ActualWeights[ExpressionKey.Happy], Is.GreaterThan(0));
                var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>("Assets/Animations/CompanionProfile.asset");
                Assert.That(profile.IdleVariation.humanMotion, Is.True);
                Animator animator = model.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Companion.controller");
                animator.applyRootMotion = false; animator.Rebind();
                Vector3 root = model.transform.position;
                animator.Play("Base Layer.IdleVariation"); animator.Update(0.01f); animator.Update(0.5f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.IdleVariation"), Is.True);
                Assert.That(Vector3.Distance(model.transform.position, root), Is.LessThan(0.001f));
                animator.SetBool("IsDragging", true); animator.Update(0.01f); animator.Update(0.25f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Drag"), Is.True, "Drag must interrupt a spontaneous action.");
            }
            finally { if (model != null) { UnityEngine.Object.DestroyImmediate(model.gameObject); } }
        }
    }
}
