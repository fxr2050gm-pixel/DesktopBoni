namespace DesktopBoni.Window
{
    // A visible horizontal segment. OriginX remains the window's actual left edge
    // even when another window hides part of the segment.
    public readonly struct DesktopPlatform
    {
        public long Id { get; }
        public float Left { get; }
        public float Right { get; }
        public float Top { get; }
        public float OriginX { get; }

        public DesktopPlatform(long id, float left, float right, float top, float originX)
        {
            Id = id; Left = left; Right = right; Top = top; OriginX = originX;
        }

        public bool Supports(float x, float halfWidth) => x - halfWidth >= Left && x + halfWidth <= Right;
    }
}
