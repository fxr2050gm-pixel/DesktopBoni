using DesktopBoni.Character;
using DesktopBoni.Input;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class DragGestureTests
    {
        [Test]
        public void ShortClickDoesNotStartDragging()
        {
            var gesture = new DragGesture();
            gesture.Press(500, 700, 500, 900);
            Assert.That(gesture.TryStart(500, 700, false, true, false), Is.False);
            Assert.That(gesture.IsPending, Is.False);
        }

        [Test]
        public void HoldingStillAndSmallPointerJitterRemainAClick()
        {
            var gesture = new DragGesture();
            gesture.Press(500, 700, 500, 900);
            for (int frame = 0; frame < 120; frame++)
            { Assert.That(gesture.TryStart(503, 702, true, false, false), Is.False); }
            Assert.That(gesture.IsPending, Is.True);
        }

        [Test]
        public void MovementStartsOneDragWithTheOriginalGrabOffset()
        {
            var gesture = new DragGesture();
            gesture.Press(-500, 700, -520, 900);
            Assert.That(gesture.TryStart(-494, 700, true, false, false), Is.True);
            Assert.That(gesture.PressX - gesture.OriginX, Is.EqualTo(20));
            Assert.That(gesture.PressY - gesture.OriginY, Is.EqualTo(-200));
            Assert.That(gesture.TryStart(-400, 600, true, false, false), Is.False);
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void ReleaseOrLostCaptureCancelsPendingDrag(bool released, bool cancelled)
        {
            var gesture = new DragGesture();
            gesture.Press(500, 700, 500, 900);
            Assert.That(gesture.TryStart(800, 400, true, released, cancelled), Is.False);
            Assert.That(gesture.TryStart(900, 300, true, false, false), Is.False);
        }

        [Test]
        public void ButtonHeldElsewhereDoesNotStartADragOrInterruptWalking()
        {
            var gesture = new DragGesture();
            var motion = new CharacterMotion(new MotionLimits(100, 900, 200, 900), 500, 100, 1000, (minimum, maximum) => minimum);
            motion.BeginWalking(1, 2);
            Assert.That(gesture.TryStart(200, 300, true, false, false), Is.False);
            motion.Tick(0.5f, true, false);
            Assert.That(motion.State, Is.EqualTo(CharacterState.Walk));
            Assert.That(motion.X, Is.EqualTo(550));
        }
    }
}
