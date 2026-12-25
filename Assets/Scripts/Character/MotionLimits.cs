using System;

namespace DesktopBoni.Character
{
    public readonly struct MotionLimits
    {
        public float Left { get; }
        public float Right { get; }
        public float Top { get; }
        public float Floor { get; }

        public MotionLimits(float left, float right, float top, float floor)
        {
            Left = left;
            Right = Math.Max(left, right);
            Floor = floor;
            Top = Math.Min(top, floor);
        }

        public float ClampX(float value) => Math.Max(Left, Math.Min(Right, value));
        public float ClampY(float value) => Math.Max(Top, Math.Min(Floor, value));
    }
}
