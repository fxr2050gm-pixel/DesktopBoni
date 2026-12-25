using System;

namespace DesktopBoni.Character
{
    public sealed class BlinkCycle
    {
        private readonly Func<float, float, float> random;
        private float wait, elapsed = -1;
        public BlinkCycle(Func<float, float, float> randomRange)
        { random = randomRange ?? throw new ArgumentNullException(nameof(randomRange)); wait = random(2.5f, 5.5f); }
        public float Tick(float seconds, bool enabled)
        {
            if (seconds < 0 || float.IsNaN(seconds) || float.IsInfinity(seconds)) { throw new ArgumentOutOfRangeException(nameof(seconds)); }
            if (!enabled) { elapsed = -1; wait = 2.5f; return 0; }
            if (elapsed < 0)
            {
                wait -= seconds;
                if (wait > 0) { return 0; }
                elapsed = 0;
            }
            else { elapsed += seconds; }
            if (elapsed < 0.09f) { return elapsed / 0.09f; }
            if (elapsed < 0.13f) { return 1; }
            if (elapsed < 0.26f) { return 1 - (elapsed - 0.13f) / 0.13f; }
            elapsed = -1; wait = random(2.5f, 5.5f); return 0;
        }
    }
}
