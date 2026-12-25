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
    public sealed class AnimationSettingsTests
    {
        [Test]
        public void ImportedClipCanTurn180WithoutChangingHeightOrRootPosition()
        {
            var source = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Booth6323476/FidgetIdle.anim");
            string modelPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../cissia.vrm"));
            if (source == null || !File.Exists(modelPath)) { Assert.Ignore("Requiere los archivos locales de la revisión BOOTH."); }
            Vrm10Instance model = null;
            GameObject owner = null;
            try
            {
                model = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                    showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
                owner = new GameObject("Facing validation");
                var animation = owner.AddComponent<CharacterAnimationController>();
                var serialized = new SerializedObject(animation);
                serialized.FindProperty("controller").objectReferenceValue = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Companion.controller");
                serialized.FindProperty("profile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>("Assets/Animations/CompanionProfile.asset");
                var slots = serialized.FindProperty("slotClips"); slots.arraySize = 6;
                for (int index = 0; index < 6; index++)
                { slots.GetArrayElementAtIndex(index).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Slots/" + Core.AnimationSettingsView.SlotStates[index] + ".anim"); }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Animator animator = model.GetComponent<Animator>();
                animation.Initialize(animator); animation.Assign(AnimationSlot.Idle, source);
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                animator.Play("Base Layer.Idle", 0, 0); animator.Update(0.01f); animation.ApplyFacing();
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                float height = head.position.y;
                Vector3 position = model.transform.position;
                animation.SetFlipped(AnimationSlot.Idle, true); animation.ApplyFacing();
                Vector3 opposite = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                Assert.That(Vector3.Dot(forward, opposite), Is.LessThan(-0.95f));
                Assert.That(head.position.y, Is.EqualTo(height).Within(0.01f));
                Assert.That(Vector3.Distance(model.transform.position, position), Is.LessThan(0.001f));
                animation.SetState(CharacterState.Walk);
                for (int frame = 0; frame < 25; frame++)
                {
                    animator.Update(0.01f); animation.ApplyFacing();
                    Vector3 blended = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                    Assert.That(Vector3.Dot(opposite, blended), Is.GreaterThan(0.25f), "Changing from corrected idle to walking must not spin the body backwards.");
                }
            }
            finally
            {
                if (model != null) { UnityEngine.Object.DestroyImmediate(model.gameObject); }
                if (owner != null) { UnityEngine.Object.DestroyImmediate(owner); }
            }
        }

        [Test]
        public void SelectionsSurviveSettingsChangesAndResetIndependently()
        {
            var source = new CompanionPreferences(true, false, "avatar.vrm", 0.8f, 110);
            var assignments = source.Animations.With(AnimationSlot.Drag, "bundle:drag").With(AnimationSlot.Fall, "bundle:fall").WithFlipped(AnimationSlot.Fall, true);
            var changed = source.With(animationChoices: assignments).With(restingFps: 15);
            var loaded = new CompanionPreferences();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(changed), loaded);
            Assert.That(loaded.Animations.Get(AnimationSlot.Drag), Is.EqualTo("bundle:drag"));
            Assert.That(loaded.Animations.Get(AnimationSlot.Fall), Is.EqualTo("bundle:fall"));
            var reset = loaded.Animations.With(AnimationSlot.Drag, "default:Drag");
            Assert.That(reset.Get(AnimationSlot.Fall), Is.EqualTo("bundle:fall"));
            Assert.That(reset.IsFlipped(AnimationSlot.Fall), Is.True);
            Assert.That(source.Animations.Get(AnimationSlot.Drag), Is.Empty, "Changing a copy must not overwrite saved choices.");
            Assert.That(loaded.ModelPath, Is.EqualTo(source.ModelPath));
            Assert.That(loaded.CharacterScale, Is.EqualTo(source.CharacterScale));
        }

        [Test]
        public void OldSettingsStartWithDefaultAnimations()
        {
            var loaded = new CompanionPreferences();
            JsonUtility.FromJsonOverwrite("{\"walkingPaused\":true}", loaded);
            for (int index = 0; index < 6; index++) { Assert.That(loaded.Animations.Get((AnimationSlot)index), Is.Empty); }
            Assert.That(loaded.WalkingPaused, Is.True);
        }

        [Test]
        public void SceneUsesSixDistinctOverrideSlots()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Desktop.unity");
            try
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    var animation = root.GetComponentInChildren<CharacterAnimationController>(true);
                    if (animation == null) { continue; }
                    var slots = new SerializedObject(animation).FindProperty("slotClips");
                    Assert.That(slots.arraySize, Is.EqualTo(6));
                    var distinct = new System.Collections.Generic.HashSet<UnityEngine.Object>();
                    for (int index = 0; index < 6; index++)
                    {
                        UnityEngine.Object clip = slots.GetArrayElementAtIndex(index).objectReferenceValue;
                        Assert.That(clip, Is.Not.Null);
                        Assert.That(distinct.Add(clip), Is.True, "Each action requires its own override key.");
                    }
                    return;
                }
                Assert.Fail("Falta el controlador de animaciones en la escena.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void RuntimeOverridesKeepFallIndependentFromDragAndPreviewDoesNotMoveRoot()
        {
            string modelPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../jufufu.vrm"));
            if (!File.Exists(modelPath)) { Assert.Ignore("Requiere el VRM local."); }
            Vrm10Instance model = null;
            GameObject owner = null;
            try
            {
                model = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                    showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
                owner = new GameObject("Animation settings validation");
                var animation = owner.AddComponent<CharacterAnimationController>();
                var serialized = new SerializedObject(animation);
                serialized.FindProperty("controller").objectReferenceValue = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Companion.controller");
                var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>("Assets/Animations/CompanionProfile.asset");
                serialized.FindProperty("profile").objectReferenceValue = profile;
                var slots = serialized.FindProperty("slotClips"); slots.arraySize = 6;
                for (int index = 0; index < 6; index++)
                { slots.GetArrayElementAtIndex(index).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Slots/" + Core.AnimationSettingsView.SlotStates[index] + ".anim"); }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Animator animator = model.GetComponent<Animator>();
                animation.Initialize(animator);
                animation.Assign(AnimationSlot.Drag, profile.Idle);
                Assert.That(animation.GetClip(AnimationSlot.Drag), Is.SameAs(profile.Idle));
                Assert.That(animation.GetClip(AnimationSlot.Fall), Is.SameAs(profile.Fall));
                Assert.That(animator.GetFloat("DragSpeed"), Is.EqualTo(1));
                Vector3 original = model.transform.position;
                Assert.That(animation.Preview(AnimationSlot.Walk), Is.True);
                animator.Update(0.01f); animator.Update(0.25f); animator.Update(0.01f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Walk"), Is.True);
                Assert.That(Vector3.Distance(model.transform.position, original), Is.LessThan(0.001f));
                animation.StopPreview();
                Assert.That(animation.IsPreviewing, Is.False);
                Assert.That(animation.State, Is.EqualTo(CharacterState.Idle));
            }
            finally
            {
                if (model != null) { UnityEngine.Object.DestroyImmediate(model.gameObject); }
                if (owner != null) { UnityEngine.Object.DestroyImmediate(owner); }
            }
        }

        [TestCase("line\nbreak")]
        [TestCase("carriage\rreturn")]
        public void ConverterArgumentsRejectControlCharacters(string value)
        { Assert.Throws<ArgumentException>(() => AnimationImportService.Quote(value)); }
    }
}
