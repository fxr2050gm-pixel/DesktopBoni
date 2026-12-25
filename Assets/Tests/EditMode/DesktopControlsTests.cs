using DesktopBoni.Core;
using DesktopBoni.Window;
using NUnit.Framework;
using UnityEngine;

namespace DesktopBoni.Tests
{
    public sealed class DesktopControlsTests
    {
        [Test]
        public void MenuSuspendsMovementWithoutChangingUserPausePreference()
        {
            var state = new DesktopControlState(false);
            state.Apply(DesktopCommand.ToggleMenu);
            Assert.That(state.MovementSuspended, Is.True);
            Assert.That(state.WalkingPaused, Is.False);
            state.Apply(DesktopCommand.CloseMenu);
            Assert.That(state.MovementSuspended, Is.False);
        }

        [Test]
        public void PausedWalkSurvivesClosingAndReopeningMenu()
        {
            var state = new DesktopControlState(false);
            state.Apply(DesktopCommand.ToggleMenu);
            state.Apply(DesktopCommand.ToggleWalk);
            state.Apply(DesktopCommand.CloseMenu);
            state.Apply(DesktopCommand.ToggleMenu);
            Assert.That(state.WalkingPaused, Is.True);
            state.Apply(DesktopCommand.ToggleWalk);
            state.Apply(DesktopCommand.CloseMenu);
            Assert.That(state.WalkingPaused, Is.False);
        }

        [Test]
        public void HiddenCharacterCanAlwaysBeShownAndControlledAgain()
        {
            var state = new DesktopControlState(true);
            state.Apply(DesktopCommand.ToggleWalk);
            state.Apply(DesktopCommand.Hide);
            Assert.That(state.Hidden, Is.True);
            Assert.That(state.MenuOpen, Is.False);
            Assert.That(state.MovementSuspended, Is.True);
            state.Apply(DesktopCommand.ToggleMenu);
            Assert.That(state.Hidden, Is.False);
            Assert.That(state.MenuOpen, Is.True);
            Assert.That(state.WalkingPaused, Is.True);
            Assert.That(state.LowQuality, Is.True);
        }

        [Test]
        public void RecoveryKeepsQualityPinAndWalkPreferences()
        {
            var state = new DesktopControlState(false);
            state.Apply(DesktopCommand.ToggleQuality);
            state.Apply(DesktopCommand.ToggleWalk);
            state.Apply(DesktopCommand.TogglePin);
            state.Apply(DesktopCommand.Hide);
            state.Apply(DesktopCommand.Recover);
            Assert.That(state.Hidden || state.MenuOpen || state.MovementSuspended, Is.False);
            Assert.That(state.LowQuality && state.WalkingPaused, Is.True);
            Assert.That(state.Pinned, Is.False);
        }

        [TestCase(480, 640)]
        [TestCase(240, 320)]
        [TestCase(1920, 1080)]
        public void PopupFitsDifferentViewportSizes(int width, int height)
        {
            var visible = new Rect(0, 0, width, height);
            Rect popup = DesktopMenuLayout.Place(visible);
            Assert.That(visible.Contains(popup.min), Is.True);
            Assert.That(popup.xMax, Is.LessThanOrEqualTo(visible.xMax));
            Assert.That(popup.yMax, Is.LessThanOrEqualTo(visible.yMax));
            Assert.That(popup.width / popup.height, Is.EqualTo(DesktopMenuLayout.Width / DesktopMenuLayout.Height).Within(0.001f));
        }

        [Test]
        public void PopupUsesVisiblePartOfWindowWhenTransparentMarginsAreOffscreen()
        {
            var visible = new Rect(100, 150, 380, 490);
            Rect popup = DesktopMenuLayout.Place(visible);
            Assert.That(popup.xMin, Is.GreaterThanOrEqualTo(visible.xMin));
            Assert.That(popup.yMin, Is.GreaterThanOrEqualTo(visible.yMin));
            Assert.That(popup.xMax, Is.LessThanOrEqualTo(visible.xMax));
            Assert.That(popup.yMax, Is.LessThanOrEqualTo(visible.yMax));
        }

        [Test]
        public void RoundedTransparentCornersDoNotCaptureMouse()
        {
            var rect = new Rect(100, 100, 280, 284);
            Assert.That(DesktopMenuLayout.Contains(rect, new Vector2(101, 101)), Is.False);
            Assert.That(DesktopMenuLayout.Contains(rect, rect.center), Is.True);
            Assert.That(DesktopMenuLayout.Contains(rect, new Vector2(140, 101)), Is.True);
            Assert.That(DesktopMenuLayout.Contains(rect, new Vector2(90, 250)), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RecoveringFromAirOrASeatResetsGravityAndSupport(bool seated)
        {
            var motion = new DesktopBoni.Character.CharacterMotion(new DesktopBoni.Character.MotionLimits(-1800, -100, 200, 1000), -900, 100, 1000, (min, max) => min);
            motion.BeginDrag(-900, 1000);
            motion.DragTo(-900, 400);
            motion.ReleaseDrag();
            if (seated)
            {
                motion.SetPlatforms(new[] { new DesktopPlatform(42, -1100, -600, 600, -1100) }, 150, 20, 250);
                motion.Tick(1);
                Assert.That(motion.State, Is.EqualTo(DesktopBoni.Character.CharacterState.Sit));
            }
            else { motion.Tick(0.1f); }
            motion.ReturnToFloor(-500);
            Assert.That(motion.State, Is.EqualTo(DesktopBoni.Character.CharacterState.Idle));
            Assert.That(motion.X, Is.EqualTo(-500));
            Assert.That(motion.Y, Is.EqualTo(1000));
            Assert.That(motion.VerticalSpeed, Is.Zero);
            Assert.That(motion.SupportId, Is.Null);
        }
    }
}
