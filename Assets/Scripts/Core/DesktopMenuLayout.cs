using UnityEngine;

namespace DesktopBoni.Core
{
    public static class DesktopMenuLayout
    {
        public const float Width = 280;
        public const float Height = 284;

        public static Rect PlaceAround(Rect workArea, Rect character, Vector2 size, float gap = 16)
        {
            const float margin = 12;
            float scale = Mathf.Min(1, Mathf.Max(1, workArea.width - margin * 2) / size.x,
                Mathf.Max(1, workArea.height - margin * 2) / size.y);
            size *= scale;
            var area = new Rect(workArea.x + margin, workArea.y + margin,
                Mathf.Max(1, workArea.width - margin * 2), Mathf.Max(1, workArea.height - margin * 2));
            float y = Mathf.Clamp(character.center.y - size.y * 0.5f, area.yMin, area.yMax - size.y);
            float x = Mathf.Clamp(character.center.x - size.x * 0.5f, area.xMin, area.xMax - size.x);
            Rect right = new Rect(character.xMax + gap, y, size.x, size.y);
            Rect left = new Rect(character.xMin - gap - size.x, y, size.x, size.y);
            Rect above = new Rect(x, character.yMin - gap - size.y, size.x, size.y);
            Rect below = new Rect(x, character.yMax + gap, size.x, size.y);
            bool preferRight = area.xMax - character.xMax >= character.xMin - area.xMin;
            if (Fits(area, preferRight ? right : left)) { return preferRight ? right : left; }
            if (Fits(area, preferRight ? left : right)) { return preferRight ? left : right; }
            if (Fits(area, above)) { return above; }
            if (Fits(area, below)) { return below; }
            // Very small work areas: shrink into the largest free strip, preserving
            // the panel's proportions and keeping the avatar unobstructed.
            float availableRight = area.xMax - character.xMax - gap;
            float availableLeft = character.xMin - area.xMin - gap;
            float availableAbove = character.yMin - area.yMin - gap;
            float availableBelow = area.yMax - character.yMax - gap;
            float sideScale = Mathf.Max(availableLeft, availableRight) / size.x;
            float verticalScale = Mathf.Max(availableAbove, availableBelow) / size.y;
            float shrink = Mathf.Clamp(Mathf.Max(sideScale, verticalScale), 0.1f, 1);
            size *= shrink;
            y = Mathf.Clamp(character.center.y - size.y * 0.5f, area.yMin, area.yMax - size.y);
            x = Mathf.Clamp(character.center.x - size.x * 0.5f, area.xMin, area.xMax - size.x);
            if (sideScale >= verticalScale)
            {
                return new Rect(availableRight >= availableLeft ? character.xMax + gap : character.xMin - gap - size.x, y, size.x, size.y);
            }
            return new Rect(x, availableAbove >= availableBelow ? character.yMin - gap - size.y : character.yMax + gap, size.x, size.y);
        }

        private static bool Fits(Rect area, Rect panel) => panel.xMin >= area.xMin && panel.yMin >= area.yMin
            && panel.xMax <= area.xMax && panel.yMax <= area.yMax;

        public static Rect Place(Rect visibleArea)
        {
            float scale = Mathf.Min(1, Mathf.Max(1, visibleArea.width - 24) / Width,
                Mathf.Max(1, visibleArea.height - 24) / Height);
            float width = Width * scale;
            float height = Height * scale;
            float x = Mathf.Max(visibleArea.xMin, visibleArea.xMax - width - 12);
            float y = Mathf.Clamp(visibleArea.yMin + visibleArea.height * 0.4f,
                visibleArea.yMin + 12, Mathf.Max(visibleArea.yMin + 12, visibleArea.yMax - height - 12));
            return new Rect(x, y, width, height);
        }

        public static bool Contains(Rect bounds, Vector2 point)
        {
            if (!bounds.Contains(point)) { return false; }
            float radius = 18 * bounds.width / Width;
            float x = Mathf.Clamp(point.x, bounds.xMin + radius, bounds.xMax - radius);
            float y = Mathf.Clamp(point.y, bounds.yMin + radius, bounds.yMax - radius);
            return (point - new Vector2(x, y)).sqrMagnitude <= radius * radius;
        }
    }
}
