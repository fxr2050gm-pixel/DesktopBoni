using System.Collections.Generic;
using UniVRM10;

namespace DesktopBoni.Character
{
    public sealed class HeadPatReaction
    {
        private readonly ExpressionCapability happy, xd;
        private double nextAllowed;
        public HeadPatReaction(IEnumerable<ExpressionCapability> entries)
        {
            foreach (var entry in entries)
            {
                if (!entry.Available) { continue; }
                if (!entry.Custom && entry.Key.Equals(ExpressionKey.Happy)) { happy = entry; }
                if (entry.Custom && entry.Key.Name == "XD") { xd = entry; }
            }
        }
        public bool TryBegin(double now, float randomValue, out ExpressionCapability expression)
        {
            expression = null;
            if (now < nextAllowed || happy == null && xd == null) { return false; }
            expression = happy == null ? xd : xd == null ? happy : randomValue < .5f ? happy : xd;
            nextAllowed = now + 5;
            return true;
        }
    }
}
