#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DesktopBoni.Window
{
    internal sealed class Win32TrayIcon : IDisposable
    {
        public const uint CallbackMessage = 0x8051;
        private readonly IntPtr owner;
        private readonly Action<DesktopCommand> enqueue;
        private readonly IntPtr icon;
        private NotifyIconData data;
        private bool versionFour;
        private bool disposed;
        private bool paused, lowQuality, hidden;
        public uint TaskbarCreatedMessage { get; }
        public bool Available { get; private set; }

        public Win32TrayIcon(IntPtr owner, Action<DesktopCommand> enqueue)
        {
            this.owner = owner;
            this.enqueue = enqueue;
            TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
            icon = CreateBoniIcon();
            if (icon == IntPtr.Zero) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            data = new NotifyIconData
            {
                Size = (uint)Marshal.SizeOf<NotifyIconData>(), Window = owner, Id = 1,
                Flags = 0x87, Callback = CallbackMessage, Icon = icon, Tip = "Desktop Boni · Jufufu",
                Info = "", InfoTitle = ""
            };
            Recreate();
        }

        public void Recreate()
        {
            if (disposed) { return; }
            data.Version = 0;
            Available = ShellNotifyIcon(0, ref data);
            if (!Available) { return; }
            data.Version = 4;
            versionFour = ShellNotifyIcon(4, ref data);
        }

        public void UpdateStatus(bool walkingPaused, bool isLowQuality, bool isHidden)
        {
            paused = walkingPaused; lowQuality = isLowQuality; hidden = isHidden;
            data.Tip = "Desktop Boni\n" + (hidden ? "Oculta" : paused ? "Caminata pausada" : "Caminata activa");
            if (Available) { ShellNotifyIcon(1, ref data); }
        }

        public void HandleNotification(IntPtr parameter, IntPtr messageData)
        {
            uint message = versionFour ? (uint)(messageData.ToInt64() & 0xFFFF) : unchecked((uint)messageData.ToInt64());
            if (message == 0x0400 || message == 0x0401 || !versionFour && message == 0x0202)
            {
                enqueue(DesktopCommand.ToggleMenu);
            }
            else if (message == 0x007B || !versionFour && message == 0x0205)
            {
                GetCursorPos(out Point position);
                ShowNativeMenu(position);
            }
        }

        private void ShowNativeMenu(Point position)
        {
            IntPtr menu = CreatePopupMenu();
            if (menu == IntPtr.Zero) { return; }
            try
            {
                AppendMenu(menu, 0, new UIntPtr((uint)DesktopCommand.ToggleMenu), "Abrir controles");
                AppendMenu(menu, 0, new UIntPtr((uint)DesktopCommand.Recover), "Mostrar en la barra de tareas");
                AppendMenu(menu, 0, new UIntPtr((uint)DesktopCommand.ToggleWalk), paused ? "Reanudar caminata" : "Pausar caminata");
                AppendMenu(menu, 0, new UIntPtr((uint)DesktopCommand.OpenSettings), "Configuración");
                if (!hidden) { AppendMenu(menu, 0, new UIntPtr((uint)DesktopCommand.Hide), "Ocultar personaje"); }
                AppendMenu(menu, 0x0800, UIntPtr.Zero, null);
                AppendMenu(menu, 0, new UIntPtr((uint)DesktopCommand.Exit), "Salir de Desktop Boni");
                SetForegroundWindow(owner);
                uint selected = TrackPopupMenuEx(menu, 0x0182, position.X, position.Y, owner, IntPtr.Zero);
                PostMessage(owner, 0, IntPtr.Zero, IntPtr.Zero);
                if (selected != 0) { enqueue((DesktopCommand)selected); }
            }
            finally { DestroyMenu(menu); }
        }

        private static IntPtr CreateBoniIcon()
        {
            const int size = 32;
            var andMask = new byte[size * 4];
            var colors = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int row = size - 1 - y;
                    float dx = x - 15.5f, dy = y - 15.5f;
                    if (dx * dx + dy * dy > 225)
                    {
                        andMask[row * 4 + x / 8] |= (byte)(0x80 >> (x % 8));
                        continue;
                    }
                    // A small lavender B, generated locally rather than using a third-party icon.
                    bool stem = x >= 10 && x <= 12 && y >= 7 && y <= 25;
                    float top = (x - 14) * (x - 14) + (y - 12) * (y - 12);
                    float bottom = (x - 14) * (x - 14) + (y - 20) * (y - 20);
                    bool letter = stem || x >= 12 && (top >= 12 && top <= 30 || bottom >= 12 && bottom <= 30);
                    int index = (row * size + x) * 4;
                    colors[index] = letter ? (byte)248 : (byte)124;
                    colors[index + 1] = letter ? (byte)230 : (byte)75;
                    colors[index + 2] = letter ? (byte)225 : (byte)93;
                    colors[index + 3] = 255;
                }
            }
            return CreateIcon(IntPtr.Zero, size, size, 1, 32, andMask, colors);
        }

        public void Dispose()
        {
            if (disposed) { return; }
            disposed = true;
            if (Available) { ShellNotifyIcon(2, ref data); Available = false; }
            if (icon != IntPtr.Zero) { DestroyIcon(icon); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NotifyIconData
        {
            public uint Size;
            public IntPtr Window;
            public uint Id, Flags, Callback;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public uint State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
        [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
        private static extern bool ShellNotifyIcon(uint message, ref NotifyIconData data);
        [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string message);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr CreateIcon(IntPtr instance, int width, int height, byte planes, byte bits, byte[] andBits, byte[] xorBits);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string text);
        [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr parameters);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr parameter, IntPtr data);
    }
}
#endif
