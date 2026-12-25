namespace DesktopBoni.Input
{
    // Completed clicks only: a drag, long hold or cancellation never counts as a pat.
    public sealed class HeadPatGesture
    {
        private bool pending;
        private float x, y, heldFor, sinceClick = 10;
        private int clicks;
        public void Reset() { pending = false; clicks = 0; sinceClick = 10; }
        public bool Tick(float seconds, bool pressed, bool held, bool released, bool cancelled,
            bool onHead, float pointerX, float pointerY)
        {
            sinceClick += seconds;
            if (sinceClick > .8f) { clicks = 0; }
            if (cancelled) { Reset(); return false; }
            if (pressed)
            {
                pending = onHead; heldFor = 0; x = pointerX; y = pointerY;
                if (!onHead) { clicks = 0; }
            }
            if (!pending) { return false; }
            heldFor += seconds;
            float dx = pointerX - x, dy = pointerY - y;
            if (heldFor > .6f || dx * dx + dy * dy >= 36) { Reset(); return false; }
            if (released)
            {
                pending = false;
                if (!onHead) { Reset(); return false; }
                sinceClick = 0;
                clicks++;
                if (clicks >= 2) { clicks = 0; return true; }
            }
            else if (!held) { Reset(); }
            return false;
        }
    }
}
