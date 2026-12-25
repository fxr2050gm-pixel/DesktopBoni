using System;

namespace DesktopBoni.Input
{
    public sealed class DragGesture
    {
        private readonly float minimumDistanceSquared;
        public bool IsPending { get; private set; }
        public float PressX { get; private set; }
        public float PressY { get; private set; }
        public float OriginX { get; private set; }
        public float OriginY { get; private set; }

        public DragGesture(float minimumDistance = 6)
        {
            if (minimumDistance <= 0 || float.IsNaN(minimumDistance) || float.IsInfinity(minimumDistance))
            { throw new ArgumentOutOfRangeException(nameof(minimumDistance)); }
            minimumDistanceSquared = minimumDistance * minimumDistance;
        }

        public void Press(float pointerX, float pointerY, float originX, float originY)
        {
            PressX = pointerX; PressY = pointerY;
            OriginX = originX; OriginY = originY;
            IsPending = true;
        }

        public bool TryStart(float pointerX, float pointerY, bool held, bool released, bool cancelled)
        {
            if (!IsPending) { return false; }
            if (!held || released || cancelled) { Cancel(); return false; }
            float x = pointerX - PressX, y = pointerY - PressY;
            if (x * x + y * y < minimumDistanceSquared) { return false; }
            IsPending = false;
            return true;
        }

        public void Cancel() { IsPending = false; }
    }
}
