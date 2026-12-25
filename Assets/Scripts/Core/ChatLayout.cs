using UnityEngine;

namespace DesktopBoni.Core
{
    public readonly struct ChatLayout
    {
        public const float AsideTextWidth = 240;
        public const float AsidePadding = 14;
        public const float AsideCloseSpace = 32;
        public const float AsideVerticalPadding = 10;
        public const float TailWidth = 12;
        private const float ReplyWidth = 352;
        private const float ReplyHeight = 160;
        private const float ReplyPadding = 18;
        private const float ReplyTop = 16;
        private const float ReplyBottom = 14;
        private const float ReplyCloseSpace = 42;
        private const float ReplyFooterSpace = 28;
        internal const float ReplyTextWidth = ReplyWidth - TailWidth - ReplyPadding - ReplyCloseSpace;
        internal const float ReplyTextHeight = ReplyHeight - ReplyTop - ReplyBottom - ReplyFooterSpace;
        internal const float ReplyTailCenter = 55;
        public readonly Rect Input, Bubble, History;
        public readonly bool TailOnRight;
        public readonly float Scale;

        private ChatLayout(Rect input, Rect bubble, Rect history, bool tailOnRight, float scale)
        { Input = input; Bubble = bubble; History = history; TailOnRight = tailOnRight; Scale = scale; }

        public ChatLayout WithReply(Vector2 textSize, bool showFull)
        {
            float width = Mathf.Clamp(textSize.x + ReplyPadding + ReplyCloseSpace + TailWidth, 152, ReplyWidth) * Scale;
            float footer = showFull ? ReplyFooterSpace : 0;
            float height = Mathf.Clamp(textSize.y + ReplyTop + ReplyBottom + footer, 54, ReplyHeight) * Scale;
            float y = Bubble.y + Mathf.Max(0, ReplyTailCenter * Scale - height / 2);
            var bubble = new Rect(TailOnRight ? Bubble.xMax - width : Bubble.xMin, y, width, height);
            return new ChatLayout(Input, bubble, History, TailOnRight, Scale);
        }

        internal static Rect ReplyText(float width, float height, bool showFull) => new Rect(ReplyPadding, ReplyTop,
            width - ReplyPadding - ReplyCloseSpace, height - ReplyTop - ReplyBottom - (showFull ? ReplyFooterSpace : 0));

        internal static Rect ReplyClose(float width) => new Rect(width - 37, 10, 28, 28);

        internal static Rect ReplyFooter(float width, float height) => new Rect(ReplyPadding, height - 32, width - 2 * ReplyPadding, 24);

        public static ChatLayout PlaceAside(Rect workArea, Rect character, Vector2 head, float dpiScale, Vector2 textSize)
        {
            float scale = Mathf.Max(.1f, dpiScale);
            float width = Mathf.Clamp(textSize.x, 34, AsideTextWidth) + AsidePadding + AsideCloseSpace + TailWidth;
            float height = Mathf.Max(38, textSize.y + 2 * AsideVerticalPadding);
            Rect bubble = DesktopMenuLayout.PlaceAround(workArea, character, new Vector2(width, height) * scale, 12 * scale);
            scale = bubble.width / width;
            Rect aligned = bubble;
            aligned.y = Mathf.Clamp(head.y - bubble.height / 2, workArea.yMin + 12,
                Mathf.Max(workArea.yMin + 12, workArea.yMax - bubble.height - 12));
            if (!aligned.Overlaps(character)) { bubble = aligned; }
            return new ChatLayout(default, bubble, default, bubble.center.x < character.center.x, scale);
        }

        // Coordinates use a top-left origin, including monitors with negative origins.
        public static ChatLayout Place(Rect workArea, Rect character, Vector2 head, float dpiScale)
        {
            float scale = Mathf.Min(Mathf.Max(.1f, dpiScale), Mathf.Max(1, workArea.width - 24) / 444,
                Mathf.Max(1, workArea.height - 24) / 240);
            Vector2 size = new Vector2(444, 240) * scale;
            Rect group = DesktopMenuLayout.PlaceAround(workArea, character, size, 16 * scale);
            scale = group.width / 444;
            // Keep the bubble near the head while keeping the entire group on screen.
            float originalY = group.y;
            group.y = Mathf.Clamp(head.y - 54 * scale, workArea.yMin + 12,
                Mathf.Max(workArea.yMin + 12, workArea.yMax - group.height - 12));
            if (group.Overlaps(character)) { group.y = originalY; }
            bool left = group.center.x < character.center.x;
            Rect bubble = new Rect(left ? group.xMax - ReplyWidth * scale : group.xMin, group.y, ReplyWidth * scale, ReplyHeight * scale);
            Rect input = new Rect(group.x, group.y + 176 * scale, group.width, 64 * scale);
            float historyHeight = Mathf.Min(330 * scale, Mathf.Max(1, workArea.height - input.height - 36));
            float above = input.yMin - workArea.yMin - 24;
            float below = workArea.yMax - input.yMax - 24;
            if (input.xMin < character.xMax && input.xMax > character.xMin)
            {
                if (character.yMax < input.yMin) { above = Mathf.Min(above, input.yMin - character.yMax - 24); }
                if (character.yMin > input.yMax) { below = Mathf.Min(below, character.yMin - input.yMax - 24); }
            }
            bool historyAbove = above >= below;
            historyHeight = Mathf.Min(historyHeight, Mathf.Max(1, historyAbove ? above : below));
            Rect history = new Rect(group.x, historyAbove ? input.yMin - 12 - historyHeight : input.yMax + 12,
                group.width, historyHeight);
            return new ChatLayout(input, bubble, history, left, scale);
        }
    }
}
