using DesktopBoni.Window;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class ClickThroughPolicyTests
    {
        [TestCase(0, true, true)]
        [TestCase(23, true, true)]
        [TestCase(24, true, false)]
        [TestCase(255, true, false)]
        [TestCase(255, false, true)]
        public void CapturesOnlyValidOpaquePixels(int alpha, bool validSample, bool expectedClickThrough)
        {
            var policy = new ClickThroughPolicy();
            Assert.That(policy.Evaluate((byte)alpha, 24, validSample, false), Is.EqualTo(expectedClickThrough));
        }

        [Test]
        public void KeepsCharacterPressCapturedUntilRelease()
        {
            var policy = new ClickThroughPolicy();
            Assert.That(policy.Evaluate(255, 24, true, true), Is.False);
            Assert.That(policy.Evaluate(0, 24, false, true), Is.False);
            Assert.That(policy.Evaluate(0, 24, false, false), Is.True);
        }

        [Test]
        public void DoesNotStealPressThatStartedBehindCharacter()
        {
            var policy = new ClickThroughPolicy();
            Assert.That(policy.Evaluate(0, 24, true, true), Is.True);
            Assert.That(policy.Evaluate(255, 24, true, true), Is.True);
            Assert.That(policy.Evaluate(255, 24, true, false), Is.False);
        }

        [Test]
        public void NewPressUsesCurrentPixelAfterPreviousRelease()
        {
            var policy = new ClickThroughPolicy();
            policy.Evaluate(255, 24, true, true);
            policy.Evaluate(0, 24, true, false);
            Assert.That(policy.Evaluate(0, 24, true, true), Is.True);
        }

        [Test]
        public void FullscreenProtectionDiscardsCaptureUntilTheNextFreshPress()
        {
            var policy = new ClickThroughPolicy();
            Assert.That(policy.Evaluate(255, 24, true, true), Is.False);
            Assert.That(policy.Evaluate(255, 24, true, true, inputProtected: true), Is.True);
            Assert.That(policy.Evaluate(255, 24, true, true), Is.True);
            Assert.That(policy.Evaluate(255, 24, true, false), Is.False);
            Assert.That(policy.Evaluate(255, 24, true, true), Is.False);
        }

        [TestCase(-1920, 0, true)]
        [TestCase(-1919, -1, true)]
        [TestCase(-1920, -48, false)]
        [TestCase(-1900, 0, false)]
        [TestCase(0, 1920, false)]
        public void FullscreenRequiresCoverageOfTheMonitorRatherThanJustAnOverlap(int left, int right, bool covers)
        {
            var monitor = new DesktopWindowBounds(0, -1920, -120, 0, 960);
            var window = new DesktopWindowBounds(0, left, -120, right, 960);
            Assert.That(window.Covers(monitor, 2), Is.EqualTo(covers));
        }
    }
}
