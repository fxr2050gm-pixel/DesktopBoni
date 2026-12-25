using DesktopBoni.Input;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class HeadPatGestureTests
    {
        private static bool Click(HeadPatGesture gesture, bool head = true)
        {
            Assert.That(gesture.Tick(.02f, true, true, false, false, head, 10, 10), Is.False);
            return gesture.Tick(.02f, false, false, true, false, head, 10, 10);
        }
        [Test] public void TwoCompletedHeadClicksTriggerWithoutHolding()
        {
            var gesture = new HeadPatGesture();
            Assert.That(Click(gesture), Is.False); Assert.That(Click(gesture), Is.True);
            Assert.That(Click(gesture), Is.False); Assert.That(Click(gesture), Is.True);
        }
        [Test] public void SlowClicksDoNotAccumulate()
        {
            var gesture = new HeadPatGesture(); Click(gesture);
            gesture.Tick(1, false, false, false, false, false, 10, 10);
            Assert.That(Click(gesture), Is.False);
        }
        [Test] public void FastPressAndReleaseInOneFrameCountsOnlyOnce()
        {
            var gesture = new HeadPatGesture();
            Assert.That(gesture.Tick(.03f, true, false, true, false, true, 10, 10), Is.False);
            Assert.That(gesture.Tick(.03f, true, false, true, false, true, 10, 10), Is.True);
            Assert.That(gesture.Tick(.03f, false, false, true, false, true, 10, 10), Is.False);
        }
        [TestCase(true, false, false, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, true, false)]
        [TestCase(false, false, false, true)]
        public void DragLongHoldCancellationAndBodyClicksBreakSequence(bool drag, bool longHold, bool cancel, bool body)
        {
            var gesture = new HeadPatGesture(); Click(gesture);
            gesture.Tick(.02f, true, true, false, false, !body, 10, 10);
            gesture.Tick(longHold ? 1 : .02f, false, true, false, cancel, true, drag ? 20 : 10, 10);
            Assert.That(gesture.Tick(.02f, false, false, true, false, !body, drag ? 20 : 10, 10), Is.False);
            Assert.That(Click(gesture), Is.False);
        }
        [Test] public void ReleaseOutsideHeadAndResetDoNotTrigger()
        {
            var gesture = new HeadPatGesture(); Click(gesture);
            gesture.Tick(.02f, true, true, false, false, true, 10, 10);
            Assert.That(gesture.Tick(.02f, false, false, true, false, false, 10, 10), Is.False);
            Assert.That(Click(gesture), Is.False);
            gesture.Reset(); Assert.That(Click(gesture), Is.False);
        }
    }
}
