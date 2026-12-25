#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace DesktopBoni.Window
{
    internal static class MonitorSnapshot
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public int Size, Width, Height;
            public ushort Planes, Bits;
            public int Compression, ImageSize, XResolution, YResolution, UsedColors, ImportantColors;
        }

        public static string Capture(int left, int top, int width, int height, long monitor, Func<DesktopBoni.AI.ScreenFingerprint, bool> changed)
        {
            if (width <= 0 || height <= 0) { throw Failed(); }
            double factor = Math.Min(1d, 1440d / Math.Max(width, height));
            int w = (int)Math.Round(width * factor), h = (int)Math.Round(height * factor);
            var header = new Header { Size = Marshal.SizeOf<Header>(), Width = w, Height = h, Planes = 1, Bits = 32 };
            IntPtr screen = GetDC(IntPtr.Zero), dc = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
            if (screen == IntPtr.Zero) { throw Failed(); }
            byte[] pixels = new byte[w * h * 4];
            try
            {
                dc = CreateCompatibleDC(screen);
                bitmap = CreateDIBSection(screen, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
                if (dc == IntPtr.Zero || bitmap == IntPtr.Zero || bits == IntPtr.Zero) { throw Failed(); }
                previous = SelectObject(dc, bitmap);
                if (previous == IntPtr.Zero) { throw Failed(); }
                SetStretchBltMode(dc, 4);
                SetBrushOrgEx(dc, 0, 0, IntPtr.Zero);
                if (!StretchBlt(dc, 0, 0, w, h, screen, left, top, width, height, 0x40CC0020) || !GdiFlush())
                { throw Failed(); }
                // A positive DIB height matches Unity's bottom-up pixel order.
                Marshal.Copy(bits, pixels, 0, pixels.Length);
            }
            finally
            {
                if (previous != IntPtr.Zero) { SelectObject(dc, previous); }
                if (bitmap != IntPtr.Zero) { DeleteObject(bitmap); }
                if (dc != IntPtr.Zero) { DeleteDC(dc); }
                ReleaseDC(IntPtr.Zero, screen);
            }
            try
            {
                if (changed != null && !changed(new DesktopBoni.AI.ScreenFingerprint(pixels, w, h, monitor))) { return null; }
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    byte blue = pixels[i]; pixels[i] = pixels[i + 2]; pixels[i + 2] = blue; pixels[i + 3] = 255;
                }
                byte[] jpeg = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_UNorm, (uint)w, (uint)h, 0, 86);
                if (jpeg == null || jpeg.Length == 0) { throw Failed(); }
                try { return Convert.ToBase64String(jpeg); }
                finally { Array.Clear(jpeg, 0, jpeg.Length); }
            }
            finally { Array.Clear(pixels, 0, pixels.Length); }
        }

        private static InvalidOperationException Failed() => new InvalidOperationException("No pude capturar el monitor solicitado.");
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref Header header, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);
        [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
        [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr dc, int x, int y, int w, int h, IntPtr source, int left, int top, int width, int height, uint operation);
        [DllImport("gdi32.dll")] private static extern bool GdiFlush();
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    }
}
#endif
