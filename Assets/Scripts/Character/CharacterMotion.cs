using System;
using System.Collections.Generic;
using DesktopBoni.Window;

namespace DesktopBoni.Character
{
    // Coordinates are desktop pixels, with Y increasing downwards. Y is the feet
    // while moving, and the seat contact point while supported by a window.
    public sealed class CharacterMotion
    {
        private const float WindowHopDuration = 0.30f;
        private const float WindowHopHeight = 26f;
        private const float WindowDepartureDistance = 22f;
        public const float WindowLandingDuration = 0.45f;
        private enum WindowDescent { None, Hop, Fall, Land }
        private readonly Func<float, float, float> random;
        private float speed;
        private readonly float gravity;
        private readonly float idleMin;
        private readonly float idleMax;
        private readonly float walkMin;
        private readonly float walkMax;
        private MotionLimits limits;
        private float timer;
        private bool pointerPausedWalk;
        private bool backwardAvailable, sideAvailable;
        private WalkStyle previousWalkStyle;
        private float grabOffsetX;
        private float grabOffsetY;
        private IReadOnlyList<DesktopPlatform> platforms = Array.Empty<DesktopPlatform>();
        private DesktopPlatform support;
        private float seatHeight;
        private float seatHalfWidth;
        private float minimumSeatY;
        private float lastAirborneSeatY;
        private DesktopPlatform visitTarget;
        private float visitOffset, visitRemaining, hopElapsed, visitRest;
        private WindowDescent descent;
        private float departureY;
        private bool skipLanding;
        public bool IsVisitingWindow { get; private set; }
        public bool IsHoppingToWindow => IsVisitingWindow && State == CharacterState.Fall;
        public bool IsLeavingWindow => descent != WindowDescent.None;
        public bool IsHoppingOffWindow => descent == WindowDescent.Hop;
        public bool IsLandingFromWindow => descent == WindowDescent.Land;

        public float X { get; private set; }
        public float Y { get; private set; }
        public float VerticalSpeed { get; private set; }
        public int Direction { get; private set; } = -1;
        public WalkStyle Style { get; private set; }
        public float FacingYaw => State != CharacterState.Walk || Style == WalkStyle.Side ? 0
            : (Direction > 0 ? -90 : 90) * (Style == WalkStyle.Backward ? -1 : 1);
        public void SetWalkVariants(bool backward, bool side) { backwardAvailable = backward; sideAvailable = side; }
        public CharacterState State { get; private set; } = CharacterState.Idle;
        public bool HasWalkPlan => State == CharacterState.Walk || pointerPausedWalk;
        public bool CanWalk => limits.Right > limits.Left;
        public long? SupportId => State == CharacterState.Sit ? support.Id : (long?)null;

        public CharacterMotion(MotionLimits limits, float x, float walkSpeed, float fallGravity,
            Func<float, float, float> randomRange, float idleMinimum = 4, float idleMaximum = 9,
            float walkMinimum = 2, float walkMaximum = 5)
        {
            if (walkSpeed <= 0 || fallGravity <= 0 || idleMinimum <= 0 || idleMaximum < idleMinimum ||
                walkMinimum <= 0 || walkMaximum < walkMinimum) { throw new ArgumentOutOfRangeException(nameof(walkSpeed)); }
            this.limits = limits;
            speed = walkSpeed;
            gravity = fallGravity;
            random = randomRange ?? throw new ArgumentNullException(nameof(randomRange));
            idleMin = idleMinimum;
            idleMax = idleMaximum;
            walkMin = walkMinimum;
            walkMax = walkMaximum;
            X = limits.ClampX(x);
            Y = limits.Floor;
            EnterIdle();
        }

        public void SetLimits(MotionLimits value)
        {
            limits = value;
            X = limits.ClampX(X);
            Y = State == CharacterState.Idle || State == CharacterState.Walk ? limits.Floor
                : State == CharacterState.Sit ? Math.Min(Y, limits.Floor) : limits.ClampY(Y);
        }

        public void SetWalkSpeed(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0) { throw new ArgumentOutOfRangeException(nameof(value)); }
            speed = value;
        }

