namespace DesktopBoni.Window
{
    public readonly struct DesktopWindowBounds
    {
        public long Id { get; }
        public float Left { get; }
        public float Top { get; }
        public float Right { get; }
        public float Bottom { get; }

        public DesktopWindowBounds(long id, float left, float top, float right, float bottom)
        {
            Id = id; Left = left; Top = top; Right = right; Bottom = bottom;
        }

        public bool Covers(DesktopWindowBounds area, float tolerance) =>
            Right > Left && Bottom > Top && area.Right > area.Left && area.Bottom > area.Top
            && Left <= area.Left + tolerance && Top <= area.Top + tolerance
            && Right >= area.Right - tolerance && Bottom >= area.Bottom - tolerance;
    }
}
