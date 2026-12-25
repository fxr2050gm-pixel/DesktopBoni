using DesktopBoni.Character;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class CharacterMotionTests
    {
        private static CharacterMotion Create(float x = 500) =>
            new CharacterMotion(new MotionLimits(100, 900, 200, 900), x, 100, 1000, (minimum, maximum) => minimum, 1, 2, 2, 3);

        [Test]
        public void IdleWaitsThenStartsWalking()
        {
            CharacterMotion motion = Create();
            motion.Tick(0.5f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            motion.Tick(0.6f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Walk));
            motion.Tick(0.5f);
            Assert.That(motion.X, Is.EqualTo(450).Within(0.01f));
        }

        [Test]
        public void ExplicitPausePreventsWalkingAndStopsCurrentWalk()
        {
            CharacterMotion motion = Create();
            motion.Tick(10, false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            motion.BeginWalking(1, 2);
            motion.Tick(0.1f, false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.X, Is.EqualTo(500));
        }

        [Test]
        public void HoverResumesTheSameWalkWithoutAnotherIdleDelay()
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(1, 2);
            motion.Tick(0.5f);
            motion.Tick(10, true, true);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.X, Is.EqualTo(550));
            motion.Tick(0.25f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Walk));
            Assert.That(motion.X, Is.EqualTo(575));
            Assert.That(motion.Direction, Is.EqualTo(1));
            motion.Tick(1.3f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle), "Hover must preserve the remaining walk duration.");
        }

        [Test]
        public void HoverPreservesTheIdleCountdown()
        {
            CharacterMotion motion = Create();
            motion.Tick(0.4f);
            motion.Tick(20, true, true);
            motion.Tick(0.59f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            motion.Tick(0.02f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Walk));
        }

        [Test]
        public void ExplicitPauseClearsAHoveredWalk()
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(1, 2);
            motion.Tick(0.1f, true, true);
            motion.Tick(1, false);
            motion.Tick(0.1f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [Test]
        public void HoverDoesNotStopGravityOrRestoreAWalkAfterDragging()
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(1, 2);
            motion.Tick(0.1f, true, true);
            motion.BeginDrag(500, 900);
            motion.DragTo(500, 300);
            motion.ReleaseDrag();
            motion.Tick(0.1f, true, true);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
            Assert.That(motion.Y, Is.GreaterThan(300));
            for (int frame = 0; frame < 20 && motion.State == CharacterState.Fall; frame++) { motion.Tick(0.1f); }
            motion.Tick(0.1f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [TestCase(895, 1, 900, -1)]
        [TestCase(105, -1, 100, 1)]
        public void ReversesAtDesktopEdge(float start, int direction, float expectedX, int expectedDirection)
        {
            CharacterMotion motion = Create(start);
            motion.BeginWalking(direction, 2);
            motion.Tick(0.1f);
            Assert.That(motion.X, Is.EqualTo(expectedX));
            Assert.That(motion.Direction, Is.EqualTo(expectedDirection));
        }

        [Test]
        public void WalkStopsAfterConfiguredDuration()
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(1, 0.2f);
            motion.Tick(0.3f);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [Test]
        public void DragPreservesGrabOffset()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(520, 700);
            motion.DragTo(620, 400);
            Assert.That(motion.X, Is.EqualTo(600));
            Assert.That(motion.Y, Is.EqualTo(600));
            motion.Tick(1);
            Assert.That(motion.Y, Is.EqualTo(600), "El arrastre no debe aplicar gravedad.");
        }

        [Test]
        public void DragUsesActualWindowPositionAfterExternalReposition()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(570, 700, 550, 900);
            motion.DragTo(670, 400);
            Assert.That(motion.X, Is.EqualTo(650));
            Assert.That(motion.Y, Is.EqualTo(600));
        }

        [Test]
        public void HeldDragFollowsSeveralDirectionsAcrossFramesUntilRelease()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(520, 700);
            float[,] pointers = { { 620, 400 }, { 320, 400 }, { 320, 200 }, { 700, 600 } };
            for (int step = 0; step < pointers.GetLength(0); step++)
            {
                for (int frame = 0; frame < 60; frame++)
                {
                    motion.SetLimits(new MotionLimits(100, 900, 200, 900));
                    motion.DragTo(pointers[step, 0], pointers[step, 1]);
                    motion.Tick(1f / 30, false);
                    Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
                    Assert.That(motion.X, Is.EqualTo(pointers[step, 0] - 20));
                    Assert.That(motion.Y, Is.EqualTo(pointers[step, 1] + 200));
                }
            }
            motion.ReleaseDrag();
            Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
        }

        [Test]
        public void DragStaysWithinCharacterLimits()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(500, 900);
            motion.DragTo(-500, -500);
            Assert.That(motion.X, Is.EqualTo(100));
            Assert.That(motion.Y, Is.EqualTo(200));
            motion.DragTo(5000, 5000);
            Assert.That(motion.X, Is.EqualTo(900));
            Assert.That(motion.Y, Is.EqualTo(900));
        }

        [Test]
        public void ReleaseFallsAndLandsWithoutPassingThroughFloor()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(500, 900);
            motion.DragTo(500, 300);
            motion.ReleaseDrag();
            Assert.That(motion.State, Is.EqualTo(CharacterState.Fall));
            motion.Tick(0.1f);
            Assert.That(motion.Y, Is.GreaterThan(300));
            for (int index = 0; index < 15 && motion.State == CharacterState.Fall; index++) { motion.Tick(0.1f); }
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
            Assert.That(motion.Y, Is.EqualTo(900));
            Assert.That(motion.VerticalSpeed, Is.Zero);
        }

        [Test]
        public void ReleaseOnFloorReturnsToIdle()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(500, 700);
            motion.ReleaseDrag();
            Assert.That(motion.State, Is.EqualTo(CharacterState.Idle));
        }

        [Test]
        public void CanCatchAFallingCharacter()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(500, 900);
            motion.DragTo(500, 300);
            motion.ReleaseDrag();
            motion.Tick(0.1f);
            motion.BeginDrag(500, motion.Y);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
            Assert.That(motion.VerticalSpeed, Is.Zero);
            motion.BeginWalking(1, 2);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Drag));
        }

        [Test]
        public void SupportsNegativeMonitorCoordinatesAndNewWorkArea()
        {
            CharacterMotion motion = Create();
            motion.BeginDrag(500, 900);
            motion.SetLimits(new MotionLimits(-1800, -200, 100, 1000));
            motion.DragTo(-1000, 500);
            Assert.That(motion.X, Is.EqualTo(-1000));
            motion.ReleaseDrag();
            for (int index = 0; index < 20 && motion.State == CharacterState.Fall; index++) { motion.Tick(0.1f); }
            Assert.That(motion.Y, Is.EqualTo(1000));
            motion.SetLimits(new MotionLimits(-1800, -200, 100, 800));
            Assert.That(motion.Y, Is.EqualTo(800));
        }

        [Test]
        public void ZeroDeltaDoesNotMoveAndNegativeDeltaIsRejected()
        {
            CharacterMotion motion = Create();
            motion.BeginWalking(1, 2);
            motion.Tick(0);
            Assert.That(motion.X, Is.EqualTo(500));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => motion.Tick(-1));
        }
    }
}