        public void SetPlatforms(IReadOnlyList<DesktopPlatform> value, float heightOfSeat, float halfWidthOfSeat, float topLimit)
        {
            platforms = value ?? Array.Empty<DesktopPlatform>();
            seatHeight = Math.Max(0, heightOfSeat);
            seatHalfWidth = Math.Max(0, halfWidthOfSeat);
            minimumSeatY = topLimit;
            if (State != CharacterState.Sit) { return; }
            for (int index = 0; index < platforms.Count; index++)
            {
                DesktopPlatform candidate = platforms[index];
                float movedX = X + candidate.OriginX - support.OriginX;
                if (candidate.Id != support.Id || !CanSit(candidate, movedX) || movedX != limits.ClampX(movedX)) { continue; }
                X = movedX;
                Y = candidate.Top;
                support = candidate;
                return;
            }
            // Convert the contact point back to the feet without a visual jump.
            bool wasVisiting = IsVisitingWindow;
            CancelWindowVisit();
            Y = limits.ClampY(Y + seatHeight);
            lastAirborneSeatY = Y - seatHeight;
            VerticalSpeed = 0;
            State = CharacterState.Fall;
            skipLanding = wasVisiting;
        }

        private bool CanSit(DesktopPlatform platform, float x) => platform.Top >= minimumSeatY
            && platform.Top + seatHeight < limits.Floor && platform.Supports(x, seatHalfWidth);

        public bool CanVisitWindow => State == CharacterState.Idle && !HasWalkPlan && !IsLeavingWindow && FindWindowSeat(out _, out _);

        private bool FindWindowSeat(out DesktopPlatform target, out float seatX)
        {
            target = default;
            seatX = 0;
            float best = float.PositiveInfinity;
            for (int index = 0; index < platforms.Count; index++)
            {
                DesktopPlatform edge = platforms[index];
                float left = Math.Max(limits.Left, edge.Left + seatHalfWidth + 4);
                float right = Math.Min(limits.Right, edge.Right - seatHalfWidth - 4);
                if (left > right) { continue; }
                float x = Math.Max(left, Math.Min(right, X));
                float distance = Math.Abs(x - X);
                float cost = distance + (limits.Floor - edge.Top - seatHeight) * 0.5f;
                if (!IsReachableSeat(edge, x) || cost >= best) { continue; }
                best = cost;
                target = edge;
                seatX = x;
            }
            return best < float.PositiveInfinity;
        }

        private bool IsReachableSeat(DesktopPlatform edge, float x)
        {
            return seatHeight > 0 && limits.Floor - edge.Top - seatHeight >= 6
                && Math.Abs(x - X) <= Math.Min(420, speed * 4.5f)
                && x == limits.ClampX(x) && CanSit(edge, x);
        }

        public bool BeginWindowVisit()
        {
            if (State != CharacterState.Idle || HasWalkPlan || IsVisitingWindow || IsLeavingWindow ||
                !FindWindowSeat(out visitTarget, out float seatX)) { return false; }
            IsVisitingWindow = true;
            visitOffset = seatX - visitTarget.OriginX;
            visitRemaining = 6;
            State = CharacterState.Walk;
            Style = previousWalkStyle = WalkStyle.Forward;
            Direction = seatX < X ? -1 : 1;
            return true;
        }

        public void CancelWindowVisit()
        {
            if (IsLeavingWindow)
            {
                descent = WindowDescent.None;
                if (State == CharacterState.Fall) { lastAirborneSeatY = Y - seatHeight; }
            }
            if (!IsVisitingWindow) { return; }
            IsVisitingWindow = false;
            if (State == CharacterState.Walk || State == CharacterState.Idle) { EnterIdle(); }
            else if (State == CharacterState.Fall)
            {
                lastAirborneSeatY = Y - seatHeight;
                skipLanding = true;
            }
        }

        private void ApproachWindow(float seconds, bool hovered)
        {
            if (!hovered) { visitRemaining -= seconds; }
            for (int index = 0; index < platforms.Count; index++)
            {
                DesktopPlatform edge = platforms[index];
                float targetX = edge.OriginX + visitOffset;
                if (visitRemaining <= 0 || edge.Id != visitTarget.Id || !IsReachableSeat(edge, targetX)) { continue; }
                if (hovered)
                {
                    State = CharacterState.Idle;
                    pointerPausedWalk = true;
                    return;
                }
                pointerPausedWalk = false;
                float distance = targetX - X;
                if (Math.Abs(distance) > speed * seconds)
                {
                    State = CharacterState.Walk;
                    Direction = distance < 0 ? -1 : 1;
                    X += Direction * speed * seconds;
                    return;
                }
                X = targetX;
                visitTarget = edge;
                hopElapsed = 0;
                VerticalSpeed = 0;
                State = CharacterState.Fall;
                return;
            }
            CancelWindowVisit();
        }

