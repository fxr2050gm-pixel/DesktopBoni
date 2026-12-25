using DesktopBoni.Core;
using NUnit.Framework;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class DesktopMenuPlacementTests
    {
        private static readonly Vector2 Size = new Vector2(280, 284);

        [TestCase(1650, 580, 180, 450)]
        [TestCase(20, 580, 180, 450)]
        [TestCase(870, 20, 180, 450)]
        [TestCase(870, 580, 180, 450)]
        public void PopupAvoidsCharacterNearEveryScreenEdge(float x, float y, float width, float height)
        {
            var area = new Rect(0, 0, 1920, 1040);
            var model = new Rect(x, y, width, height);
            Rect popup = DesktopMenuLayout.PlaceAround(area, model, Size);
            Assert.That(popup.Overlaps(model), Is.False);
            Assert.That(popup.xMin, Is.GreaterThanOrEqualTo(area.xMin));
            Assert.That(popup.yMin, Is.GreaterThanOrEqualTo(area.yMin));
            Assert.That(popup.xMax, Is.LessThanOrEqualTo(area.xMax));
            Assert.That(popup.yMax, Is.LessThanOrEqualTo(area.yMax));
        }

        [TestCase(180, 400, 170, 500, true)]
        [TestCase(180, 20, 170, 500, false)]
        public void NarrowMonitorUsesFreeSpaceAboveOrBelow(float x, float y, float width, float height, bool above)
        {
            var area = new Rect(0, 0, 540, 1040);
            var model = new Rect(x, y, width, height);
            Rect popup = DesktopMenuLayout.PlaceAround(area, model, Size);
            Assert.That(popup.Overlaps(model), Is.False);
            Assert.That(above ? popup.yMax <= model.yMin : popup.yMin >= model.yMax, Is.True);
        }

        [Test]
        public void NegativeMonitorCoordinatesKeepPopupOnTheSameMonitor()
        {
            var area = new Rect(-1920, 0, 1920, 1040);
            var model = new Rect(-200, 580, 180, 450);
            Rect popup = DesktopMenuLayout.PlaceAround(area, model, Size);
            Assert.That(popup.Overlaps(model), Is.False);
            Assert.That(popup.xMin, Is.GreaterThanOrEqualTo(-1920));
            Assert.That(popup.xMax, Is.LessThanOrEqualTo(0));
        }

        [Test]
        public void LargeDpiPanelStillFitsWithoutCoveringAvatar()
        {
            var area = new Rect(0, 0, 1920, 1040);
            var model = new Rect(1650, 500, 250, 530);
            Rect popup = DesktopMenuLayout.PlaceAround(area, model, Size * 1.5f, 24);
            Assert.That(popup.width, Is.EqualTo(420));
            Assert.That(popup.Overlaps(model), Is.False);
            Assert.That(popup.yMax, Is.LessThanOrEqualTo(area.yMax));
        }

        [Test]
        public void CrowdedPortraitScreenUsesSmallerPanelInFreeStrip()
        {
            var area = new Rect(0, 0, 540, 1040);
            var model = new Rect(180, 260, 170, 500);
            Rect popup = DesktopMenuLayout.PlaceAround(area, model, Size);
            Assert.That(popup.width, Is.LessThan(Size.x));
            Assert.That(popup.Overlaps(model), Is.False);
            Assert.That(popup.xMin, Is.GreaterThanOrEqualTo(area.xMin));
            Assert.That(popup.yMax, Is.LessThanOrEqualTo(area.yMax));
        }
    }
}
