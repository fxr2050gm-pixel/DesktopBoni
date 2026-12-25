using UnityEngine;

namespace DesktopBoni.Core
{
    // Geometry is sampled once; translation follows physics, never animated bones/window offsets.
    public sealed class ChatAnchor
    {
        private bool initialized, wasSeated, wasReady, settling;
        private double settleAt;
        private Rect relativeBounds;
        private Vector2 relativeHead;
        public Rect Bounds { get; private set; }
        public Vector2 Head { get; private set; }

        public void Reset() { initialized = false; settling = false; }

        public void Resolve(Rect measuredBounds, Vector2 measuredHead, Vector2 position, bool seated, bool ready, double now)
        {
            bool capture = !initialized || ready != wasReady;
            if (initialized && seated != wasSeated)
            {
                // Wait for the short Sit blend, then adapt once to the new posture.
                settling = true;
                settleAt = now + .45;
            }
            if (settling && now >= settleAt) { capture = true; settling = false; }
            if (capture)
            {
                relativeBounds = new Rect(measuredBounds.position - position, measuredBounds.size);
                relativeHead = measuredHead - position;
                initialized = true;
            }
            wasSeated = seated; wasReady = ready;
            Bounds = new Rect(position + relativeBounds.position, relativeBounds.size);
            Head = position + relativeHead;
        }
    }
}
