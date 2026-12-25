using DesktopBoni.Window;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class PointerPixelMapperTests
    {
        [TestCase(0, 0, 800, 600, 800, 600, 0, 599)]
        [TestCase(799, 599, 800, 600, 800, 600, 799, 0)]
        [TestCase(400, 300, 800, 600, 400, 300, 200, 149)]
        [TestCase(600, 450, 1200, 900, 800, 600, 400, 299)]
        [TestCase(1199, 899, 1200, 900, 800, 600, 799, 0)]
        public void MapsClientCoordinatesToRenderPixels(int x, int y, int width, int height,
            int renderWidth, int renderHeight, int expectedX, int expectedY)
        {
            Assert.That(PointerPixelMapper.TryMap(x, y, width, height, renderWidth, renderHeight,
                out int pixelX, out int pixelY), Is.True);
            Assert.That(pixelX, Is.EqualTo(expectedX));
            Assert.That(pixelY, Is.EqualTo(expectedY));
        }

        [TestCase(-1, 0, 800, 600)]
        [TestCase(0, -1, 800, 600)]
        [TestCase(800, 0, 800, 600)]
        [TestCase(0, 600, 800, 600)]
        [TestCase(0, 0, 0, 600)]
        [TestCase(0, 0, 800, 0)]
        public void RejectsOutsideOrEmptyClients(int x, int y, int width, int height)
        {
            Assert.That(PointerPixelMapper.TryMap(x, y, width, height, 800, 600, out _, out _), Is.False);
        }

        [TestCase(0, 600)]
        [TestCase(800, 0)]
        public void RejectsEmptyRenderTargets(int width, int height)
        {
            Assert.That(PointerPixelMapper.TryMap(0, 0, 800, 600, width, height, out _, out _), Is.False);
        }
    }
}
