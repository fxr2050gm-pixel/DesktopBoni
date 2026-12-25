using System;
using DesktopBoni.Character;
using DesktopBoni.Window;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class PlatformMotionTests
    {
        private static readonly DesktopPlatform Seat = new DesktopPlatform(42, 250, 750, 500, 250);

        private static CharacterMotion Create()
        {
            var motion = new CharacterMotion(new MotionLimits(100, 900, 200, 1000), 500, 100, 1000, (min, max) => min);
            motion.SetPlatforms(new[] { Seat }, 150, 20, 250);
            return motion;
        }

        private static void Drop(CharacterMotion motion, float feetY = 400)
        {
            motion.BeginDrag(500, 1000);
            motion.DragTo(500, feetY);
            motion.ReleaseDrag();
        }

        private static CharacterMotion Sit()
        {
            CharacterMotion motion = Create();
            Drop(motion);
            for (int frame = 0; frame < 60 && motion.State == CharacterState.Fall; frame++) { motion.Tick(1f / 30); }
            Assert.That(motion.State, Is.EqualTo(CharacterState.Sit));
            return motion;
        }

        [Test]
        public void LandingUsesPelvisContactAndStopsAtWindowEdge()
        {
            CharacterMotion motion = Sit();
            Assert.That(motion.SupportId, Is.EqualTo(42));
            Assert.That(motion.Y, Is.EqualTo(500));
            Assert.That(motion.VerticalSpeed, Is.Zero);
            motion.Tick(100);
            motion.BeginWalking(1, 2);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Sit));
        }

        [Test]
        public void DragNeverSnapsToAPlatformBeforeRelease()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(500, 1000);
            motion.DragTo(500, 650);
            motion.Tick(2);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
            Assert.That(motion.Y, Is.EqualTo(650));
            Assert.That(motion.SupportId, Is.Null);
        }

        [Test]
        public void ChangingAirbornePoseCannotSkipAnEdgeBetweenFrames()
        {
            CharacterMotion motion = Create();
            Drop(motion, 600);
            motion.Tick(0.1f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
            motion.SetPlatforms(new[] { Seat }, 50, 20, 250);
            motion.Tick(0.01f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Sit));
        }

        [Test]
        public void SweptCollisionChoosesFirstEdgeEvenWhenAFrameCrossesSeveral()
        {
            CharacterMotion motion = Create();
            motion.SetPlatforms(new[] { new DesktopPlatform(9, 250, 750, 700, 250), Seat }, 150, 20, 250);
            Drop(motion);
            motion.Tick(1);
            Assert.That(motion.SupportId, Is.EqualTo(42));
            Assert.That(motion.Y, Is.EqualTo(500));
        }

        [TestCase(700)]
        [TestCase(900)]
        public void ReleasingBelowAnEdgeDoesNotTeleportUpToIt(float feetY)
        {
            CharacterMotion motion = Create();
            Drop(motion, feetY);
            for (int frame = 0; frame < 60 && motion.State == CharacterState.Fall; frame++) { motion.Tick(1f / 30); }
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.Y, Is.EqualTo(1000));
        }

        [Test]
        public void SeatedCharacterFollowsItsMovingWindow()
        {
            CharacterMotion motion = Sit();
            motion.SetPlatforms(new[] { new DesktopPlatform(42, 350, 850, 450, 350) }, 150, 20, 250);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Sit));
            Assert.That(motion.X, Is.EqualTo(600));
            Assert.That(motion.Y, Is.EqualTo(450));
        }

        [Test]
        public void OcclusionChangesDoNotMoveCharacterWithClippedEdge()
        {
            CharacterMotion motion = Sit();
            motion.SetPlatforms(new[] { new DesktopPlatform(42, 450, 750, 500, 250) }, 150, 20, 250);
            Assert.That(motion.X, Is.EqualTo(500));
            Assert.That(motion.State, Is.EqualTo(CharacterState.Sit));
        }

        [Test]
        public void ClosedOrMinimizedSupportFallsFromTheSameRenderedPosition()
        {
            CharacterMotion motion = Sit();
            motion.SetPlatforms(Array.Empty<DesktopPlatform>(), 150, 20, 250);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
            Assert.That(motion.Y, Is.EqualTo(650));
            Assert.That(motion.SupportId, Is.Null);
            for (int frame = 0; frame < 60 && motion.State == CharacterState.Fall; frame++) { motion.Tick(1f / 30); }
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [Test]
        public void HiddenOrShrunkSupportDropsCharacter()
        {
            CharacterMotion motion = Sit();
            motion.SetPlatforms(new[] { new DesktopPlatform(42, 550, 750, 500, 250) }, 150, 20, 250);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
        }

        [Test]
        public void GrabbingASeatConvertsContactToFeetAndPreservesPointerOffset()
        {
            CharacterMotion motion = Sit();
            motion.BeginDrag(520, 400);
            motion.DragTo(620, 300);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
            Assert.That(motion.X, Is.EqualTo(600));
            Assert.That(motion.Y, Is.EqualTo(550));
        }

        [Test]
        public void GrabbingASeatWithNativePositionDoesNotAddSeatHeightTwice()
        {
            CharacterMotion motion = Sit();
            motion.BeginDrag(520, 400, 500, 650);
            motion.DragTo(620, 300);
            Assert.That(motion.Y, Is.EqualTo(550));
        }

        [Test]
        public void SeatMayBeAboveStandingFeetLimitWithoutBeingClampedBackDown()
        {
            var motion = new CharacterMotion(new MotionLimits(100, 900, 650, 1000), 500, 100, 1000, (min, max) => min);
            motion.SetPlatforms(new[] { Seat }, 200, 20, 300);
            Drop(motion, 650);
            motion.Tick(0.5f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Sit));
            motion.SetLimits(new MotionLimits(100, 900, 650, 1000));
            Assert.That(motion.Y, Is.EqualTo(500));
        }

        [TestCase(200, 250, 750)]
        [TestCase(500, 490, 510)]
        [TestCase(900, 250, 750)]
        public void UnreachableOrNarrowEdgesCannotSupportCharacter(float top, float left, float right)
        {
            CharacterMotion motion = Create();
            motion.SetPlatforms(new[] { new DesktopPlatform(1, left, right, top, left) }, 150, 20, 250);
            Drop(motion);
            motion.Tick(1);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [TestCase(24)]
        [TestCase(30)]
        [TestCase(10)]
        [TestCase(10, 490)]
        [TestCase(24, 490)]
        [TestCase(30, 490)]
        public void VisitsWindowByWalkingHoppingAndSnappingToItsChosenEdge(int fps, float top = 790)
        {
            CharacterMotion motion = BeginVisit(top);
            float step = 1f / fps;
            bool sawHop = false, rose = false;
            for (int frame = 0; frame < fps * 5 && motion.State != CharacterState.Sit; frame++)
            {
                motion.Tick(step, selectNextWalk: false);
                Assert.That(motion.X, Is.InRange(500, 674));
                if (!motion.IsHoppingToWindow) { continue; }
                sawHop = true;
                rose |= motion.Y < 1000;
                Assert.That(motion.X, Is.EqualTo(674));
                Assert.That(motion.Y, Is.InRange(974, 1000), "The hop stays near the floor until the seat snap.");
            }
            Assert.That(sawHop && rose, Is.True);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Sit));
            Assert.That(motion.SupportId, Is.EqualTo(81));
            Assert.That(motion.Y, Is.EqualTo(top));

            motion.SetPlatforms(new[] { new DesktopPlatform(81, 665, 865, top + 10, 665) }, 150, 20, 250);
            Assert.That(motion.X, Is.EqualTo(689));
            Assert.That(motion.Y, Is.EqualTo(top + 10));
            motion.Tick(12, selectNextWalk: false);
            Assert.That(motion.IsHoppingOffWindow, Is.True);
            float departureY = motion.Y;
            motion.SetPlatforms(new[] { new DesktopPlatform(82, 620, 865, 825, 620) }, 150, 20, 250);
            motion.Tick(step, selectNextWalk: false);
            Assert.That(motion.Y, Is.LessThan(departureY));
            for (int frame = 0; frame < fps * 3 && !motion.IsLandingFromWindow; frame++)
            {
                motion.Tick(step, selectNextWalk: false);
                Assert.That(motion.SupportId, Is.Null, "A planned descent goes all the way to the taskbar.");
            }
            Assert.That(motion.IsLandingFromWindow, Is.True);
            Assert.That(motion.Y, Is.EqualTo(1000));
            float landingX = motion.X;
            Assert.That(landingX, Is.GreaterThan(689));
            motion.Tick(0.2f, selectNextWalk: false);
            Assert.That(motion.IsLandingFromWindow, Is.True);
            Assert.That(motion.X, Is.EqualTo(landingX));
            motion.Tick(0.3f, selectNextWalk: false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Walk));
            motion.Tick(step, selectNextWalk: false);
            Assert.That(motion.X, Is.GreaterThan(landingX));
            Assert.That(motion.Y, Is.EqualTo(1000));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DepartureRestartsWalkingOnlyWhenItIsAllowed(bool drag)
        {
            CharacterMotion motion = BeginVisit(490);
            motion.Tick(2, selectNextWalk: false);
            motion.Tick(0.4f, selectNextWalk: false);
            motion.Tick(12, selectNextWalk: false);
            Assert.That(motion.IsHoppingOffWindow, Is.True);
            if (drag)
            {
                motion.BeginDrag(motion.X, motion.Y, motion.X, motion.Y);
                Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
                Assert.That(motion.IsLeavingWindow, Is.False);
                motion.DragTo(500, motion.Y);
                motion.ReleaseDrag();
            }
            motion.Tick(2, allowWalking: drag, selectNextWalk: false);
            Assert.That(motion.Y, Is.EqualTo(1000));
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.IsLandingFromWindow, Is.False);
            motion.Tick(1, selectNextWalk: false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [Test]
        public void VisitPausesOnHoverAndAbandonsHiddenOrUnreachableWindow()
        {
            CharacterMotion motion = BeginVisit();
            motion.Tick(1, pointerOverCharacter: true, selectNextWalk: false);
            Assert.That(motion.X, Is.EqualTo(500));
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.HasWalkPlan, Is.True);
            motion.Tick(0.1f, selectNextWalk: false);
            Assert.That(motion.X, Is.EqualTo(510));
            motion.SetPlatforms(new[] { new DesktopPlatform(82, 250, 750, 200, 250) }, 150, 20, 250);
            motion.Tick(0.1f, selectNextWalk: false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.IsVisitingWindow, Is.False);
            Assert.That(motion.CanVisitWindow, Is.False, "The remaining edge does not have enough headroom.");
        }

        [Test]
        public void DisappearingTargetDuringHopReturnsToFloorWithoutCatchingAnotherWindow()
        {
            CharacterMotion motion = BeginVisit(490);
            motion.Tick(2, selectNextWalk: false);
            motion.Tick(0.2f, selectNextWalk: false);
            Assert.That(motion.IsHoppingToWindow, Is.True);
            motion.SetPlatforms(new[] { new DesktopPlatform(82, 650, 850, 805, 650) }, 150, 20, 250);
            for (int frame = 0; frame < 45; frame++) { motion.Tick(1f / 30, selectNextWalk: false); }
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.Y, Is.EqualTo(1000));
        }

        [Test]
        public void DragDuringHopPreventsTheSeatSnap()
        {
            CharacterMotion motion = BeginVisit(490);
            motion.Tick(2, selectNextWalk: false);
            motion.Tick(0.2f, selectNextWalk: false);
            Assert.That(motion.IsHoppingToWindow, Is.True);
            motion.BeginDrag(motion.X, motion.Y, motion.X, motion.Y);
            motion.Tick(0.2f, selectNextWalk: false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
            Assert.That(motion.IsVisitingWindow, Is.False);
            Assert.That(motion.SupportId, Is.Null);
            motion.ReleaseDrag();
            motion.Tick(0.5f, selectNextWalk: false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        private static CharacterMotion BeginVisit(float top = 790)
        {
            CharacterMotion motion = Create();
            motion.SetPlatforms(new[] { new DesktopPlatform(81, 650, 850, top, 650) }, 150, 20, 250);
            Assert.That(motion.BeginWindowVisit(), Is.True);
            return motion;
        }
    }
}
