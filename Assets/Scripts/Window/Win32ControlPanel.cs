#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using DesktopBoni.Core;
using UnityEngine;

namespace DesktopBoni.Window
{
    // A small native popup: opening controls does not enlarge the avatar's render target.
    internal sealed class Win32ControlPanel : IDisposable
    {
        private readonly Action<DesktopCommand> enqueue;
        private readonly IntPtr instance;
        private readonly string className;
        private readonly WindowProcedure procedure;
        private readonly uint processId;
        private readonly Dictionary<uint, IntPtr> brushes = new Dictionary<uint, IntPtr>();
        private readonly Dictionary<long, IntPtr> icons = new Dictionary<long, IntPtr>();
        private IntPtr window, titleFont, bodyFont, smallFont, badgeFont;
        private float scale = 1;
        private int width = 280, height = 284, hover = -1, pressed = -1, keyboard = -1;
        private bool paused, lowQuality, pinned, disposed;
        private string characterName = "Desktop Boni";
        public bool Visible { get; private set; }

        public Win32ControlPanel(IntPtr owner, Action<DesktopCommand> enqueue)
        {
            this.enqueue = enqueue;
            processId = (uint)Process.GetCurrentProcess().Id;
            className = "DesktopBoniControls" + processId;
            instance = GetModuleHandle(null);
            procedure = HandleMessage;
            var definition = new WindowClass
            {
                Size = (uint)Marshal.SizeOf<WindowClass>(), Style = 3, Instance = instance,
                Procedure = Marshal.GetFunctionPointerForDelegate(procedure), ClassName = className,
                Cursor = LoadCursor(IntPtr.Zero, new IntPtr(32512))
            };
            if (RegisterClassEx(ref definition) == 0) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            bool inputTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniInputTest") >= 0;
            window = CreateWindowEx(inputTest ? 0x00040008u : 0x00000088u, className, "Jufufu · controles",
                0x80000000, 0, 0, width, height, owner, IntPtr.Zero, instance, IntPtr.Zero);
            if (window == IntPtr.Zero) { UnregisterClass(className, instance); throw new Win32Exception(Marshal.GetLastWin32Error()); }
            BuildFonts();
        }

        public void Show(Rect model, Rect workArea, float dpiScale)
        {
            Rect placement = DesktopMenuLayout.PlaceAround(workArea, model,
                new Vector2(DesktopMenuLayout.Width, DesktopMenuLayout.Height) * dpiScale, 16 * dpiScale);
            scale = placement.width / DesktopMenuLayout.Width;
            width = Mathf.RoundToInt(placement.width); height = Mathf.RoundToInt(placement.height);
            BuildFonts();
            IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, Mathf.RoundToInt(36 * scale), Mathf.RoundToInt(36 * scale));
            if (SetWindowRgn(window, region, true) == 0) { DeleteObject(region); }
            Visible = true;
            hover = pressed = keyboard = -1;
            SetWindowPos(window, new IntPtr(-1), Mathf.RoundToInt(placement.x), Mathf.RoundToInt(placement.y), width, height, 0x0040);
            SetForegroundWindow(window);
            InvalidateRect(window, IntPtr.Zero, false);
            UnityEngine.Debug.Log($"Panel: rect=({placement.x:F0}, {placement.y:F0}, {placement.width:F0}, {placement.height:F0}); modelo=({model.x:F0}, {model.y:F0}, {model.width:F0}, {model.height:F0}).");
        }

        public void Hide() { if (window != IntPtr.Zero) { Visible = false; ShowWindow(window, 0); } }
        public void Focus() { if (Visible) { SetForegroundWindow(window); } }
        public void UpdateName(string value)
        {
            characterName = value;
            if (Visible) { InvalidateRect(window, IntPtr.Zero, false); }
        }

        public void UpdateState(bool walkingPaused, bool eco, bool alwaysOnTop)
        {
            paused = walkingPaused; lowQuality = eco; pinned = alwaysOnTop;
            if (Visible) { InvalidateRect(window, IntPtr.Zero, false); }
        }

