using DesktopBoni.Character;
using DesktopBoni.Config;
using NUnit.Framework;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class DirectionalMotionTests
    {
        private static CharacterMotion Create(float choice = 0.05f) => new CharacterMotion(new MotionLimits(100, 900, 200, 900),
            500, 100, 1000, (minimum, maximum) => minimum == 0 && maximum == 1 ? choice : minimum, 1, 1, 2, 2);

        [TestCase(WalkStyle.Forward, 1, 600, -90)]
        [TestCase(WalkStyle.Backward, 1, 565, 90)]
        [TestCase(WalkStyle.Backward, -1, 435, -90)]
        [TestCase(WalkStyle.Side, 1, 565, 0)]
        [TestCase(WalkStyle.Side, -1, 435, 0)]
        public void StyleCoordinatesMovementAndFacing(WalkStyle style, int direction, float x, float yaw)
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(direction, 2, style);
            motion.Tick(1);
            Assert.That(motion.X, Is.EqualTo(x).Within(0.01f));
            Assert.That(motion.FacingYaw, Is.EqualTo(yaw));
        }

        [TestCase(0.05f, WalkStyle.Backward)]
        [TestCase(0.2f, WalkStyle.Side)]
        [TestCase(0.8f, WalkStyle.Forward)]
        public void AutonomousVariantsAreOccasionalAndSeparatedByForwardWalks(float choice, WalkStyle expected)
        {
            CharacterMotion motion = Create(choice);
            motion.SetWalkVariants(true, true);
            motion.Tick(1.1f);
            Assert.That(motion.Style, Is.EqualTo(expected));
            motion.Tick(3);
            motion.Tick(1.1f);
            Assert.That(motion.Style, Is.EqualTo(WalkStyle.Forward));
        }

        [Test]
        public void MissingOrDisabledVariantsUseForwardOnly()
        {
            CharacterMotion motion = Create();
            motion.SetWalkVariants(false, false);
            motion.Tick(1.1f);
            Assert.That(motion.Style, Is.EqualTo(WalkStyle.Forward));
        }

        [Test]
        public void HoverResumesTheSameSideStepAndDraggingHasPriority()
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(-1, 2, WalkStyle.Side);
            motion.Tick(0.5f);
            float x = motion.X;
            motion.Tick(5, true, true);
            motion.Tick(0.25f);
            Assert.That(motion.Style, Is.EqualTo(WalkStyle.Side));
            Assert.That(motion.X, Is.LessThan(x));
            motion.BeginDrag(motion.X, motion.Y);
            motion.Tick(2);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
        }

        [TestCase(WalkStyle.Side)]
        [TestCase(WalkStyle.Backward)]
        public void ShortMovesStopAtAnEdgeWithoutFlippingInPlace(WalkStyle style)
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(1, 2, style);
            motion.SetLimits(new MotionLimits(100, 510, 200, 900));
            motion.Tick(0.5f);
            Assert.That(motion.X, Is.EqualTo(510));
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [Test]
        public void OptionalAssignmentsPersistWithoutChangingExistingClips()
        {
            var original = new CompanionPreferences().With(animationChoices: new AnimationAssignments().With(AnimationSlot.Walk, "walking"));
            var changed = original.With(animationChoices: original.Animations.With(AnimationSlot.WalkBackward, "backward")
                .With(AnimationSlot.WalkSide, "side").WithFlipped(AnimationSlot.WalkSide, true));
            var loaded = JsonUtility.FromJson<CompanionPreferences>(JsonUtility.ToJson(changed));
            Assert.That(loaded.Animations.Get(AnimationSlot.Walk), Is.EqualTo("walking"));
            Assert.That(loaded.Animations.Get(AnimationSlot.WalkBackward), Is.EqualTo("backward"));
            Assert.That(loaded.Animations.Get(AnimationSlot.WalkSide), Is.EqualTo("side"));
            Assert.That(loaded.Animations.IsFlipped(AnimationSlot.WalkSide), Is.True);
            Assert.That(original.Animations.Get(AnimationSlot.WalkSide), Is.Empty);
            var legacy = JsonUtility.FromJson<CompanionPreferences>("{}");
            Assert.That(legacy.Animations.Get(AnimationSlot.WalkSide), Is.Empty);
        }
    }
}
