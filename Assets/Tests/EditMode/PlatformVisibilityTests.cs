using System;
using System.Collections.Generic;
using DesktopBoni.Window;
using NUnit.Framework;

namespace DesktopBoni.Tests
{
    public sealed class PlatformVisibilityTests
    {
        private static readonly DesktopWindowBounds Area = new DesktopWindowBounds(0, 0, 0, 1000, 1000);
        private static readonly DesktopWindowBounds Window = new DesktopWindowBounds(42, 100, 400, 900, 800);

        [TestCase(true, false, false, false, true)]
        [TestCase(false, true, false, false, true)]
        [TestCase(true, true, true, false, false)]
        [TestCase(true, false, false, true, false)]
        [TestCase(false, false, false, false, false)]
        public void DesktopOverlaysCannotHideApplicationEdges(bool caption, bool taskbar, bool clickThrough, bool tool, bool expected)
        {
            Assert.That(PlatformVisibility.IsApplicationWindow(caption, taskbar, clickThrough, tool), Is.EqualTo(expected));
        }

        [Test]
        public void UncoveredWindowHasItsWholeTopEdge()
        {
            var edges = new List<DesktopPlatform>();
            PlatformVisibility.AppendVisibleEdge(Window, Area, Array.Empty<DesktopWindowBounds>(), edges);
            Assert.That(edges.Count, Is.EqualTo(1));
            Assert.That(edges[0].Left, Is.EqualTo(100));
            Assert.That(edges[0].Right, Is.EqualTo(900));
        }

        [Test]
        public void CoveringMiddleSplitsEdgeAndRetainsWindowOrigin()
        {
            var edges = new List<DesktopPlatform>();
            PlatformVisibility.AppendVisibleEdge(Window, Area, new[] { new DesktopWindowBounds(9, 300, 100, 600, 600) }, edges);
            Assert.That(edges.Count, Is.EqualTo(2));
            Assert.That(edges[0].Left, Is.EqualTo(100));
            Assert.That(edges[0].Right, Is.EqualTo(300));
            Assert.That(edges[1].Left, Is.EqualTo(600));
            Assert.That(edges[1].Right, Is.EqualTo(900));
            Assert.That(edges[1].OriginX, Is.EqualTo(100));
        }

        [Test]
        public void CompletelyCoveredTopCannotBeUsedAsASeat()
        {
            var edges = new List<DesktopPlatform>();
            PlatformVisibility.AppendVisibleEdge(Window, Area, new[] { new DesktopWindowBounds(9, 0, 0, 1000, 700) }, edges);
            Assert.That(edges, Is.Empty);
        }

        [Test]
        public void WindowBelowEdgeCannotHideIt()
        {
            var edges = new List<DesktopPlatform>();
            PlatformVisibility.AppendVisibleEdge(Window, Area, new[] { new DesktopWindowBounds(9, 0, 401, 1000, 900) }, edges);
            Assert.That(edges.Count, Is.EqualTo(1));
            Assert.That(edges[0].Right, Is.EqualTo(900));
        }

        [Test]
        public void SeveralOccludersCanRemoveAllSegmentsWithoutRemovingPreviousWindows()
        {
            var edges = new List<DesktopPlatform> { new DesktopPlatform(5, 10, 20, 100, 10) };
            PlatformVisibility.AppendVisibleEdge(Window, Area, new[] {
                new DesktopWindowBounds(1, 100, 200, 500, 600), new DesktopWindowBounds(2, 500, 300, 900, 800) }, edges);
            Assert.That(edges.Count, Is.EqualTo(1));
            Assert.That(edges[0].Id, Is.EqualTo(5));
        }

        [Test]
        public void ClipsToMonitorWorkAreaWithNegativeCoordinates()
        {
            var edges = new List<DesktopPlatform>();
            PlatformVisibility.AppendVisibleEdge(new DesktopWindowBounds(42, -2200, 400, -500, 800),
                new DesktopWindowBounds(0, -1920, 0, 0, 1040), Array.Empty<DesktopWindowBounds>(), edges);
            Assert.That(edges[0].Left, Is.EqualTo(-1920));
            Assert.That(edges[0].OriginX, Is.EqualTo(-2200));
        }
    }
}
