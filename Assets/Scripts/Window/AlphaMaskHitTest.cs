namespace DesktopBoni.Window
{
    public static class AlphaMaskHitTest
    {
        public static byte Sample(byte[] alpha, int width, int height, int x, int y, bool topRowFirst)
        {
            if (alpha == null || width <= 0 || height <= 0 || (long)width * height > alpha.Length ||
                x < 0 || y < 0 || x >= width || y >= height) { return 0; }
            int row = topRowFirst ? height - 1 - y : y;
            return alpha[row * width + x];
        }
    }
}
