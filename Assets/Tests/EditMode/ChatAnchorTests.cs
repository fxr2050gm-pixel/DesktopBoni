using DesktopBoni.Core;
using NUnit.Framework;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class ChatAnchorTests
    {
        private static readonly Rect Body = new Rect(1575, 650, 163, 380);
        private static readonly Vector2 Head = new Vector2(1655, 695);
        private static readonly Vector2 Position = new Vector2(1655, 1030);

        [Test]
        public void BreathingHeadSwayAndWindowCompensationCannotMoveAnyChatPanel()
        {
            var anchor = new ChatAnchor();
            anchor.Resolve(Body, Head, Position, false, true, 0);
            Rect workArea = new Rect(0, 0, 1920, 1040);
            ChatLayout initial = ChatLayout.Place(workArea, anchor.Bounds, anchor.Head, 1);
            for (int i = 1; i < 300; i++)
            {
                float sway = Mathf.Sin(i * .2f) * 9;
                anchor.Resolve(new Rect(Body.x + sway, Body.y - sway, Body.width + sway, Body.height - sway),
                    Head + new Vector2(sway * 2, -sway), Position, false, true, i * .1);
                ChatLayout current = ChatLayout.Place(workArea, anchor.Bounds, anchor.Head, 1);
                Assert.That(current.Input, Is.EqualTo(initial.Input));
                Assert.That(current.Bubble, Is.EqualTo(initial.Bubble));
                Assert.That(current.History, Is.EqualTo(initial.History));
            }
        }

        [Test]
        public void SmallRealMovementIsFollowedWithoutADeadZone()
        {
            var anchor = new ChatAnchor();
            anchor.Resolve(Body, Head, Position, false, true, 0);
            Vector2 delta = new Vector2(.5f, -1);
            anchor.Resolve(new Rect(100, 100, 80, 120), Vector2.zero, Position + delta, false, true, .1);
            Assert.That(anchor.Bounds.position, Is.EqualTo(Body.position + delta));
            Assert.That(anchor.Bounds.size, Is.EqualTo(Body.size));
            Assert.That(anchor.Head, Is.EqualTo(Head + delta));
        }

        [Test]
        public void DragFallAndMovementToNegativeMonitorFollowLogicalPosition()
        {
            var anchor = new ChatAnchor();
            anchor.Resolve(Body, Head, Position, false, true, 0);
            Vector2 destination = new Vector2(-1500, 450);
            anchor.Resolve(Body, Head, destination, false, true, 1);
            Assert.That(anchor.Head, Is.EqualTo(Head + destination - Position));
            Assert.That(anchor.Bounds.position, Is.EqualTo(Body.position + destination - Position));
        }

        [Test]
        public void SitAdaptsOnceAfterBlendThenIgnoresSeatedBreathing()
        {
            var anchor = new ChatAnchor();
            anchor.Resolve(Body, Head, Position, false, true, 0);
            Rect seated = new Rect(1570, 800, 180, 220);
            Vector2 seatedHead = new Vector2(1650, 830);
            anchor.Resolve(seated, seatedHead, Position, true, true, 1);
            Assert.That(anchor.Head, Is.EqualTo(Head));
            anchor.Resolve(seated, seatedHead, Position, true, true, 1.5);
            Assert.That(anchor.Head, Is.EqualTo(seatedHead));
            anchor.Resolve(Body, Head, Position, true, true, 3);
            Assert.That(anchor.Bounds, Is.EqualTo(seated));
            Assert.That(anchor.Head, Is.EqualTo(seatedHead));
        }

        [Test]
        public void PhysicsInitializationRebindsInsteadOfUsingZeroAsAnOldPosition()
        {
            var anchor = new ChatAnchor();
            anchor.Resolve(Body, Head, Vector2.zero, false, false, 0);
            anchor.Resolve(Body, Head, Position, false, true, .1);
            Assert.That(anchor.Bounds, Is.EqualTo(Body));
            Assert.That(anchor.Head, Is.EqualTo(Head));
        }

        [Test]
        public void ReopeningOrViewportResizeCanExplicitlyCaptureNewGeometry()
        {
            var anchor = new ChatAnchor();
            anchor.Resolve(Body, Head, Position, false, true, 0);
            var changed = new Rect(200, 200, 300, 600);
            anchor.Reset();
            anchor.Resolve(changed, new Vector2(350, 230), Position, false, true, 1);
            Assert.That(anchor.Bounds, Is.EqualTo(changed));
            Assert.That(anchor.Head, Is.EqualTo(new Vector2(350, 230)));
        }
    }
}
