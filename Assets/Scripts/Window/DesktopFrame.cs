using UnityEngine;

namespace DesktopBoni.Window
{
    public readonly struct DesktopFrame
    {
        public RectInt Window { get; }
        public RectInt WorkArea { get; }
        public long MonitorId { get; }
        public Vector2 Pointer { get; }
        public Vector2 PressPosition { get; }
        public bool Pressed { get; }
        public bool Held { get; }
        public bool Released { get; }
        public bool Cancelled { get; }

        public DesktopFrame(RectInt window, RectInt workArea, Vector2 pointer, Vector2 pressPosition,
            bool pressed, bool held, bool released, bool cancelled, long monitorId = 0)
        {
            Window = window;
            WorkArea = workArea;
            MonitorId = monitorId;
            Pointer = pointer;
            PressPosition = pressPosition;
            Pressed = pressed;
            Held = held;
            Released = released;
            Cancelled = cancelled;
        }
    }
}