        private static DesktopCommand Command(int index)
        {
            switch (index)
            {
                case 0: return DesktopCommand.ToggleWalk;
                case 1: return DesktopCommand.OpenSettings;
                case 2: return DesktopCommand.Recover;
                case 3: return DesktopCommand.TogglePin;
                case 4: return DesktopCommand.Chat;
                case 5: return DesktopCommand.Exit;
                case 6: return DesktopCommand.CloseMenu;
                default: return DesktopCommand.None;
            }
        }

        private static int Hit(float x, float y)
        {
            if (new Rect(234, 16, 30, 30).Contains(new Vector2(x, y))) { return 6; }
            for (int index = 0; index < 6; index++)
            {
                if (new Rect(18 + index % 3 * 84, 78 + index / 3 * 78, 76, 70).Contains(new Vector2(x, y))) { return index; }
            }
            return -1;
        }

        private IntPtr HandleMessage(IntPtr target, uint message, IntPtr parameter, IntPtr data)
        {
            if (message == 0x000F) { Paint(target); return IntPtr.Zero; }
            if (message == 0x0014) { return new IntPtr(1); }
            if (message == 0x0010) { enqueue(DesktopCommand.CloseMenu); return IntPtr.Zero; }
            if (message == 0x0008 && Visible)
            {
                GetWindowThreadProcessId(parameter, out uint nextProcess);
                if (nextProcess != processId) { enqueue(DesktopCommand.CloseMenu); }
            }
            if (message == 0x0200 || message == 0x0201 || message == 0x0202)
            {
                int hit = Hit(unchecked((short)data.ToInt64()) / scale, unchecked((short)(data.ToInt64() >> 16)) / scale);
                if (message == 0x0200)
                {
                    if (hover != hit) { hover = hit; keyboard = -1; InvalidateRect(target, IntPtr.Zero, false); }
                    var tracking = new MouseTracking { Size = (uint)Marshal.SizeOf<MouseTracking>(), Flags = 2, Window = target };
                    TrackMouseEvent(ref tracking);
                }
                else if (message == 0x0201)
                {
                    pressed = hit;
                    SetCapture(target);
                }
                else
                {
                    int started = pressed;
                    pressed = -1;
                    ReleaseCapture();
                    if (hit >= 0 && started == hit) { enqueue(Command(hit)); }
                }
                return IntPtr.Zero;
            }
            if (message == 0x02A3) { hover = -1; InvalidateRect(target, IntPtr.Zero, false); }
            if (message == 0x0215 || message == 0x001F) { pressed = -1; }
            if (message == 0x0100)
            {
                int key = parameter.ToInt32();
                if (key == 27) { enqueue(DesktopCommand.CloseMenu); return IntPtr.Zero; }
                if (key == 9) { keyboard = (keyboard + 1) % 7; InvalidateRect(target, IntPtr.Zero, false); return IntPtr.Zero; }
                if ((key == 13 || key == 32) && keyboard >= 0) { enqueue(Command(keyboard)); return IntPtr.Zero; }
            }
            return DefWindowProc(target, message, parameter, data);
        }


        private void BuildFonts()
        {
            foreach (IntPtr font in new[] { titleFont, bodyFont, smallFont, badgeFont }) { if (font != IntPtr.Zero) { DeleteObject(font); } }
            titleFont = Font(18, 700); bodyFont = Font(12, 400); smallFont = Font(12, 400); badgeFont = Font(24, 700);
        }

