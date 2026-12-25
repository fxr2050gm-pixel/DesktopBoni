using System;
using System.Collections.Generic;

namespace DesktopBoni.Window
{
    public static class PlatformVisibility
    {
        public static bool IsApplicationWindow(bool hasCaption, bool hasTaskbarStyle, bool isClickThrough, bool isToolWindow) =>
            !isClickThrough && !isToolWindow && (hasCaption || hasTaskbarStyle);

        // Call from front to back. Only previously visited windows can hide this edge.
        public static void AppendVisibleEdge(DesktopWindowBounds window, DesktopWindowBounds workArea,
            IReadOnlyList<DesktopWindowBounds> occluders, List<DesktopPlatform> output)
        {
            if (window.Top <= workArea.Top || window.Top >= workArea.Bottom) { return; }
            float left = Math.Max(window.Left, workArea.Left);
            float right = Math.Min(window.Right, workArea.Right);
            if (right <= left) { return; }
            int first = output.Count;
            output.Add(new DesktopPlatform(window.Id, left, right, window.Top, window.Left));
            for (int obstacleIndex = 0; obstacleIndex < occluders.Count; obstacleIndex++)
            {
                DesktopWindowBounds obstacle = occluders[obstacleIndex];
                if (obstacle.Top > window.Top || obstacle.Bottom <= window.Top) { continue; }
                for (int index = output.Count - 1; index >= first; index--)
                {
                    DesktopPlatform edge = output[index];
                    if (obstacle.Right <= edge.Left || obstacle.Left >= edge.Right) { continue; }
                    bool hasLeft = obstacle.Left > edge.Left;
                    bool hasRight = obstacle.Right < edge.Right;
                    if (!hasLeft && !hasRight) { output.RemoveAt(index); }
                    else if (hasLeft)
                    {
                        output[index] = new DesktopPlatform(edge.Id, edge.Left, obstacle.Left, edge.Top, edge.OriginX);
                        if (hasRight) { output.Add(new DesktopPlatform(edge.Id, obstacle.Right, edge.Right, edge.Top, edge.OriginX)); }
                    }
                    else { output[index] = new DesktopPlatform(edge.Id, obstacle.Right, edge.Right, edge.Top, edge.OriginX); }
                }
            }
        }
    }
}
