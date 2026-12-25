using System;
using System.IO;
using DesktopBoni.Character;
using DesktopBoni.Input;
using DesktopBoni.Window;
using NUnit.Framework;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class FacingTransitionTests
    {
        [TestCase(CharacterState.Fall, CharacterState.Sit, 24)]
        [TestCase(CharacterState.Fall, CharacterState.Sit, 30)]
        [TestCase(CharacterState.Sit, CharacterState.Drag, 24)]
        [TestCase(CharacterState.Sit, CharacterState.Drag, 30)]
        [TestCase(CharacterState.Sit, CharacterState.Fall, 24)]
        [TestCase(CharacterState.Sit, CharacterState.Idle, 30)]
        [TestCase(CharacterState.Idle, CharacterState.Sit, 24)]
        public void CorrectedSeatTransitionsKeepFacingForward(CharacterState from, CharacterState to, int fps)
        {
            WithCharacter((animation, animator, parent) =>
            {
                Vector3 expected = Settle(animation, animator, from);
                Vector3 position = animator.transform.position;
                animation.SetState(to);
                CheckTransition(animation, animator, expected, fps);
                Assert.That(Vector3.Distance(position, animator.transform.position), Is.LessThan(0.001f));
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + to), Is.True);
            });
        }

        [Test]
        public void InterruptedLandingAndRotatedParentKeepFacingForward()
        {
            WithCharacter((animation, animator, parent) =>
            {
                parent.rotation = Quaternion.Euler(0, 90, 0);
                Vector3 expected = Settle(animation, animator, CharacterState.Fall);
                animation.SetState(CharacterState.Sit);
                for (int frame = 0; frame < 2; frame++) { animator.Update(1f / 30); animation.ApplyFacing(); }
                animation.SetState(CharacterState.Drag);
                CheckTransition(animation, animator, expected, 30);
                Assert.That(Quaternion.Angle(parent.rotation, Quaternion.Euler(0, 90, 0)), Is.LessThan(0.001f));
            });
        }

        [TestCase(CompanionActivity.Fidget)]
        [TestCase(CompanionActivity.StandingPose)]
        [TestCase(CompanionActivity.SeatedPose)]
        [TestCase(CompanionActivity.Wave)]
        [TestCase(CompanionActivity.FloorRest)]
        public void LocalBodyActivityCanBeInterruptedByDraggingJuFufu(CompanionActivity activity)
        {
            var fidget = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Booth6323476/FidgetIdle.anim");
            var standing = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Mainichi7796372/MP_001.anim");
            var seated = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Mainichi7796372/MP_063.anim");
            var wave = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Nigredou6101861/Wave.anim");
            var floorRest = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Booth6323476/FloorRest.anim");
            if (activity == CompanionActivity.Wave && wave == null) { Assert.Ignore("Requiere la copia local del saludo de Nigredou."); }
            if (activity == CompanionActivity.FloorRest && floorRest == null) { Assert.Ignore("Requiere el clip local de descanso en el suelo."); }
            if (fidget == null || standing == null || seated == null) { Assert.Ignore("Requiere los clips locales de BOOTH y Mainichi."); }
            WithCharacter((animation, animator, parent) =>
            {
                bool sitting = activity == CompanionActivity.SeatedPose;
                var motion = new CharacterMotion(new MotionLimits(100, 900, 100, 1000), 500, 100, 1000, (min, max) => min);
                var support = new DesktopPlatform(42, 250, 750, 500, 250);
                if (sitting)
                {
                    motion.SetPlatforms(new[] { support }, 150, 20, 100);
                    motion.BeginDrag(500, 1000); motion.DragTo(500, 400); motion.ReleaseDrag();
                    for (int i = 0; i < 60 && motion.State == CharacterState.Fall; i++) { motion.Tick(1f / 30); }
                    Assert.That(motion.SupportId, Is.EqualTo(42));
                }
                Vector3 direction = Settle(animation, animator, sitting ? CharacterState.Sit : CharacterState.Idle);
                animation.ConfigureBodyActivities(fidget, standing, seated, wave, floorRest);
                Assert.That(animation.PlayBodyActivity(activity), Is.True);
                CheckTransition(animation, animator, direction, 30, activity == CompanionActivity.FloorRest ? 30 : 15);
                string state = sitting ? "Base Layer.SeatedVariation" : "Base Layer.IdleVariation";
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName(state), Is.True);
                AnimationClip expected = sitting ? seated : activity == CompanionActivity.Fidget ? fidget
                    : activity == CompanionActivity.Wave ? wave : activity == CompanionActivity.FloorRest ? floorRest : standing;
                Assert.That(animator.GetCurrentAnimatorClipInfo(0)[0].clip, Is.EqualTo(expected));
                if (activity == CompanionActivity.Wave)
                {
                    animator.Update(0.55f);
                    animation.ApplyFacing();
                    Assert.That(wave.isLooping, Is.False);
                }
                if (activity == CompanionActivity.FloorRest)
                {
                    Assert.That(floorRest.isLooping, Is.False);
                    animation.StopIdleVariation();
                    CheckTransition(animation, animator, direction, 30, 30);
                    Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), Is.True);
                    Assert.That(animation.PlayBodyActivity(activity), Is.True);
                    CheckTransition(animation, animator, direction, 30, 30);
                }
                if (sitting)
                {
                    motion.SetPlatforms(new[] { new DesktopPlatform(42, 270, 770, 520, 270) }, 150, 20, 100);
                    Assert.That(motion.SupportId, Is.EqualTo(42));
                    Assert.That(motion.X, Is.EqualTo(520)); Assert.That(motion.Y, Is.EqualTo(520));
                }
                var gesture = new DragGesture();
                float x = motion.X, y = sitting ? motion.Y + 150 : motion.Y;
                gesture.Press(x, y, x, y);
                Assert.That(gesture.TryStart(x + 3, y, true, false, false), Is.False);
                Assert.That(gesture.TryStart(x + 7, y - 7, true, false, false), Is.True);
                motion.BeginDrag(gesture.PressX, gesture.PressY, gesture.OriginX, gesture.OriginY);
                animation.SetState(motion.State);
                Assert.That(animation.IsPerformingAction, Is.False);
                Assert.That(motion.SupportId, Is.Null);
                CheckTransition(animation, animator, direction, 30);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Drag"), Is.True);
                foreach (float dx in new[] { 200, -300, 0 })
                {
                    motion.DragTo(x + dx, y - 300); motion.Tick(1);
                    Assert.That(motion.X, Is.EqualTo(x + dx));
                    Assert.That(motion.Y, Is.EqualTo(y - 300));
                    Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
                }
                motion.ReleaseDrag();
                Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
            });
        }

        [Test]
        public void JuFufuSnapsIntoSitOnAHighWindowAndCanBeDraggedUsingTheNativeAnchor()
        {
            WithCharacter((animation, animator, parent) =>
            {
                var motion = new CharacterMotion(new MotionLimits(100, 900, 300, 1000), 500, 100, 1500, (min, max) => min);
                var edge = new DesktopPlatform(32, 540, 800, 490, 540);
                motion.SetPlatforms(new[] { edge }, 200, 20, 300);
                Vector3 forward = Settle(animation, animator, CharacterState.Idle);
                Assert.That(motion.BeginWindowVisit(), Is.True);
                bool sawHop = false, sawFall = false;
                for (int frame = 0; frame < 120 && motion.State != CharacterState.Sit; frame++)
                {
                    bool wasHopping = motion.IsHoppingToWindow;
                    motion.Tick(1f / 30, selectNextWalk: false);
                    if (wasHopping && motion.State == CharacterState.Sit) { animation.SnapToWindowSeat(); }
                    else
                    {
                        animation.SetWindowAnimations(motion.IsHoppingToWindow, false);
                        if (animation.State != motion.State) { animation.SetState(motion.State); }
                    }
                    animator.Update(1f / 30);
                    animation.ApplyFacing();
                    var state = animator.GetCurrentAnimatorStateInfo(0);
                    sawHop |= state.IsName("Base Layer.WindowHop");
                    sawFall |= state.IsName("Base Layer.Fall");
                }
                Assert.That(sawHop, Is.True);
                Assert.That(sawFall, Is.False);
                Assert.That(motion.SupportId, Is.EqualTo(32));
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Sit"), Is.True);
                Assert.That(animator.IsInTransition(0), Is.False);
                Assert.That(animation.TryGetSeatPosition(out Vector3 seat), Is.True);
                float x = motion.X, nativeY = motion.Y + seat.y * 260;
                var gesture = new DragGesture();
                gesture.Press(x + 12, nativeY - 180, x, nativeY);
                Assert.That(gesture.TryStart(x + 12, nativeY - 184, true, false, false), Is.False);
                Assert.That(gesture.TryStart(x + 22, nativeY - 194, true, false, false), Is.True);
                motion.BeginDrag(gesture.PressX, gesture.PressY, gesture.OriginX, gesture.OriginY);
                Assert.That(motion.Y, Is.EqualTo(nativeY).Within(0.01f));
                Assert.That(motion.IsVisitingWindow, Is.False);
                Assert.That(motion.SupportId, Is.Null);
                animation.SetState(motion.State);
                CheckTransition(animation, animator, forward, 30);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Drag"), Is.True);
                foreach (float dx in new[] { -220, 140, -120 })
                {
                    motion.DragTo(gesture.PressX + dx, gesture.PressY - 250);
                    Assert.That(motion.X, Is.EqualTo(x + dx).Within(0.01f));
                    Assert.That(motion.Y, Is.EqualTo(nativeY - 250).Within(0.01f));
                }
                motion.ReleaseDrag();
                Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
            });
        }

        [Test]
        public void JuFufuPlaysHopFallAndLandingBeforeWalkingAway()
        {
            WithCharacter((animation, animator, parent) =>
            {
                var motion = new CharacterMotion(new MotionLimits(100, 900, 300, 1000), 500, 100, 1500, (min, max) => min);
                motion.SetPlatforms(new[] { new DesktopPlatform(32, 480, 800, 490, 480) }, 200, 20, 300);
                Vector3 forward = Settle(animation, animator, CharacterState.Idle);
                Assert.That(motion.BeginWindowVisit(), Is.True);
                motion.Tick(1, selectNextWalk: false);
                motion.Tick(0.4f, selectNextWalk: false);
                animation.SnapToWindowSeat();
                animator.Update(0.01f);
                animation.ApplyFacing();
                motion.Tick(12, selectNextWalk: false);

                string[] expected = { "WindowHop", "Fall", "WindowLanding", "Walk" };
                int next = 0;
                for (int frame = 0; frame < 120 && next < expected.Length; frame++)
                {
                    motion.Tick(1f / 30, selectNextWalk: false);
                    animation.SetWindowAnimations(motion.IsHoppingOffWindow, motion.IsLandingFromWindow);
                    if (animation.State != motion.State) { animation.SetState(motion.State); }
                    animator.Update(1f / 30);
                    animation.ApplyFacing();
                    if (motion.State != CharacterState.Walk)
                    {
                        Vector3 heading = animator.GetBoneTransform(HumanBodyBones.Head).forward;
                        Assert.That(Vector3.Dot(forward, Vector3.ProjectOnPlane(heading, Vector3.up).normalized),
                            Is.GreaterThan(0.5f), "The descent should keep facing forward, frame " + frame);
                    }
                    if (!animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + expected[next])) { continue; }
                    if (next >= 2) { Assert.That(motion.Y, Is.EqualTo(1000)); }
                    next++;
                }
                Assert.That(next, Is.EqualTo(expected.Length), "Expected next animation: " + string.Join(", ", expected));
                Assert.That(motion.State, Is.EqualTo(CharacterState.Walk));
            });
        }

        private static Vector3 Settle(CharacterAnimationController animation, Animator animator, CharacterState state)
        {
            animation.SetState(state);
            animator.Play("Base Layer." + state, 0, 0.25f);
            animator.Update(0.001f);
            animation.ApplyFacing();
            return Vector3.ProjectOnPlane(animator.GetBoneTransform(HumanBodyBones.Head).forward, Vector3.up).normalized;
        }

        private static void CheckTransition(CharacterAnimationController animation, Animator animator, Vector3 expected, int fps, int frames = 0)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            for (int frame = 0; frame < (frames == 0 ? fps / 2 : frames); frame++)
            {
                animator.Update(1f / fps);
                animation.ApplyFacing();
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                Assert.That(Vector3.Dot(expected, forward), Is.GreaterThan(0.5f), "Frame " + frame + " must not turn sideways or backwards.");
            }
        }

        private static void WithCharacter(Action<CharacterAnimationController, Animator, Transform> check)
        {
            string modelPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../jufufu.vrm"));
            string folder = "Assets/LocalOnly/Momoseya8758810/";
            AnimationClip idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "Idle.anim");
            AnimationClip walk = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "Walking.anim");
            AnimationClip fall = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "Fall.anim");
            AnimationClip sit = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Booth6323476/Seated.anim");
            if (!File.Exists(modelPath) || idle == null || walk == null || fall == null || sit == null)
            { Assert.Ignore("Requiere Jufufu y los clips locales de la reproducción del giro."); }
            Vrm10Instance model = null;
            GameObject owner = null;
            try
            {
                model = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                    showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
                owner = new GameObject("Facing transition regression");
                model.transform.SetParent(owner.transform, false);
                var animation = owner.AddComponent<CharacterAnimationController>();
                var serialized = new SerializedObject(animation);
                serialized.FindProperty("controller").objectReferenceValue = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Companion.controller");
                serialized.FindProperty("profile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>("Assets/Animations/CompanionProfile.asset");
                var slots = serialized.FindProperty("slotClips"); slots.arraySize = 6;
                for (int index = 0; index < 6; index++)
                { slots.GetArrayElementAtIndex(index).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Slots/" + Core.AnimationSettingsView.SlotStates[index] + ".anim"); }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Animator animator = model.GetComponent<Animator>();
                animation.Initialize(animator);
                animation.Assign(AnimationSlot.Idle, idle);
                animation.Assign(AnimationSlot.Walk, walk);
                animation.Assign(AnimationSlot.Fall, fall);
                animation.Assign(AnimationSlot.Sit, sit);
                animation.SetFlipped(AnimationSlot.Sit, true);
                check(animation, animator, owner.transform);
            }
            finally
            {
                if (model != null) { UnityEngine.Object.DestroyImmediate(model.gameObject); }
                if (owner != null) { UnityEngine.Object.DestroyImmediate(owner); }
            }
        }
    }
}
