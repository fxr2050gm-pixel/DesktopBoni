using UnityEngine;

namespace DesktopBoni.Character
{
    public static class GazeMath
    {
        // Client coordinates have a top-left origin, including on negative-coordinate monitors.
        public static Vector2 FromClientPoint(Vector2 pointer, Vector2 head, Vector2 size)
        {
            if (size.x <= 0 || size.y <= 0 || !Finite(pointer.x) || !Finite(pointer.y)) { return Vector2.zero; }
            return new Vector2(Mathf.Clamp((pointer.x - head.x) / (size.x * 0.8f), -1, 1),
                Mathf.Clamp((head.y - pointer.y) / (size.y * 0.8f), -1, 1));
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