        private IntPtr Font(int size, int weight) => CreateFont(-Mathf.RoundToInt(size * scale), 0, 0, 0, weight,
            0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");

        private static uint NativeColor(uint rgb) => (rgb >> 16 & 255) | (rgb & 0x00FF00) | (rgb & 255) << 16;

        private IntPtr Brush(uint rgb)
        {
            if (!brushes.TryGetValue(rgb, out IntPtr brush)) { brush = CreateSolidBrush(NativeColor(rgb)); brushes.Add(rgb, brush); }
            return brush;
        }

        private RectI Box(float x, float y, float w, float h) => new RectI
        {
            Left = Mathf.RoundToInt(x * scale), Top = Mathf.RoundToInt(y * scale),
            Right = Mathf.RoundToInt((x + w) * scale), Bottom = Mathf.RoundToInt((y + h) * scale)
        };

        private void Round(IntPtr dc, float x, float y, float w, float h, uint color, float radius)
        {
            RectI rect = Box(x, y, w, h);
            IntPtr oldBrush = SelectObject(dc, Brush(color)), oldPen = SelectObject(dc, GetStockObject(8));
            RoundRect(dc, rect.Left, rect.Top, rect.Right, rect.Bottom, Mathf.RoundToInt(radius * 2 * scale), Mathf.RoundToInt(radius * 2 * scale));
            SelectObject(dc, oldBrush); SelectObject(dc, oldPen);
        }

        private void Text(IntPtr dc, string value, float x, float y, float w, float h, IntPtr font, uint color, bool center = false)
        {
            RectI rect = Box(x, y, w, h);
            IntPtr previous = SelectObject(dc, font);
            SetTextColor(dc, NativeColor(color)); SetBkMode(dc, 1);
            DrawText(dc, value, -1, ref rect, 0x8824u | (center ? 1u : 0u));
            SelectObject(dc, previous);
        }

        private IntPtr Icon(MenuIcons.Glyph glyph, uint color)
        {
            long key = (long)color << 8 | (int)glyph;
            if (icons.TryGetValue(key, out IntPtr icon)) { return icon; }
            var mask = new byte[128]; var pixels = new byte[4096];
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    int coverage = 0;
                    for (int sample = 0; sample < 4; sample++)
                    {
                        if (MenuIcons.Ink(glyph, x + (sample % 2 == 0 ? 0.25f : 0.75f), y + (sample < 2 ? 0.25f : 0.75f))) { coverage++; }
                    }
                    int row = 31 - y, index = (row * 32 + x) * 4;
                    if (coverage == 0) { mask[row * 4 + x / 8] |= (byte)(0x80 >> (x % 8)); }
                    pixels[index] = (byte)((color & 255) * coverage / 4);
                    pixels[index + 1] = (byte)((color >> 8 & 255) * coverage / 4);
                    pixels[index + 2] = (byte)((color >> 16 & 255) * coverage / 4);
                    pixels[index + 3] = (byte)(255 * coverage / 4);
                }
            }
            icon = CreateIcon(IntPtr.Zero, 32, 32, 1, 32, mask, pixels);
            icons.Add(key, icon);
            return icon;
        }

        private void Glyph(IntPtr dc, MenuIcons.Glyph glyph, float x, float y, float size, uint color)
        {
            DrawIconEx(dc, Mathf.RoundToInt(x * scale), Mathf.RoundToInt(y * scale), Icon(glyph, color),
                Mathf.RoundToInt(size * scale), Mathf.RoundToInt(size * scale), 0, IntPtr.Zero, 3);
        }

        private void Paint(IntPtr target)
        {
            IntPtr output = BeginPaint(target, out PaintData paint);
            IntPtr dc = CreateCompatibleDC(output), bitmap = CreateCompatibleBitmap(output, Math.Max(1, width), Math.Max(1, height));
            IntPtr previous = SelectObject(dc, bitmap);
            try
            {
                var all = new RectI { Right = width, Bottom = height };
                FillRect(dc, ref all, Brush(0x1E1D27));
                Round(dc, 0, 0, 280, 284, 0x464054, 18); Round(dc, 1, 1, 278, 282, 0x1E1D27, 17);
                Round(dc, 18, 18, 40, 40, 0x5E4B7D, 20);
                Text(dc, characterName.Substring(0, 1).ToUpperInvariant(), 18, 18, 40, 40, badgeFont, 0xF4F0FA, true);
                Text(dc, characterName, 70, 18, 150, 40, titleFont, 0xF4F0FA);
                Glyph(dc, MenuIcons.Glyph.Close, 237, 19, 24, hover == 6 ? 0xFFFFFFu : 0xB2A9C2u);
                for (int index = 0; index < 6; index++)
                {
                    float x = 18 + index % 3 * 84, y = 78 + index / 3 * 78;
                    bool selected = index == 0 && paused || index == 3 && pinned;
                    bool highlighted = hover == index || keyboard == index;
                    Round(dc, x, y, 76, 70, highlighted ? (index == 5 ? 0x54303Du : 0x3D384Bu) : selected ? 0x443758u : 0x2B2935u, 12);
                    string label; MenuIcons.Glyph glyph;
                    switch (index)
                    {
                        case 0: label = paused ? "Reanudar" : "Pausar"; glyph = paused ? MenuIcons.Glyph.Play : MenuIcons.Glyph.Pause; break;
                        case 1: label = "Ajustes"; glyph = MenuIcons.Glyph.Settings; break;
                        case 2: label = "Recuperar"; glyph = MenuIcons.Glyph.Recover; break;
                        case 3: label = pinned ? "Fijada" : "Fijar"; glyph = MenuIcons.Glyph.Pin; break;
                        case 4: label = "Chat"; glyph = MenuIcons.Glyph.Chat; break;
                        default: label = "Salir"; glyph = MenuIcons.Glyph.Power; break;
                    }
                    uint color = index == 5 ? 0xEBA3B0u : selected ? 0xC7B3F0u : 0xDBD5E5u;
                    Glyph(dc, glyph, x + 25, y + 10, 26, color);
                    Text(dc, label, x + 2, y + 43, 72, 20, bodyFont, 0xEEE9F5u, true);
                }
                Round(dc, 18, 236, 244, 1, 0x3A3645, 0);
                Text(dc, "Controles de escritorio", 18, 243, 244, 30, smallFont, 0xBEB6CB, true);
                BitBlt(output, 0, 0, width, height, dc, 0, 0, 0x00CC0020);
            }
            finally { SelectObject(dc, previous); DeleteObject(bitmap); DeleteDC(dc); EndPaint(target, ref paint); }
        }

        public void Dispose()
        {
            if (disposed) { return; }
            disposed = true;
            if (window != IntPtr.Zero) { DestroyWindow(window); window = IntPtr.Zero; }
            foreach (IntPtr font in new[] { titleFont, bodyFont, smallFont, badgeFont }) { if (font != IntPtr.Zero) { DeleteObject(font); } }
            foreach (IntPtr brush in brushes.Values) { DeleteObject(brush); }
            foreach (IntPtr icon in icons.Values) { if (icon != IntPtr.Zero) { DestroyIcon(icon); } }
            UnregisterClass(className, instance);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        {
            public uint Size, Style; public IntPtr Procedure; public int ClassExtra, WindowExtra;
            public IntPtr Instance, Icon, Cursor, Background; public string MenuName, ClassName; public IntPtr SmallIcon;
        }
        [StructLayout(LayoutKind.Sequential)] private struct RectI { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct PaintData
        {
            public IntPtr DC; public int Erase; public RectI Rectangle; public int Restore, Update;
            public uint R0, R1, R2, R3, R4, R5, R6, R7;
        }
        [StructLayout(LayoutKind.Sequential)] private struct MouseTracking { public uint Size, Flags; public IntPtr Window; public uint HoverTime; }
        private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr parameter, IntPtr data);
        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", EntryPoint = "RegisterClassExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WindowClass definition);
        [DllImport("user32.dll", EntryPoint = "UnregisterClassW", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string name, IntPtr instance);
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint extended, string name, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
        [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr parameter, IntPtr data);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr order, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref MouseTracking tracking);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
        [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr window, out PaintData data);
        [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr window, ref PaintData data);
        [DllImport("user32.dll")] private static extern int FillRect(IntPtr dc, ref RectI rect, IntPtr brush);
        [DllImport("user32.dll", EntryPoint = "DrawTextW", CharSet = CharSet.Unicode)] private static extern int DrawText(IntPtr dc, string text, int count, ref RectI rect, uint flags);
        [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int width, int height, uint step, IntPtr brush, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr CreateIcon(IntPtr instance, int width, int height, byte planes, byte bits, byte[] mask, byte[] pixels);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
        [DllImport("gdi32.dll")] private static extern bool RoundRect(IntPtr dc, int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
        [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll", EntryPoint = "CreateFontW", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeout, uint charset, uint outputPrecision, uint clipPrecision, uint quality, uint family, string face);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
    }
}
#endif
