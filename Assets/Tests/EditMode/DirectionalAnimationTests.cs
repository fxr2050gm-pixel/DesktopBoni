using System.Collections.Generic;
using System.IO;
using DesktopBoni.Character;
using NUnit.Framework;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class DirectionalAnimationTests
    {
        [TestCase("jufufu.vrm")]
        [TestCase("cissia.vrm")]
        public void VariantsMirrorAndPreviewOnTheRealAvatarWithoutChangingOtherActions(string modelName)
        {
            string modelPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", modelName));
            string folder = "Assets/LocalOnly/Momoseya8758810/";
            var backward = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "Backward.anim");
            var side = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "Side.anim");
            if (!File.Exists(modelPath) || backward == null || side == null) { Assert.Ignore("Requiere modelos y clips locales de Momoseya."); }
            Vrm10Instance model = null;
            GameObject owner = null;
            try
            {
                model = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                    showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
                owner = new GameObject("Directional animation validation");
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
                animator.Play("Base Layer.Idle", 0, 0); animator.Update(0.01f); animation.ApplyFacing();
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                Vector3 expected = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                Vector3 origin = model.transform.position;
                animation.Assign(AnimationSlot.WalkBackward, backward);
                animation.Assign(AnimationSlot.WalkSide, side);
                animation.ConfigureWalkVariants(true, true);
                foreach (WalkStyle style in new[] { WalkStyle.Forward, WalkStyle.Backward, WalkStyle.Side })
                {
                    foreach (int direction in new[] { -1, 1 })
                    {
                        animation.ConfigureWalk(style, direction);
                        animation.SetState(CharacterState.Walk);
                        AnimationClip chosen = style == WalkStyle.Forward ? profile.Walk : style == WalkStyle.Backward ? backward : side;
                        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                        ((AnimatorOverrideController)animator.runtimeAnimatorController).GetOverrides(overrides);
                        AnimationClip baseWalk = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Slots/Walk.anim");
                        Assert.That(overrides.Find(pair => pair.Key == baseWalk).Value, Is.SameAs(chosen));
                        Assert.That(animator.GetBool("MirrorWalk"), Is.EqualTo(style == WalkStyle.Side && direction < 0));
                        for (int sample = 0; sample <= 24; sample++)
                        {
                            animator.Play("Base Layer.Walk", 0, sample / 24f); animator.Update(0); animation.ApplyFacing();
                            Assert.That(Vector3.Distance(origin, model.transform.position), Is.LessThan(0.001f));
                            Assert.That(Vector3.Dot(expected, Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized), Is.GreaterThan(0.5f));
                        }
                        animation.SetState(CharacterState.Idle);
                        for (int frame = 0; frame < 30; frame++)
                        {
                            animator.Update(0.01f); animation.ApplyFacing();
                            Assert.That(Vector3.Dot(expected, Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized), Is.GreaterThan(0.5f));
                        }
                    }
                }
                animation.ConfigureWalk(WalkStyle.Forward, 1);
                Assert.That(animation.Preview(AnimationSlot.WalkBackward), Is.True);
                animator.Update(0.25f);
                Assert.That(animation.ActiveWalkSlot, Is.EqualTo(AnimationSlot.WalkBackward));
                animation.StopPreview();
                Assert.That(animation.ActiveWalkSlot, Is.EqualTo(AnimationSlot.Walk));
                Assert.That(animation.GetClip(AnimationSlot.Fall), Is.SameAs(profile.Fall));
                Assert.That(animation.GetClip(AnimationSlot.Drag), Is.SameAs(profile.Drag));
            }
            finally
            {
                if (model != null) { Object.DestroyImmediate(model.gameObject); }
                if (owner != null) { Object.DestroyImmediate(owner); }
            }
        }
    }
}
