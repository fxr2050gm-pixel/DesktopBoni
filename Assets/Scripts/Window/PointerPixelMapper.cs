namespace DesktopBoni.Window
{
    public static class PointerPixelMapper
    {
        public static bool TryMap(int clientX, int clientY, int clientWidth, int clientHeight,
            int renderWidth, int renderHeight, out int pixelX, out int pixelY)
        {
            pixelX = 0;
            pixelY = 0;
            if (clientWidth <= 0 || clientHeight <= 0 || renderWidth <= 0 || renderHeight <= 0 ||
                clientX < 0 || clientY < 0 || clientX >= clientWidth || clientY >= clientHeight)
            {
                return false;
            }

            // Win32 uses a top-left origin. Unity texture sampling uses bottom-left coordinates.
            pixelX = (int)((long)clientX * renderWidth / clientWidth);
            pixelY = renderHeight - 1 - (int)((long)clientY * renderHeight / clientHeight);
            return true;
        }
    }
}