        public void Tick(float seconds, bool allowWalking = true, bool pointerOverCharacter = false, bool selectNextWalk = true)
        {
            if (seconds < 0 || float.IsNaN(seconds) || float.IsInfinity(seconds)) { throw new ArgumentOutOfRangeException(nameof(seconds)); }
            if (State == CharacterState.Drag) { return; }
            if (!allowWalking) { CancelWindowVisit(); }
            if (State == CharacterState.Sit)
            {
                if (IsVisitingWindow && (visitRest -= seconds) <= 0) { StartWindowDescent(); }
                return;
            }
            if (IsVisitingWindow && (State == CharacterState.Walk || State == CharacterState.Idle))
            {
                ApproachWindow(seconds, pointerOverCharacter);
                return;
            }
            if (IsHoppingToWindow && AdvanceWindowHop(seconds)) { return; }
            if (IsHoppingOffWindow)
            {
                float step = Math.Min(seconds, WindowHopDuration - hopElapsed);
                hopElapsed += step;
                X = limits.ClampX(X + Direction * WindowDepartureDistance * step / WindowHopDuration);
                Y = limits.ClampY(departureY - HopLift(hopElapsed));
                if (hopElapsed >= WindowHopDuration) { descent = WindowDescent.Fall; }
                return;
            }
            if (IsLandingFromWindow)
            {
                hopElapsed += seconds;
                if (hopElapsed >= WindowLandingDuration)
                {
                    descent = WindowDescent.None;
                    if (CanWalk)
                    {
                        BeginWalking(Direction, random(walkMin, walkMax));
                        if (pointerOverCharacter) { State = CharacterState.Idle; pointerPausedWalk = true; }
                    }
                }
                return;
            }
            if (State == CharacterState.Fall)
            {
                float previousSeatY = lastAirborneSeatY;
                VerticalSpeed = Math.Min(1800, VerticalSpeed + gravity * seconds);
                Y += VerticalSpeed * seconds;
                lastAirborneSeatY = Y - seatHeight;
                bool landed = false;
                DesktopPlatform landing = default;
                for (int index = 0; !skipLanding && VerticalSpeed >= 0 && index < platforms.Count; index++)
                {
                    DesktopPlatform platform = platforms[index];
                    if (!CanSit(platform, X) || previousSeatY > platform.Top || lastAirborneSeatY < platform.Top) { continue; }
                    if (!landed || platform.Top < landing.Top) { landed = true; landing = platform; }
                }
                if (landed)
                {
                    SitOn(landing);
                    return;
                }
                if (Y >= limits.Floor)
                {
                    bool landedFromWindow = descent == WindowDescent.Fall;
                    Y = limits.Floor;
                    VerticalSpeed = 0;
                    EnterIdle();
                    if (landedFromWindow) { descent = WindowDescent.Land; hopElapsed = 0; }
                }
                return;
            }
            if (!allowWalking)
            {
                if (State == CharacterState.Walk || pointerPausedWalk) { EnterIdle(); }
                return;
            }
            if (pointerOverCharacter)
            {
                if (State == CharacterState.Walk) { pointerPausedWalk = true; State = CharacterState.Idle; }
                return;
            }
            if (pointerPausedWalk) { pointerPausedWalk = false; State = CharacterState.Walk; }
            timer -= seconds;
            if (State == CharacterState.Idle)
            {
                if (selectNextWalk && timer <= 0) { BeginAutonomousWalk(); }
                return;
            }
            X += Direction * speed * (Style == WalkStyle.Forward ? 1 : 0.65f) * seconds;
            if (Style != WalkStyle.Forward && (X <= limits.Left || X >= limits.Right))
            { X = limits.ClampX(X); EnterIdle(); return; }
            if (X <= limits.Left) { X = limits.Left; Direction = 1; }
            if (X >= limits.Right) { X = limits.Right; Direction = -1; }
            if (timer <= 0) { EnterIdle(); }
        }

        private bool AdvanceWindowHop(float seconds)
        {
            for (int index = 0; index < platforms.Count; index++)
            {
                DesktopPlatform edge = platforms[index];
                if (edge.Id != visitTarget.Id || edge.Top != visitTarget.Top || edge.OriginX != visitTarget.OriginX
                    || !CanSit(edge, X)) { continue; }
                hopElapsed += seconds;
                if (hopElapsed >= WindowHopDuration)
                {
                    SitOn(edge);
                    visitRest = random(12, 20);
                }
                else
                {
                    Y = limits.ClampY(limits.Floor - HopLift(hopElapsed));
                }
                return true;
            }
            CancelWindowVisit();
            return false;
        }

