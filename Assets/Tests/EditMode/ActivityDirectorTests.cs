using System;
using System.Collections.Generic;
using DesktopBoni.Character;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class ActivityDirectorTests
    {
        private static ActivityDirector Create(float choice = 0) => new ActivityDirector(
            (minimum, maximum) => minimum == 0 ? maximum * choice : minimum, 1, 1);

        private static ActivityContext Idle(float motionDuration = 4) => new ActivityContext(CharacterState.Idle, motionDuration: motionDuration);

        [Test]
        public void WaitsBeforeStartingAndDoesNotRestartAnActiveGesture()
        {
            ActivityDirector director = Create(0.6f);
            Assert.That(director.Tick(0.9f, Idle()), Is.False);
            Assert.That(director.Tick(0.11f, Idle()), Is.True);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Observe));
            Assert.That(director.Tick(1, Idle()), Is.False);
            Assert.That(director.Progress, Is.InRange(0.28f, 0.29f));
            director.Tick(3, Idle());
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
            Assert.That(director.Tick(0.9f, Idle()), Is.False);
        }

        [TestCase(CharacterState.Drag)]
        [TestCase(CharacterState.Fall)]
        [TestCase(CharacterState.Interact)]
        public void PhysicalPriorityCancelsGestureAndRequiresFreshRest(CharacterState state)
        {
            ActivityDirector director = Create(0.99f);
            director.Tick(1, Idle());
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Motion));
            director.Tick(0, new ActivityContext(state));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
            Assert.That(director.Tick(100, new ActivityContext(state)), Is.False);
            Assert.That(director.Tick(0.5f, Idle()), Is.False);
        }

        [Test]
        public void PanelPauseOrPreviewPreventsEveryNewActivity()
        {
            ActivityDirector director = Create(0.99f);
            director.Tick(1, Idle());
            var blocked = new ActivityContext(CharacterState.Idle, permitted: false);
            Assert.That(director.Tick(0, blocked), Is.False);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
            Assert.That(director.Tick(100, blocked), Is.False);
            Assert.That(director.Tick(0.9f, Idle()), Is.False);
        }

        [Test]
        public void HoverCancelsGestureAndFreezesTheWaitWithoutStartingAWalk()
        {
            ActivityDirector director = Create(0.99f);
            director.Tick(1, Idle());
            var hovered = new ActivityContext(CharacterState.Idle, hovered: true, motionDuration: 4);
            director.Tick(100, hovered);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
            director.Tick(100, hovered);
            Assert.That(director.Tick(0.9f, Idle()), Is.False);
        }

        [Test]
        public void SittingAllowsProceduralGesturesWithoutWalkingOrReplacingTheSeatPose()
        {
            ActivityDirector director = Create(0.99f);
            var sitting = new ActivityContext(CharacterState.Sit, motionDuration: 4);
            Assert.That(director.Tick(1, sitting), Is.True);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Smile));
            director.Tick(3, sitting);
            director.Tick(1, sitting);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Observe));
        }

        [TestCase(CompanionActivity.Fidget, CharacterState.Idle)]
        [TestCase(CompanionActivity.StandingPose, CharacterState.Idle)]
        [TestCase(CompanionActivity.SeatedPose, CharacterState.Sit)]
        public void LocalBodyGesturesRequireMatchingSupportAndYieldToDrag(CompanionActivity activity, CharacterState required)
        {
            ActivityContext Context(CharacterState state) => new ActivityContext(state, canWalk: false,
                gazeEnabled: false, expressionsEnabled: false, fidgetDuration: activity == CompanionActivity.Fidget ? 10 : 0,
                hasStandingPose: activity == CompanionActivity.StandingPose, hasSeatedPose: activity == CompanionActivity.SeatedPose);
            ActivityDirector director = Create(0.5f);
            Assert.That(director.Tick(1, Context(required == CharacterState.Sit ? CharacterState.Idle : CharacterState.Sit)), Is.False);
            Assert.That(director.Tick(1, Context(required)), Is.True);
            Assert.That(director.Activity, Is.EqualTo(activity));
            Assert.That(director.IsBodyGesture, Is.True);
            director.Tick(0, Context(CharacterState.Drag));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
        }

        [Test]
        public void WavePlaysOnceWhileStandingAndHasAnIndependentCooldown()
        {
            const float seconds = 7.9f;
            var director = Create(0.5f);
            var idle = new ActivityContext(CharacterState.Idle, canWalk: false, gazeEnabled: false,
                expressionsEnabled: false, waveDuration: seconds);
            var seated = new ActivityContext(CharacterState.Sit, gazeEnabled: false,
                expressionsEnabled: false, waveDuration: seconds);
            Assert.That(director.Tick(1, seated), Is.False);
            Assert.That(director.Tick(0, idle), Is.True);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Wave));
            director.Tick(7, idle);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Wave));
            director.Tick(1, idle);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
            var observe = new ActivityContext(CharacterState.Idle, canWalk: false, expressionsEnabled: false, waveDuration: seconds);
            Assert.That(director.Tick(1, observe), Is.True);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Observe));
            director.Tick(4, observe);
            Assert.That(director.Tick(1, idle), Is.False);
            Assert.That(director.Tick(60, idle), Is.True);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Wave));
            director.Tick(0, new ActivityContext(CharacterState.Drag, waveDuration: seconds));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
        }

        [Test]
        public void FloorRestRequiresGroundedAutonomyAndDoesNotEndOnHover()
        {
            var director = Create(0.99f);
            var seated = new ActivityContext(CharacterState.Sit, gazeEnabled: false,
                expressionsEnabled: false, floorRestDuration: 14.7f);
            var idle = new ActivityContext(CharacterState.Idle, gazeEnabled: false,
                expressionsEnabled: false, canWalk: false, floorRestDuration: 14.7f);
            Assert.That(director.Tick(1, seated), Is.False);
            Assert.That(director.Tick(0, idle), Is.True);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.FloorRest));
            director.Tick(2, new ActivityContext(CharacterState.Idle, hovered: true, floorRestDuration: 14.7f));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.FloorRest));
            director.Tick(0, new ActivityContext(CharacterState.Drag, floorRestDuration: 14.7f));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
            var observe = new ActivityContext(CharacterState.Idle, expressionsEnabled: false, canWalk: false,
                floorRestDuration: 14.7f);
            Assert.That(director.Tick(1, observe), Is.True);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Observe));
            director.Tick(4, observe);
            Assert.That(director.Tick(20, idle), Is.False);
            Assert.That(director.Tick(90, idle), Is.True);
            director.Tick(15, idle);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
        }

        [Test]
        public void DisabledFeaturesCannotBeSelectedOrContinueAfterAnOptionChange()
        {
            ActivityDirector director = Create(0.6f);
            director.Tick(1, Idle());
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Observe));
            var restricted = new ActivityContext(CharacterState.Idle, gazeEnabled: false, expressionsEnabled: false);
            director.Tick(0, restricted);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
            director.Tick(1, restricted);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Walk));
        }

        [Test]
        public void TurningOffSpontaneousActivitiesKeepsBasicWalkingAvailable()
        {
            ActivityDirector director = Create(0.99f);
            director.Tick(1, new ActivityContext(CharacterState.Idle, autonomyEnabled: false, motionDuration: 4));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Walk));
            director.Tick(0, new ActivityContext(CharacterState.Walk, walkPlanned: true, autonomyEnabled: false));
            director.Tick(0, new ActivityContext(CharacterState.Idle, autonomyEnabled: false));
            director.Tick(1, new ActivityContext(CharacterState.Idle, autonomyEnabled: false));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Walk));
        }

        [TestCase(0)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void MissingOrInvalidBodyClipFallsBackToAnAvailableActivity(float duration)
        {
            ActivityDirector director = Create(0.99f);
            director.Tick(1, Idle(duration));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Smile));
        }

        [Test]
        public void BodyClipStopsWhenSupportChangesToAWindow()
        {
            ActivityDirector director = Create(0.99f);
            director.Tick(1, Idle());
            director.Tick(0, new ActivityContext(CharacterState.Sit, motionDuration: 4));
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Rest));
        }

        [Test]
        public void CooldownsPreventCyclingBackToTheSameGestureTooSoon()
        {
            ActivityDirector director = Create(0.99f);
            var context = new ActivityContext(CharacterState.Idle, canWalk: false, motionDuration: 4);
            var started = new List<CompanionActivity>();
            for (int index = 0; index < 110; index++)
            {
                if (director.Tick(0.1f, context)) { started.Add(director.Activity); }
            }
            Assert.That(started, Is.EqualTo(new[] { CompanionActivity.Motion, CompanionActivity.Smile, CompanionActivity.Observe }));
        }

        [Test]
        public void AtMostTwoGesturesOccurBeforeReturningToWalking()
        {
            ActivityDirector director = Create(0.99f);
            director.Tick(1, Idle());
            director.Tick(4, Idle());
            director.Tick(1, Idle());
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Smile));
            director.Tick(3, Idle());
            director.Tick(1, Idle());
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Walk));
        }

        [Test]
        public void MotionDoesNotSelectItsOwnWalkWhileTheDirectorOwnsDecisions()
        {
            var motion = new CharacterMotion(new MotionLimits(100, 900, 200, 900), 500, 100, 1000, (min, max) => min);
            motion.Tick(100, selectNextWalk: false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.BeginAutonomousWalk(), Is.True);
            motion.Tick(0.5f, selectNextWalk: false);
            Assert.That(motion.X, Is.LessThan(500));
        }

        [Test]
        public void DirectedHoverPreservesSideWalkPlanAndRemainingMovement()
        {
            var motion = new CharacterMotion(new MotionLimits(100, 900, 200, 900), 500, 100, 1000, (min, max) => min);
            ActivityDirector director = Create(0.99f);
            motion.BeginWalking(-1, 2, WalkStyle.Side);
            motion.Tick(0.5f, selectNextWalk: false);
            float x = motion.X;
            director.Tick(5, new ActivityContext(motion.State, motion.HasWalkPlan, hovered: true, motionDuration: 4));
            motion.Tick(5, true, true, selectNextWalk: false);
            Assert.That(motion.HasWalkPlan, Is.True);
            Assert.That(director.Tick(0.25f, new ActivityContext(motion.State, motion.HasWalkPlan, motionDuration: 4)), Is.False);
            motion.Tick(0.25f, selectNextWalk: false);
            Assert.That(director.Activity, Is.EqualTo(CompanionActivity.Walk));
            Assert.That(motion.Style, Is.EqualTo(WalkStyle.Side));
            Assert.That(motion.X, Is.EqualTo(x - 16.25f).Within(0.01f));
            motion.Tick(1.3f, selectNextWalk: false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [Test]
        public void TenMinutesOfDirectedActivitiesStayExclusiveAndNeverEnableBackward()
        {
            var random = new Random(12345);
            float Range(float min, float max) => min + (max - min) * (float)random.NextDouble();
            var director = new ActivityDirector(Range);
            var motion = new CharacterMotion(new MotionLimits(100, 900, 200, 900), 500, 100, 1000, Range);
            motion.SetWalkVariants(false, true);
            var seen = new HashSet<CompanionActivity>();
            var styles = new HashSet<WalkStyle>();
            for (int frame = 0; frame < 30 * 600; frame++)
            {
                bool started = director.Tick(1f / 30, new ActivityContext(motion.State, motion.HasWalkPlan, motionDuration: 4));
                if (started)
                {
                    seen.Add(director.Activity);
                    if (director.Activity == CompanionActivity.Walk) { Assert.That(motion.BeginAutonomousWalk(), Is.True); }
                }
                Assert.That(director.IsGesture && motion.HasWalkPlan, Is.False, "Body activities must not compete with a walk plan.");
                motion.Tick(1f / 30, pointerOverCharacter: director.IsGesture, selectNextWalk: false);
                if (motion.State == CharacterState.Walk) { styles.Add(motion.Style); }
                Assert.That(motion.X, Is.InRange(100, 900));
            }
            Assert.That(seen, Is.EquivalentTo(new[] { CompanionActivity.Walk, CompanionActivity.Observe, CompanionActivity.Smile, CompanionActivity.Motion }));
            Assert.That(styles, Is.EquivalentTo(new[] { WalkStyle.Forward, WalkStyle.Side }));
        }

        [TestCase(-1)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidTimeIsRejected(float seconds)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Create().Tick(seconds, Idle()));
        }
    }
}
