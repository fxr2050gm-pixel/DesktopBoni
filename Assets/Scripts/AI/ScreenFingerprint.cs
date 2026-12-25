using System;

namespace DesktopBoni.AI
{
    // Sample sixteen points per tile before JPEG compression. No full frame is retained.
    public sealed class ScreenFingerprint
    {
        private const int Columns = 64, Rows = 36;
        private readonly byte[] colors = new byte[Columns * Rows * 3];
        private readonly long monitor;
        private readonly int width, height;

        public ScreenFingerprint(byte[] pixels, int width, int height, long monitor)
        {
            this.monitor = monitor;
            this.width = width;
            this.height = height;
            int index = 0;
            for (int row = 0; row < Rows; row++)
            for (int col = 0; col < Columns; col++)
            {
                int b = 0, g = 0, r = 0;
                for (int y = 1; y < 8; y += 2)
                {
                    int offset = (row * 8 + y) * height / (Rows * 8) * width;
                    for (int x = 1; x < 8; x += 2)
                    {
                        int i = (offset + (col * 8 + x) * width / (Columns * 8)) * 4;
                        b += pixels[i]; g += pixels[i + 1]; r += pixels[i + 2];
                    }
                }
                colors[index++] = (byte)(b / 16);
                colors[index++] = (byte)(g / 16);
                colors[index++] = (byte)(r / 16);
            }
        }

        public bool ChangedFrom(ScreenFingerprint prior)
        {
            if (prior == null || monitor != prior.monitor || width != prior.width || height != prior.height) { return true; }
            int changed = 0;
            for (int i = 0; i < colors.Length; i += 3)
            {
                int difference = Math.Abs(colors[i] - prior.colors[i]) + Math.Abs(colors[i + 1] - prior.colors[i + 1])
                    + Math.Abs(colors[i + 2] - prior.colors[i + 2]);
                if (difference >= 48) { changed++; }
            }
            return changed * 100 >= Columns * Rows * 8;
        }
    }
}
