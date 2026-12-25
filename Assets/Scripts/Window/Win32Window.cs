#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace DesktopBoni.Window
{
    internal sealed class Win32Window : IDisposable
    {
        private const int StyleIndex = -16;
        private const int ExtendedStyleIndex = -20;
        private const int WindowProcedureIndex = -4;
        private const int ExitHotKeyId = 0xB061;
        private const int MenuHotKeyId = 0xB062;
        private const uint HotKeyMessage = 0x0312;
        private const long BorderStyle = 0x00CF0000L;
        private const long PopupStyle = 0x80000000L;
        private const long LayeredStyle = 0x00080000L;
        private const long TransparentStyle = 0x00000020L;
        private const long ToolWindowStyle = 0x00000080L;
        private const long AppWindowStyle = 0x00040000L;
        private const long TopmostStyle = 0x00000008L;
        private const long CaptionStyle = 0x00C00000L;
        private const uint NoActivate = 0x0010;
        private const uint FrameChanged = 0x0020;
        private readonly IntPtr handle;
        private readonly long originalStyle;
        private readonly long originalExtendedStyle;
        private readonly Rect originalRect;
        private readonly Rect originalClientRect;
        private bool isDisposed;
        private bool isClickThrough = true;
        private WindowProcedure messageHandler;
        private IntPtr previousWindowProcedure;
        private bool hotKeyRegistered;
        private bool menuHotKeyRegistered;
        private bool overlayOpen;
        private Win32TrayIcon tray;
        private Win32ControlPanel controlPanel;
        private Win32SettingsPanel settingsPanel;
        public int SelectedVoiceKey => settingsPanel?.SelectedVoiceKey ?? 0;
        private Win32ChatWindow chat;
        private readonly DesktopBoni.Core.ChatAnchor chatAnchor = new DesktopBoni.Core.ChatAnchor();
        private Vector2 chatViewportSize;
        private string characterName = "Desktop Boni";
        private readonly Queue<DesktopCommand> commands = new Queue<DesktopCommand>(16);
        private bool mouseCaptured;
        private bool pressPending;
        private bool releasePending;
        private bool cancelPending;
        private Point pressPosition;
        private IntPtr cachedMonitor;
        private Rect cachedWorkArea;
        private float nextWorkAreaRefresh;
        private int lastX = int.MinValue;
        private int lastY = int.MinValue;
        private readonly Func<int, int, int, int, bool> hitTest;
        private readonly Func<int, int, int, int, bool> overlayHitTest;
        private readonly List<DesktopPlatform> platforms = new List<DesktopPlatform>(32);
        private readonly List<DesktopWindowBounds> occluders = new List<DesktopWindowBounds>(32);
        private readonly StringBuilder platformClassName = new StringBuilder(128);
        private readonly StringBuilder foregroundClassName = new StringBuilder(32);
        private readonly EnumWindowsCallback platformEnumerator;
        private readonly uint ownProcessId;
        private readonly bool platformDiagnostics;
        private int lastPlatformCount = -1;
        private IntPtr lastForeground;
        private IntPtr fullscreenMonitor;
        private double nextFullscreenCheck;
        private bool inputProtected;
        private bool foregroundIsLeagueGame;

        public bool IsExitRequested { get; private set; }
        public bool IsMouseCaptured => mouseCaptured;
        public System.Threading.Tasks.Task<string> CaptureMonitorAsync(bool primary, Func<DesktopBoni.AI.ScreenFingerprint, bool> changed)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            // Windows places the primary monitor at desktop origin, including negative-coordinate layouts.
            const uint primaryFlag = 1;
            IntPtr monitor = primary ? MonitorFromPoint(default, 0) : MonitorFromWindow(handle, 0);
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) || (primary && (info.Flags & primaryFlag) == 0))
            { throw new InvalidOperationException(primary ? "No pude identificar el monitor principal." : "No pude identificar el monitor del personaje."); }
            Rect bounds = info.Monitor;
            return System.Threading.Tasks.Task.Run(() => MonitorSnapshot.Capture(bounds.Left, bounds.Top,
                bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, monitor.ToInt64(), changed));
        }

        public bool CoversFullscreenMonitor => inputProtected && MonitorFromWindow(handle, 0) == fullscreenMonitor;
        public IReadOnlyList<DesktopPlatform> Platforms => platforms;
        public bool IsPlatformMinimizedOrClosed(long id)
        {
            var platform = new IntPtr(id);
            return !IsWindow(platform) || IsIconic(platform);
        }
        public bool CanRecoverHidden => menuHotKeyRegistered || tray != null && tray.Available;

        private Win32Window(IntPtr handle, Func<int, int, int, int, bool> hitTest, Func<int, int, int, int, bool> overlayHitTest)
        {
            this.handle = handle;
            this.hitTest = hitTest;
            this.overlayHitTest = overlayHitTest;
            ownProcessId = (uint)Process.GetCurrentProcess().Id;
            platformDiagnostics = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniInputTest") >= 0;
            platformEnumerator = CollectPlatform;
            originalStyle = GetStyle(handle, StyleIndex);
            originalExtendedStyle = GetStyle(handle, ExtendedStyleIndex);
            if (!GetWindowRect(handle, out originalRect)) { throw new Win32Exception(); }
            if (!GetClientRect(handle, out originalClientRect)) { throw new Win32Exception(); }
        }

        public static Win32Window Create(Func<int, int, int, int, bool> hitTest, Func<int, int, int, int, bool> overlayHitTest)
        {
            uint processId = (uint)Process.GetCurrentProcess().Id;
            IntPtr playerWindow = IntPtr.Zero;
            var className = new StringBuilder(128);
            EnumWindows((candidate, unused) =>
            {
                GetWindowThreadProcessId(candidate, out uint owner);
                if (owner != processId || !IsWindowVisible(candidate)) { return true; }
                GetClassName(candidate, className, className.Capacity);
                if (className.ToString() != "UnityWndClass") { return true; }
                playerWindow = candidate;
                return false;
            }, IntPtr.Zero);

            if (playerWindow == IntPtr.Zero) { throw new InvalidOperationException("No se encontró la ventana del reproductor Unity."); }
            var window = new Win32Window(playerWindow, hitTest, overlayHitTest);
            try
            {
                window.Apply();
                return window;
            }
            catch
            {
                window.Dispose();
                throw;
            }
        }

        private void Apply()
        {
            Marshal.ThrowExceptionForHR(DwmIsCompositionEnabled(out bool compositionEnabled));
            if (!compositionEnabled) { throw new InvalidOperationException("La composición de escritorio está desactivada."); }
            SetStyle(handle, StyleIndex, (originalStyle & ~BorderStyle) | PopupStyle);
            bool inputTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniInputTest") >= 0;
            long extended = originalExtendedStyle | LayeredStyle | TransparentStyle;
            SetStyle(handle, ExtendedStyleIndex, inputTest
                ? (extended | AppWindowStyle) & ~ToolWindowStyle
                : (extended | ToolWindowStyle) & ~AppWindowStyle);
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            Marshal.ThrowExceptionForHR(DwmExtendFrameIntoClientArea(handle, ref margins));

            var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            IntPtr monitor = MonitorFromWindow(handle, 2);
            if (!GetMonitorInfo(monitor, ref monitorInfo)) { throw new Win32Exception(); }
            // Preserve the render size, excluding borders removed from the original window.
            int width = Math.Min(originalClientRect.Right - originalClientRect.Left, monitorInfo.Work.Right - monitorInfo.Work.Left);
            int height = Math.Min(originalClientRect.Bottom - originalClientRect.Top, monitorInfo.Work.Bottom - monitorInfo.Work.Top);
            int x = Math.Max(monitorInfo.Work.Left, monitorInfo.Work.Right - width - 24);
            int y = monitorInfo.Work.Bottom - height;
            if (!SetWindowPos(handle, new IntPtr(-1), x, y, width, height, NoActivate | FrameChanged))
            {
                throw new Win32Exception();
            }

            // Latch the hotkey message even when a complete press occurs between rendered frames.
            messageHandler = HandleWindowMessage;
            SetLastError(0);
            previousWindowProcedure = WriteStyle(handle, WindowProcedureIndex,
                Marshal.GetFunctionPointerForDelegate(messageHandler));
            if (previousWindowProcedure == IntPtr.Zero) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            if (!RegisterHotKey(handle, ExitHotKeyId, 0x4003, 0x51)) { throw new Win32Exception(); }
            hotKeyRegistered = true;
            menuHotKeyRegistered = RegisterHotKey(handle, MenuHotKeyId, 0x4003, 0x42);
            if (!menuHotKeyRegistered) { UnityEngine.Debug.LogWarning("Ctrl+Alt+B no está disponible; usá el personaje o la bandeja para abrir los controles."); }
            try
            {
                tray = new Win32TrayIcon(handle, Enqueue);
                UnityEngine.Debug.Log(tray.Available ? "Bandeja de Desktop Boni activa." : "La bandeja no está disponible en esta sesión.");
            }
            catch (Exception exception) { UnityEngine.Debug.LogWarning("No se pudo crear el ícono de bandeja: " + exception.Message); }
        }

        private IntPtr HandleWindowMessage(IntPtr window, uint message, IntPtr parameter, IntPtr data)
        {
            if (tray != null && message == tray.TaskbarCreatedMessage) { tray.Recreate(); return IntPtr.Zero; }
            if (message == Win32TrayIcon.CallbackMessage)
            { if (!RefreshInputProtection(true)) { tray?.HandleNotification(parameter, data); } return IntPtr.Zero; }
            if (message == HotKeyMessage && parameter.ToInt32() == MenuHotKeyId)
            { if (!RefreshInputProtection(true)) { Enqueue(DesktopCommand.ToggleMenu); } return IntPtr.Zero; }
            if (message == 0x0008 && overlayOpen)
            {
                GetWindowThreadProcessId(parameter, out uint nextProcess);
                if (nextProcess != ownProcessId) { Enqueue(DesktopCommand.CloseMenu); }
            }
            if (message == HotKeyMessage && parameter.ToInt32() == ExitHotKeyId)
            {
                IsExitRequested = true;
                return IntPtr.Zero;
            }
            if ((message == 0x0084 || message == 0x0021 || message >= 0x0200 && message <= 0x020E)
                && RefreshInputProtection(message == 0x0021 || message >= 0x0201 && message <= 0x0209))
            {
                if (message == 0x0084) { return new IntPtr(-1); } // HTTRANSPARENT
                if (message == 0x0021) { return new IntPtr(4); } // MA_NOACTIVATEANDEAT
                return IntPtr.Zero;
            }
            if (!mouseCaptured && (message == 0x0084 || message == 0x0200))
            {
                var point = new Point { X = unchecked((short)data.ToInt64()), Y = unchecked((short)(data.ToInt64() >> 16)) };
                if (message == 0x0084) { ScreenToClient(handle, ref point); }
                bool opaque = GetClientRect(handle, out Rect client) && hitTest(point.X, point.Y, client.Right, client.Bottom);
                // Refresh on native mouse messages too, without waiting for the next rendered frame.
                try { SetClickThrough(!opaque); }
                catch (Win32Exception) { /* The managed frame loop retries and reports persistent errors. */ }
                if (message == 0x0084 && !opaque) { return new IntPtr(-1); }
            }
            if ((message == 0x0201 || message == 0x0203) && !mouseCaptured)
            {
                pressPosition = new Point { X = unchecked((short)data.ToInt64()), Y = unchecked((short)(data.ToInt64() >> 16)) };
                if (GetClientRect(handle, out Rect overlayClient) && overlayHitTest(pressPosition.X, pressPosition.Y, overlayClient.Right, overlayClient.Bottom))
                {
                    return CallWindowProc(previousWindowProcedure, window, message, parameter, data);
                }
                if (!GetClientRect(handle, out Rect client) || !hitTest(pressPosition.X, pressPosition.Y, client.Right, client.Bottom))
                {
                    return IntPtr.Zero;
                }
                uint messagePosition = GetMessagePos();
                if (overlayOpen) { Enqueue(DesktopCommand.CloseMenu); }
                pressPosition = new Point { X = unchecked((short)messagePosition), Y = unchecked((short)(messagePosition >> 16)) };
                // A background window cannot capture input beyond its visible area.
                // Activate only in response to a real press on the character.
                if (GetForegroundWindow() != handle) { SetForegroundWindow(handle); }
                pressPending = true;
                SetCapture(handle);
                mouseCaptured = GetCapture() == handle;
                if (!mouseCaptured) { cancelPending = true; }
                UnityEngine.Debug.Log($"Mouse: agarre en ({pressPosition.X}, {pressPosition.Y}); captura={mouseCaptured}.");
                // Unity must not handle this press as well: its input processing can
                // release or replace the capture owned by the desktop gesture.
                return IntPtr.Zero;
            }
            else if (message == 0x0200 && mouseCaptured)
            {
                return IntPtr.Zero;
            }
            else if (message == 0x0202 && (mouseCaptured || pressPending))
            {
                releasePending = true;
                EndMouseCapture();
                UnityEngine.Debug.Log("Mouse: botón izquierdo soltado.");
                return IntPtr.Zero;
            }
            else if (mouseCaptured && ((message == 0x0215 && data != handle) || message == 0x001F || message == 0x0008))
            {
                cancelPending = true;
                UnityEngine.Debug.Log($"Mouse: arrastre cancelado; mensaje=0x{message:X4}.");
                EndMouseCapture();
            }
            else if ((message == 0x0204 || message == 0x0205) && !mouseCaptured)
            {
                int x = unchecked((short)data.ToInt64()), y = unchecked((short)(data.ToInt64() >> 16));
                if (GetClientRect(handle, out Rect client) && !overlayHitTest(x, y, client.Right, client.Bottom) && hitTest(x, y, client.Right, client.Bottom))
                {
                    if (message == 0x0205) { Enqueue(DesktopCommand.ToggleMenu); }
                    return IntPtr.Zero;
                }
            }
            return CallWindowProc(previousWindowProcedure, window, message, parameter, data);
        }

        private void Enqueue(DesktopCommand command) { if (commands.Count < 16) { commands.Enqueue(command); } }

        public bool RefreshInputProtection(bool force = false)
        {
            IntPtr foreground = GetForegroundWindow();
            double now = Time.unscaledTimeAsDouble;
            if (!force && foreground == lastForeground && now < nextFullscreenCheck) { return inputProtected; }
            if (foreground != lastForeground) { foregroundIsLeagueGame = IsLeagueGame(foreground); }
            lastForeground = foreground;
            nextFullscreenCheck = now + .25;
            fullscreenMonitor = FindFullscreenMonitor(foreground);
            bool protect = fullscreenMonitor != IntPtr.Zero || foregroundIsLeagueGame;
            if (protect == inputProtected) { return protect; }
            inputProtected = protect;
            if (protect)
            {
                cancelPending |= mouseCaptured || pressPending;
                pressPending = releasePending = false;
                EndMouseCapture();
                try { SetClickThrough(true); }
                catch (Win32Exception) { /* The managed frame loop retries and reports persistent errors. */ }
            }
            return protect;
        }

        private bool IsLeagueGame(IntPtr foreground)
        {
            if (foreground == IntPtr.Zero || GetWindowThreadProcessId(foreground, out uint processId) == 0
                || processId == ownProcessId) { return false; }
            // The match and launcher are separate processes. Match input needs protection even
            // if the window's style or client bounds do not match the fullscreen heuristic.
            try
            {
                using (var process = Process.GetProcessById((int)processId))
                { return string.Equals(process.ProcessName, "League of Legends", StringComparison.OrdinalIgnoreCase); }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is Win32Exception)
            { return false; }
        }

        private IntPtr FindFullscreenMonitor(IntPtr foreground)
        {
            if (foreground == IntPtr.Zero || foreground == GetShellWindow() || !IsWindowVisible(foreground) || IsIconic(foreground))
            { return IntPtr.Zero; }
            GetWindowThreadProcessId(foreground, out uint processId);
            if (processId == ownProcessId || !GetClientRect(foreground, out Rect client)) { return IntPtr.Zero; }
            Point start = new Point { X = client.Left, Y = client.Top }, end = new Point { X = client.Right, Y = client.Bottom };
            if (!ClientToScreen(foreground, ref start) || !ClientToScreen(foreground, ref end)) { return IntPtr.Zero; }
            IntPtr monitor = MonitorFromWindow(foreground, 0);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) { return IntPtr.Zero; }
            var visible = new DesktopWindowBounds(0, start.X, start.Y, end.X, end.Y);
            var screen = new DesktopWindowBounds(0, info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom);
            bool fillsMonitor = visible.Covers(screen, 2);
            // A normal maximized window can fill the screen when the taskbar is hidden.
            bool hasCaption = (GetStyle(foreground, StyleIndex) & CaptionStyle) == CaptionStyle;
            if (!fillsMonitor || hasCaption) { return IntPtr.Zero; }
            foregroundClassName.Clear();
            GetClassName(foreground, foregroundClassName, foregroundClassName.Capacity);
            return foregroundClassName.Equals("WorkerW") || foregroundClassName.Equals("Progman") ? IntPtr.Zero : monitor;
        }

        public bool TryDequeueCommand(out DesktopCommand command)
        {
            command = commands.Count > 0 ? commands.Dequeue() : DesktopCommand.None;
            return command != DesktopCommand.None;
        }

        public void SetOverlayOpen(bool value)
        {
            overlayOpen = value;
            if (value && !RefreshInputProtection(true))
            {
                if (controlPanel != null && controlPanel.Visible) { controlPanel.Focus(); }
                else { SetForegroundWindow(handle); }
            }
        }

        public bool ShowControlPanel(UnityEngine.Rect normalizedModel, bool paused, bool lowQuality, bool pinned)
        {
            if (inputProtected) { return false; }
            if (!GetWindowRect(handle, out Rect position) || !GetClientRect(handle, out Rect client)) { return false; }
            var model = new UnityEngine.Rect(position.Left + normalizedModel.x * client.Right,
                position.Top + normalizedModel.y * client.Bottom, normalizedModel.width * client.Right, normalizedModel.height * client.Bottom);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var center = new Point { X = Mathf.RoundToInt(model.center.x), Y = Mathf.RoundToInt(model.center.y) };
            if (!GetMonitorInfo(MonitorFromPoint(center, 2), ref info)) { return false; }
            try
            {
                if (controlPanel == null) { controlPanel = new Win32ControlPanel(handle, Enqueue); }
                controlPanel.UpdateName(characterName);
                controlPanel.UpdateState(paused, lowQuality, pinned);
                controlPanel.Show(model, UnityEngine.Rect.MinMaxRect(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom),
                    Mathf.Max(1, GetDpiForWindow(handle) / 96f));
                return true;
            }
            catch (Exception exception) { UnityEngine.Debug.LogWarning("No se pudo abrir el panel independiente: " + exception.Message); return false; }
        }

        public void UpdateControlPanel(bool paused, bool lowQuality, bool pinned) { controlPanel?.UpdateState(paused, lowQuality, pinned); }
        public bool IsChatFocused => chat != null && chat.Focused;
        public bool IsChatInputOpen => chat != null && chat.InputOpen;
        public bool ShowChat(DesktopBoni.Core.ChatSession session, UnityEngine.Rect bounds, Vector2 head, Vector2 anchorPosition, bool seated, bool ready, bool inputOpen)
        {
            if (inputProtected) { return false; }
            try
            {
                if (chat == null) { chat = new Win32ChatWindow(handle, session); }
                chatAnchor.Reset();
                chat.Show(inputOpen);
                TickChat(bounds, head, 0, anchorPosition, seated, ready);
                if (inputOpen) { chat.FocusInput(); }
                return true;
            }
            catch (Exception exception)
            {
                chat?.Dispose(); chat = null;
                UnityEngine.Debug.LogWarning("No se pudo abrir el chat nativo: " + exception.Message);
                return false;
            }
        }
        public void TickChat(UnityEngine.Rect bounds, Vector2 head, double elapsed, Vector2 anchorPosition, bool seated, bool ready)
        {
            if (chat == null || !chat.Open || !GetWindowRect(handle, out Rect position) || !GetClientRect(handle, out Rect client)) { return; }
            var model = new UnityEngine.Rect(position.Left + bounds.x * client.Right, position.Top + bounds.y * client.Bottom,
                bounds.width * client.Right, bounds.height * client.Bottom);
            Vector2 headPosition = new Vector2(position.Left + head.x * client.Right, position.Top + head.y * client.Bottom);
            Vector2 viewport = new Vector2(client.Right, client.Bottom);
            if (chatViewportSize != viewport) { chatAnchor.Reset(); chatViewportSize = viewport; }
            chatAnchor.Resolve(model, headPosition, anchorPosition, seated, ready, Time.unscaledTimeAsDouble);
            model = chatAnchor.Bounds;
            headPosition = chatAnchor.Head;
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var center = new Point { X = Mathf.RoundToInt(model.center.x), Y = Mathf.RoundToInt(model.center.y) };
            if (!GetMonitorInfo(MonitorFromPoint(center, 2), ref info)) { return; }
            chat.Tick(UnityEngine.Rect.MinMaxRect(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom), model,
                headPosition, Mathf.Max(1, GetDpiForWindow(handle) / 96f), elapsed);
        }
        public void HideChat() { chat?.Hide(); }
        public void HideControlPanel() { controlPanel?.Hide(); }
        public void SetCharacterName(string value)
        {
            characterName = string.IsNullOrWhiteSpace(value) ? "Desktop Boni" : value;
            controlPanel?.UpdateName(characterName);
        }

        public bool ShowSettingsPanel(DesktopBoni.Config.CompanionPreferences preferences, string model, string status, bool busy, DesktopBoni.Core.AnimationSettingsView animations, DesktopBoni.Core.ExpressionSettingsView expressions = null, DesktopBoni.AI.AiSettingsState ai = null)
        {
            if (inputProtected) { return false; }
            if (!GetWindowRect(handle, out Rect position)) { return false; }
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var center = new Point { X = (position.Left + position.Right) / 2, Y = (position.Top + position.Bottom) / 2 };
            if (!GetMonitorInfo(MonitorFromPoint(center, 2), ref info)) { return false; }
            try
            {
                if (settingsPanel == null) { settingsPanel = new Win32SettingsPanel(handle, Enqueue); }
                settingsPanel.UpdateState(preferences, model, status, busy, animations, expressions, ai);
                settingsPanel.Show(UnityEngine.Rect.MinMaxRect(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom),
                    Mathf.Max(1, GetDpiForWindow(handle) / 96f));
                return true;
            }
            catch (Exception exception) { UnityEngine.Debug.LogWarning("No se pudo abrir Configuración: " + exception.Message); return false; }
        }
        public void UpdateSettingsPanel(DesktopBoni.Config.CompanionPreferences preferences, string model, string status, bool busy, DesktopBoni.Core.AnimationSettingsView animations, DesktopBoni.Core.ExpressionSettingsView expressions = null, DesktopBoni.AI.AiSettingsState ai = null)
        { settingsPanel?.UpdateState(preferences, model, status, busy, animations, expressions, ai); }
        public void HideSettingsPanel() { settingsPanel?.Hide(); }
        public string SelectModelFile() => settingsPanel?.SelectModel();
        public string SelectAnimationFile() => settingsPanel?.SelectAnimation();

        public void SetVisible(bool visible) { ShowWindow(handle, visible ? 4 : 0); }

        public void SetPinned(bool pinned)
        {
            if (!SetWindowPos(handle, new IntPtr(pinned ? -1 : -2), 0, 0, 0, 0, 0x0013)) { throw new Win32Exception(); }
        }

        public void UpdateTrayStatus(bool paused, bool lowQuality, bool hidden) { tray?.UpdateStatus(paused, lowQuality, hidden); }

        public bool RecoverToWorkArea()
        {
            if (!GetCursorPos(out Point cursor) || !GetClientRect(handle, out Rect client)) { return false; }
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(MonitorFromPoint(cursor, 2), ref info)) { return false; }
            MoveTo(Math.Max(info.Work.Left, info.Work.Right - client.Right - 24), info.Work.Bottom - client.Bottom);
            nextWorkAreaRefresh = 0;
            return true;
        }

        public void SetClickThrough(bool value)
        {
            if (inputProtected) { value = true; }
            else if (mouseCaptured) { value = false; }
            if (isDisposed || isClickThrough == value) { return; }
            long style = GetStyle(handle, ExtendedStyleIndex) | LayeredStyle;
            SetStyle(handle, ExtendedStyleIndex, value ? style | TransparentStyle : style & ~TransparentStyle);
            isClickThrough = value;
        }

        public bool TryGetPointer(out int x, out int y, out int width, out int height)
        {
            x = y = width = height = 0;
            if (isDisposed || !GetCursorPos(out Point cursor) || !ScreenToClient(handle, ref cursor) ||
                !GetClientRect(handle, out Rect client)) { return false; }
            x = cursor.X;
            y = cursor.Y;
            width = client.Right - client.Left;
            height = client.Bottom - client.Top;
            // ScreenToClient and GetClientRect share the window's DPI context; no primary-monitor offsets.
            return x >= 0 && y >= 0 && x < width && y < height;
        }

        public static bool IsPointerButtonDown => IsKeyDown(1) || IsKeyDown(2) || IsKeyDown(4);
        private static bool IsKeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

        public void EndMouseCapture()
        {
            mouseCaptured = false;
            if (GetCapture() == handle) { ReleaseCapture(); }
        }

        public bool TryReadDesktopFrame(bool followPointerMonitor, out DesktopFrame frame)
        {
            frame = default;
            if (isDisposed || !GetWindowRect(handle, out Rect position) || !GetClientRect(handle, out Rect client) ||
                !GetCursorPos(out Point pointer)) { return false; }
            lastX = position.Left;
            lastY = position.Top;
            IntPtr monitor = followPointerMonitor ? MonitorFromPoint(pointer, 2) : MonitorFromWindow(handle, 2);
            if (monitor != cachedMonitor || Time.unscaledTime >= nextWorkAreaRefresh)
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (!GetMonitorInfo(monitor, ref info)) { return false; }
                cachedMonitor = monitor;
                cachedWorkArea = info.Work;
                nextWorkAreaRefresh = Time.unscaledTime + 0.25f;
                platforms.Clear();
                occluders.Clear();
                EnumWindows(platformEnumerator, IntPtr.Zero);
                if (lastPlatformCount != platforms.Count)
                {
                    lastPlatformCount = platforms.Count;
                    UnityEngine.Debug.Log($"Plataformas visibles: {platforms.Count}.");
                }
            }
            bool held = IsKeyDown(1);
            frame = new DesktopFrame(new RectInt(position.Left, position.Top, client.Right, client.Bottom),
                new RectInt(cachedWorkArea.Left, cachedWorkArea.Top, cachedWorkArea.Right - cachedWorkArea.Left,
                    cachedWorkArea.Bottom - cachedWorkArea.Top), new Vector2(pointer.X, pointer.Y),
                new Vector2(pressPosition.X, pressPosition.Y), pressPending, held, releasePending,
                cancelPending || (mouseCaptured && !held && !pressPending), monitor.ToInt64());
            pressPending = releasePending = cancelPending = false;
            return true;
        }

        private bool CollectPlatform(IntPtr window, IntPtr unused)
        {
            if (window == handle || !IsWindowVisible(window) || IsIconic(window)) { return true; }
            GetWindowThreadProcessId(window, out uint owner);
            if (owner == ownProcessId) { return true; }
            if (DwmGetWindowIntAttribute(window, 14, out int cloaked, 4) == 0 && cloaked != 0) { return true; }
            GetClassName(window, platformClassName, platformClassName.Capacity);
            string name = platformClassName.ToString();
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd") { return true; }
            if (DwmGetWindowRectAttribute(window, 9, out Rect bounds, Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(window, out bounds)) { return true; }
            if (bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top) { return true; }
            if (bounds.Right <= cachedWorkArea.Left || bounds.Left >= cachedWorkArea.Right || bounds.Bottom <= cachedWorkArea.Top || bounds.Top >= cachedWorkArea.Bottom) { return true; }
            long extended = GetStyle(window, ExtendedStyleIndex);
            bool hasCaption = (GetStyle(window, StyleIndex) & 0x00C00000L) != 0;
            bool applicationWindow = PlatformVisibility.IsApplicationWindow(hasCaption, (extended & AppWindowStyle) != 0,
                (extended & TransparentStyle) != 0, (extended & ToolWindowStyle) != 0);
            if (platformDiagnostics && lastPlatformCount < 0)
            {
                UnityEngine.Debug.Log($"Detección: clase={name}; aplicación={applicationWindow}; estilos=0x{extended:X}; rect=({bounds.Left}, {bounds.Top}, {bounds.Right}, {bounds.Bottom}).");
            }
            // Desktop overlays and auxiliary windows can have a full-monitor
            // rectangle while leaving the applications beneath entirely visible.
            if (!applicationWindow) { return true; }
            var rectangle = new DesktopWindowBounds(window.ToInt64(), bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
            PlatformVisibility.AppendVisibleEdge(rectangle,
                new DesktopWindowBounds(0, cachedWorkArea.Left, cachedWorkArea.Top, cachedWorkArea.Right, cachedWorkArea.Bottom), occluders, platforms);
            occluders.Add(rectangle);
            return true;
        }

        public void MoveTo(int x, int y)
        {
            if (isDisposed || (x == lastX && y == lastY) || RefreshInputProtection()) { return; }
            if (!SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x0015)) { throw new Win32Exception(); }
            lastX = x;
            lastY = y;
        }

        public void Dispose()
        {
            if (isDisposed) { return; }
            isDisposed = true;
            if (!IsWindow(handle)) { return; }
            EndMouseCapture();
            controlPanel?.Dispose(); controlPanel = null;
            settingsPanel?.Dispose(); settingsPanel = null;
            chat?.Dispose(); chat = null;
            tray?.Dispose(); tray = null;
            if (hotKeyRegistered) { UnregisterHotKey(handle, ExitHotKeyId); hotKeyRegistered = false; }
            if (menuHotKeyRegistered) { UnregisterHotKey(handle, MenuHotKeyId); menuHotKeyRegistered = false; }
            if (previousWindowProcedure != IntPtr.Zero)
            {
                WriteStyle(handle, WindowProcedureIndex, previousWindowProcedure);
                previousWindowProcedure = IntPtr.Zero;
                messageHandler = null;
            }
            var margins = new Margins();
            DwmExtendFrameIntoClientArea(handle, ref margins);
            // Restore without throwing during shutdown or a partial initialization failure.
            WriteStyle(handle, StyleIndex, new IntPtr(originalStyle));
            WriteStyle(handle, ExtendedStyleIndex, new IntPtr(originalExtendedStyle));
            IntPtr zOrder = new IntPtr((originalExtendedStyle & TopmostStyle) != 0 ? -1 : -2);
            SetWindowPos(handle, zOrder, originalRect.Left, originalRect.Top,
                originalRect.Right - originalRect.Left, originalRect.Bottom - originalRect.Top, NoActivate | FrameChanged);
        }

        private static long GetStyle(IntPtr window, int index) =>
            IntPtr.Size == 8 ? GetWindowLongPtr(window, index).ToInt64() : (uint)GetWindowLong(window, index);

        private static IntPtr WriteStyle(IntPtr window, int index, IntPtr value) => IntPtr.Size == 8
            ? SetWindowLongPtr(window, index, value) : new IntPtr(SetWindowLong(window, index, value.ToInt32()));

        private static void SetStyle(IntPtr window, int index, long value)
        {
            SetLastError(0);
            IntPtr previous = WriteStyle(window, index, new IntPtr(value));
            int error = Marshal.GetLastWin32Error();
            if (previous == IntPtr.Zero && error != 0) { throw new Win32Exception(error); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Margins { public int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
        private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);
        private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr parameter, IntPtr data);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref Point point);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")] private static extern uint GetMessagePos();
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetCapture();
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] private static extern IntPtr CallWindowProc(IntPtr procedure, IntPtr window, uint message, IntPtr parameter, IntPtr data);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)] private static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
        [DllImport("kernel32.dll")] private static extern void SetLastError(uint error);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("dwmapi.dll")] private static extern int DwmIsCompositionEnabled([MarshalAs(UnmanagedType.Bool)] out bool enabled);
        [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] private static extern int DwmGetWindowRectAttribute(IntPtr window, int attribute, out Rect value, int size);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] private static extern int DwmGetWindowIntAttribute(IntPtr window, int attribute, out int value, int size);
    }
}
#endif
