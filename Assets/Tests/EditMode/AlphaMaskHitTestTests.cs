using DesktopBoni.Window;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class AlphaMaskHitTestTests
    {
        [TestCase(0, 0, false, 10)]
        [TestCase(1, 0, false, 0)]
        [TestCase(0, 1, false, 40)]
        [TestCase(1, 1, false, 255)]
        [TestCase(0, 0, true, 40)]
        [TestCase(1, 0, true, 255)]
        [TestCase(0, 1, true, 10)]
        [TestCase(1, 1, true, 0)]
        public void SamplesCorrectPixelForEitherReadbackOrigin(int x, int y, bool topFirst, int expected)
        {
            Assert.That(AlphaMaskHitTest.Sample(new byte[] { 10, 0, 40, 255 }, 2, 2, x, y, topFirst), Is.EqualTo(expected));
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(2, 0)]
        [TestCase(0, 2)]
        public void OutsideMaskIsTransparent(int x, int y)
        {
            Assert.That(AlphaMaskHitTest.Sample(new byte[] { 255, 255, 255, 255 }, 2, 2, x, y, false), Is.Zero);
        }

        [Test]
        public void MissingOrInvalidMaskCannotCaptureMouse()
        {
            Assert.That(AlphaMaskHitTest.Sample(null, 2, 2, 0, 0, false), Is.Zero);
            Assert.That(AlphaMaskHitTest.Sample(new byte[1], 2, 2, 0, 0, false), Is.Zero);
        }
    }
}