        private void StartWindowDescent()
        {
            IsVisitingWindow = false;
            descent = WindowDescent.Hop;
            hopElapsed = 0;
            if (limits.ClampX(X + Direction * WindowDepartureDistance) == X) { Direction = -Direction; }
            Y = departureY = limits.ClampY(Y + seatHeight);
            VerticalSpeed = 0;
            skipLanding = true;
            State = CharacterState.Fall;
        }

        private static float HopLift(float elapsed)
        {
            float progress = elapsed / WindowHopDuration;
            return WindowHopHeight * progress * (2 - progress);
        }

        private void SitOn(DesktopPlatform edge)
        {
            support = edge;
            Y = edge.Top;
            VerticalSpeed = 0;
            State = CharacterState.Sit;
        }

        private WalkStyle ChooseWalkStyle()
        {
            if (previousWalkStyle != WalkStyle.Forward || !backwardAvailable && !sideAvailable) { return WalkStyle.Forward; }
            float choice = random(0, 1);
            if (backwardAvailable && choice < 0.1f) { return WalkStyle.Backward; }
            if (sideAvailable && choice >= 0.1f && choice < 0.3f) { return WalkStyle.Side; }
            return WalkStyle.Forward;
        }

        public bool BeginAutonomousWalk()
        {
            if (State != CharacterState.Idle || HasWalkPlan || IsLeavingWindow || !CanWalk) { return false; }
            int direction = random(0, 1) < 0.5f ? -1 : 1;
            WalkStyle next = ChooseWalkStyle();
            float duration = next == WalkStyle.Forward ? random(walkMin, walkMax)
                : next == WalkStyle.Backward ? random(1, 1.6f) : random(1, 2.2f);
            BeginWalking(direction, duration, next);
            return true;
        }

        public void BeginWalking(int direction, float duration, WalkStyle style = WalkStyle.Forward)
        {
            if (State == CharacterState.Drag || State == CharacterState.Fall || State == CharacterState.Sit || IsLeavingWindow) { return; }
            if (direction == 0 || duration <= 0) { throw new ArgumentOutOfRangeException(nameof(direction)); }
            if (style < WalkStyle.Forward || style > WalkStyle.Side) { throw new ArgumentOutOfRangeException(nameof(style)); }
            Direction = direction < 0 ? -1 : 1;
            Style = previousWalkStyle = style;
            pointerPausedWalk = false;
            timer = duration;
            State = CharacterState.Walk;
        }

        public void BeginDrag(float pointerX, float pointerY)
        {
            if (State == CharacterState.Drag) { return; }
            if (State == CharacterState.Sit) { Y = limits.ClampY(Y + seatHeight); }
            StartDrag(pointerX, pointerY);
        }

        private void StartDrag(float pointerX, float pointerY)
        {
            CancelWindowVisit();
            skipLanding = false;
            pointerPausedWalk = false;
            grabOffsetX = pointerX - X;
            grabOffsetY = pointerY - Y;
            VerticalSpeed = 0;
            State = CharacterState.Drag;
        }

        public void BeginDrag(float pointerX, float pointerY, float actualX, float actualY)
        {
            if (State == CharacterState.Drag) { return; }
            X = limits.ClampX(actualX);
            Y = limits.ClampY(actualY);
            StartDrag(pointerX, pointerY);
        }

        public void DragTo(float pointerX, float pointerY)
        {
            if (State != CharacterState.Drag) { return; }
            X = limits.ClampX(pointerX - grabOffsetX);
            Y = limits.ClampY(pointerY - grabOffsetY);
        }

        public void ReleaseDrag()
        {
            if (State != CharacterState.Drag) { return; }
            VerticalSpeed = 0;
            if (Y >= limits.Floor - 0.5f) { Y = limits.Floor; EnterIdle(); }
            else { lastAirborneSeatY = Y - seatHeight; State = CharacterState.Fall; }
        }

        private void EnterIdle()
        {
            IsVisitingWindow = false;
            descent = WindowDescent.None;
            skipLanding = false;
            pointerPausedWalk = false;
            State = CharacterState.Idle;
            timer = random(idleMin, idleMax);
        }

        public void ReturnToFloor(float x)
        {
            X = limits.ClampX(x);
            Y = limits.Floor;
            VerticalSpeed = 0;
            EnterIdle();
        }
    }
}
