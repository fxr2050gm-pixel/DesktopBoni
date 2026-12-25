#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using DesktopBoni.Config;
using DesktopBoni.Core;
using DesktopBoni.Character;
using UnityEngine;

namespace DesktopBoni.Window
{
    // Repaint only on input or changed settings; this window has no Unity render target.
    internal sealed class Win32SettingsPanel : IDisposable
    {
        private const int FirstRecentModel = 6;
        private const int FirstRemoveRecentModel = 19;
        private const int VoiceTab = FirstRemoveRecentModel + CompanionPreferences.RecentModelLimit;
        private const int VisionTab = VoiceTab + 1;
        private const int SpeechTab = VisionTab + 1;
        private const int VolumeSlider = SpeechTab + 1;
        private const int ControlCount = VolumeSlider + 1;
        private const float TrackStart = 258, TrackWidth = 252;
        private IntPtr speechKey, voiceId;
        private int speechRevision = -1;
        private bool speechVisible;
        public int SelectedVoiceKey { get; private set; }
        private bool choosingKey;
        private bool unsupportedKey;
        private readonly Action<DesktopCommand> enqueue;
        private readonly WindowProcedure procedure;
        private readonly IntPtr instance;
        private readonly string className;
        private readonly Dictionary<uint, IntPtr> brushes = new Dictionary<uint, IntPtr>();
        private IntPtr window, titleFont, headingFont, bodyFont, smallFont, iconFont;
        private float scale = 1;
        private int width = 600, height = 520, page, hover = -1, pressed = -1, keyboard = -1;
        private CompanionPreferences preferences = new CompanionPreferences();
        private string modelName = "Cargando modelo…", status = "Los cambios se guardan automáticamente.";
        private bool busy, disposed;
        private AnimationSettingsView animations;
        private ExpressionSettingsView expressions;
        private DesktopBoni.AI.AiSettingsState ai;
        private Win32AiSettingsPage aiPage;
        public bool Visible { get; private set; }

        public Win32SettingsPanel(IntPtr owner, Action<DesktopCommand> queue)
        {
            enqueue = queue;
            className = "DesktopBoniSettings" + System.Diagnostics.Process.GetCurrentProcess().Id;
            instance = GetModuleHandle(null);
            procedure = HandleMessage;
            var definition = new WindowClass
            {
                Size = (uint)Marshal.SizeOf<WindowClass>(), Style = 3, Instance = instance,
                Procedure = Marshal.GetFunctionPointerForDelegate(procedure), ClassName = className,
                Cursor = LoadCursor(IntPtr.Zero, new IntPtr(32512))
            };
            if (RegisterClassEx(ref definition) == 0) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            window = CreateWindowEx(0x00040000, className, "Desktop Boni · Configuración", 0x82000000,
                0, 0, width, height, owner, IntPtr.Zero, instance, IntPtr.Zero);
            if (window == IntPtr.Zero) { UnregisterClass(className, instance); throw new Win32Exception(Marshal.GetLastWin32Error()); }
            BuildFonts();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniAiPreview") >= 0) { page = 6; }
        }

        public void Show(Rect workArea, float dpiScale)
        {
            scale = Mathf.Min(dpiScale, (workArea.width - 24) / 600, (workArea.height - 24) / 520);
            scale = Mathf.Max(0.1f, scale);
            width = Mathf.RoundToInt(600 * scale); height = Mathf.RoundToInt(520 * scale);
            BuildFonts();
            IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, Mathf.RoundToInt(24 * scale), Mathf.RoundToInt(24 * scale));
            if (SetWindowRgn(window, region, true) == 0) { DeleteObject(region); }
            Visible = true;
            SetWindowPos(window, new IntPtr(-1), Mathf.RoundToInt(workArea.center.x - width / 2f),
                Mathf.RoundToInt(workArea.center.y - height / 2f), width, height, 0x0040);
            SetForegroundWindow(window);
            if (page == 6) { ai?.Request(DesktopBoni.AI.AiSettingsRequest.Operation.Open); }
            UpdateAiPage();
            InvalidateRect(window, IntPtr.Zero, false);
        }

        public void UpdateState(CompanionPreferences value, string currentModel, string message, bool loading, AnimationSettingsView animationView = null, ExpressionSettingsView expressionView = null, DesktopBoni.AI.AiSettingsState aiView = null)
        {
            if (page == 0 && !ReferenceEquals(preferences.RecentModelPaths, value.RecentModelPaths))
            { pressed = keyboard = -1; }
            preferences = value;
            modelName = string.IsNullOrEmpty(currentModel) ? "Sin modelo cargado" : System.IO.Path.GetFileName(currentModel);
            status = message ?? "Los cambios se guardan automáticamente.";
            busy = loading;
            animations = animationView;
            expressions = expressionView;
            ai = aiView;
            UpdateAiPage();
            if (Visible) { InvalidateRect(window, IntPtr.Zero, false); }
        }

        public void Hide() { choosingKey = false; if (window != IntPtr.Zero) { Visible = false; UpdateAiPage(); ShowWindow(window, 0); } }
        private void UpdateAiPage()
        {
            if (Visible && page == 6 && ai != null && aiPage == null) { aiPage = new Win32AiSettingsPage(window, () => enqueue(DesktopCommand.CloseSettings)); }
            aiPage?.Update(ai, scale, Visible && page == 6);
            UpdateSpeech();
        }

        private void UpdateSpeech()
        {
            var speech = ai?.Speech;
            if (page != 9 || !Visible || speech == null)
            {
                if (speechVisible)
                {
                    speechVisible = false;
                    SetWindowText(speechKey, "");
                    ShowWindow(speechKey, 0);
                    ShowWindow(voiceId, 0);
                    speechRevision = -1;
                    speech.Leave();
                }
                return;
            }
            if (speechKey == IntPtr.Zero)
            {
                speechKey = CreateWindowEx(0, "EDIT", "", 0x400100A0, 0, 0, 0, 0, window, new IntPtr(6201), instance, IntPtr.Zero);
                voiceId = CreateWindowEx(0, "EDIT", "", 0x40010080, 0, 0, 0, 0, window, new IntPtr(6202), instance, IntPtr.Zero);
                SendMessage(speechKey, 0x00C5, new IntPtr(1024), IntPtr.Zero);
                SendMessage(voiceId, 0x00C5, new IntPtr(64), IntPtr.Zero);
            }
            if (!speechVisible) { speechVisible = true; speech.Open(); }
            if (speechRevision != speech.Revision)
            {
                SetWindowText(speechKey, speech.Stored && !speech.Editing ? "********" : "");
                SetWindowText(voiceId, speech.VoiceId);
                speechRevision = speech.Revision;
            }
            EnableWindow(speechKey, !speech.Busy && (!speech.Stored || speech.Editing));
            EnableWindow(voiceId, !speech.Busy);
            PlaceEdit(speechKey, 148, 198);
            PlaceEdit(voiceId, 210, 384);
        }

        private void PlaceEdit(IntPtr edit, int y, int w)
        {
            SendMessage(edit, 0x0030, bodyFont, new IntPtr(1));
            SetWindowPos(edit, IntPtr.Zero, Mathf.RoundToInt(184 * scale), Mathf.RoundToInt(y * scale),
                Mathf.RoundToInt(w * scale), Mathf.RoundToInt(28 * scale), 0x0054);
        }

        private static string ReadEdit(IntPtr edit)
        {
            var value = new System.Text.StringBuilder(1025);
            GetWindowText(edit, value, value.Capacity);
            return value.ToString();
        }

        public string SelectModel() => SelectFile("Modelo VRM (*.vrm)\0*.vrm\0\0", "Elegir un modelo VRM local", "vrm");
        public string SelectAnimation() => SelectFile("Animaciones (*.anim;*.unitypackage;*.zip;*.bonianim)\0*.anim;*.unitypackage;*.zip;*.bonianim\0\0", "Importar animaciones locales", "");
        private string SelectFile(string filter, string title, string extension)
        {
            // Mono cannot marshal StringBuilder fields inside a structure.
            // An explicit UTF-16 output buffer also keeps the native capacity exact.
            IntPtr buffer = Marshal.AllocHGlobal(32768 * 2);
            try
            {
                Marshal.WriteInt16(buffer, 0);
                var dialog = new OpenFile
                {
                    Size = Marshal.SizeOf<OpenFile>(), Owner = window, Filter = filter,
                    FilterIndex = 1, File = buffer, MaxFile = 32768, Title = title,
                    DefaultExtension = extension, Flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008 | 0x02000000
                };
                if (GetOpenFileName(ref dialog)) { return Marshal.PtrToStringUni(buffer); }
                uint error = CommDlgExtendedError();
                if (error != 0) { throw new InvalidOperationException("No se pudo abrir el selector de archivos (" + error + ")."); }
                return null;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private Rect HitBox(int index)
        {
            if (index == VolumeSlider) { return page == 9 ? new Rect(248, 329, 272, 32) : Rect.zero; }
            if (index == SpeechTab) { return DesktopSettings.NavigationBox(9); }
            if (page == 9)
            {
                switch (index)
                {
                    case 6: return new Rect(388, 148, 80, 28);
                    case 7: return new Rect(474, 148, 94, 28);
                    case 8: return new Rect(184, 249, 188, 34);
                    case 9: return new Rect(380, 249, 188, 34);
                    case 10: return new Rect(184, 292, 188, 34);
                    case 16: return new Rect(380, 292, 188, 34);
                    case 13: return new Rect(380, 409, 188, 36);
                    case 15: return new Rect(184, 409, 188, 36);
                }
            }
            if (index == VisionTab) { return DesktopSettings.NavigationBox(8); }
            if (page == 8 && index >= 6 && index <= 10) { return DesktopSettings.VisionBox(index - 6); }
            if (index == VoiceTab) { return DesktopSettings.NavigationBox(7); }
            if (index == 18) { return DesktopSettings.NavigationBox(6); }
            if (index == 0) { return new Rect(552, 17, 30, 30); }
            if (index >= 1 && index <= 3) { return DesktopSettings.NavigationBox(index - 1); }
            if (index == 11) { return DesktopSettings.NavigationBox(3); }
            if (index == 12) { return DesktopSettings.NavigationBox(4); }
            if (index == 14) { return DesktopSettings.NavigationBox(5); }
            if (page == 7 && index == 6) { return new Rect(184, 210, 254, 42); }
            if (page == 7 && index == 7) { return new Rect(448, 210, 116, 42); }
            if (index == 4) { return page == 0 ? new Rect(196, 256, 360, 42) : Rect.zero; }
            if (page == 0)
            {
                int recentCount = preferences.RecentModelPaths.Count;
                if (index >= FirstRecentModel && index < FirstRecentModel + recentCount)
                { return DesktopSettings.RecentModelSelectBox(index - FirstRecentModel); }
                if (index >= FirstRemoveRecentModel && index < FirstRemoveRecentModel + recentCount)
                { return DesktopSettings.RecentModelRemoveBox(index - FirstRemoveRecentModel); }
            }
            if (index == 5) { return page == 1 || page == 2 ? new Rect(196, 390, 360, 34) : Rect.zero; }
            if (page == 3 && index >= 6 && index <= 10) { return new Rect(184, 130 + (index - 6) * 64, 384, 58); }
            if (page == 4)
            {
                if (index == 6) { return new Rect(184, 140, 384, 40); }
                if (index == 7) { return new Rect(184, 224, 384, 46); }
                if (index == 8) { return new Rect(184, 290, 184, 38); }
                if (index == 9) { return new Rect(384, 290, 184, 38); }
                if (index == 10) { return new Rect(184, 382, 384, 36); }
                if (index == 13) { return new Rect(184, 336, 384, 32); }
            }
            if (page == 5)
            {
                if (index == 6) { return new Rect(184, 145, 384, 36); }
                if (index == 7) { return new Rect(184, 230, 60, 32); }
                if (index == 8) { return new Rect(508, 230, 60, 32); }
                if (index == 9) { return new Rect(184, 274, 184, 36); }
                if (index == 10) { return new Rect(384, 274, 184, 36); }
                if (index == 15) { return new Rect(184, 328, 384, 36); }
                if (index == 16) { return new Rect(184, 400, 184, 36); }
                if (index == 17) { return new Rect(384, 400, 184, 36); }
            }
            if (page == 1)
            {
                switch (index)
                {
                    case 6: return new Rect(426, 151, 36, 34);
                    case 7: return new Rect(508, 151, 36, 34);
                    case 8: return new Rect(426, 275, 36, 34);
                    case 9: return new Rect(508, 275, 36, 34);
                }
            }
            if (page == 2)
            {
                switch (index)
                {
                    case 6: return new Rect(426, 127, 36, 34);
                    case 7: return new Rect(508, 127, 36, 34);
                    case 8: return new Rect(426, 210, 36, 34);
                    case 9: return new Rect(508, 210, 36, 34);
                    case 10: return new Rect(196, 296, 360, 64);
                }
            }
            return Rect.zero;
        }

        private int Hit(float x, float y)
        {
            for (int index = 0; index < ControlCount; index++)
            { if (HitBox(index).Contains(new Vector2(x, y))) { return index; } }
            return -1;
        }

        private void Activate(int index)
        {
            if (index == VolumeSlider) { return; }
            choosingKey = unsupportedKey = false;
            if (page == 9 && (index >= 6 && index <= 10 || index == 13 || index == 15 || index == 16))
            {
                var speech = ai?.Speech;
                if (speech == null || speech.Busy) { return; }
                bool save = index == 15 || (index == 13 && !speech.Playing) || (index == 6 && (!speech.Stored || speech.Editing));
                speech.Request(index, ReadEdit(voiceId), save && (!speech.Stored || speech.Editing) ? ReadEdit(speechKey) : "");
                SetFocus(window);
                return;
            }
            if (index == VoiceTab || index == VisionTab || index == SpeechTab)
            {
                if (page == 5) { expressions?.Request(ExpressionRequest.Operation.Stop); }
                page = index == SpeechTab ? 9 : index == VisionTab ? 8 : 7; keyboard = index; UpdateAiPage();
                SetFocus(window);
                InvalidateRect(window, IntPtr.Zero, false); return;
            }
            if (page == 8 && index >= 6 && index <= 10)
            {
                ai?.AutoVision.Change(index - 6);
                InvalidateRect(window, IntPtr.Zero, false); return;
            }
            if (page == 7 && (index == 6 || index == 7))
            {
                SetFocus(window);
                if (index == 6) { choosingKey = true; }
                else { SelectedVoiceKey = 0; enqueue(DesktopCommand.SetVoiceShortcut); }
                InvalidateRect(window, IntPtr.Zero, false); return;
            }
            if (index == 18)
            {
                if (page == 5) { expressions?.Request(ExpressionRequest.Operation.Stop); }
                page = 6; ai?.Request(DesktopBoni.AI.AiSettingsRequest.Operation.Open); UpdateAiPage();
                InvalidateRect(window, IntPtr.Zero, false); return;
            }
            if (index >= 1 && index <= 3 || index == 11 || index == 12 || index == 14) { aiPage?.Update(ai, scale, false); }
            if (page == 5 && (index >= 1 && index <= 3 || index == 11 || index == 12)) { expressions?.Request(ExpressionRequest.Operation.Stop); }
            if (page == 9 && (index >= 1 && index <= 3 || index == 11 || index == 12 || index == 14))
            { page = 0; UpdateSpeech(); }
            if (index >= 1 && index <= 3) { page = index - 1; keyboard = index; InvalidateRect(window, IntPtr.Zero, false); return; }
            if (index == 11) { page = 3; keyboard = index; InvalidateRect(window, IntPtr.Zero, false); return; }
            if (index == 12) { page = 4; keyboard = index; InvalidateRect(window, IntPtr.Zero, false); return; }
            if (index == 14) { page = 5; keyboard = index; InvalidateRect(window, IntPtr.Zero, false); return; }
            if (page == 5 && index >= 15 && index <= 17)
            {
                if (expressions == null || expressions.Busy) { return; }
                if (index == 15) { EmotionMenu(); }
                if (index == 16) { expressions.Request(ExpressionRequest.Operation.Assign); }
                if (index == 17) { expressions.Request(ExpressionRequest.Operation.Unassign); }
                return;
            }
            if (page == 5 && index >= 6 && index <= 10)
            {
                if (expressions == null || expressions.Busy) { return; }
                if (index == 6) { ExpressionMenu(); }
                if (index == 7) { expressions.Request(ExpressionRequest.Operation.Intensity, -10); }
                if (index == 8) { expressions.Request(ExpressionRequest.Operation.Intensity, 10); }
                if (index == 9 && expressions.Selected != null) { expressions.Request(ExpressionRequest.Operation.Preview); }
                if (index == 10) { expressions.Request(ExpressionRequest.Operation.Stop); }
                return;
            }
            if (page == 4 && (index >= 6 && index <= 10 || index == 13))
            {
                if (animations == null || animations.Busy) { return; }
                if (index == 6) { ChoiceMenu(true); }
                if (index == 7) { ChoiceMenu(false); }
                if (index == 8) { animations.Request(animations.Previewing ? AnimationRequest.Operation.StopPreview : AnimationRequest.Operation.Preview); }
                if (index == 9) { animations.Request(AnimationRequest.Operation.Reset); }
                if (index == 10) { animations.Request(AnimationRequest.Operation.Import); }
                if (index == 13 && animations.CanFlip) { animations.Request(AnimationRequest.Operation.Flip); }
                return;
            }
            DesktopCommand command = DesktopCommand.None;
            if (index == 0) { command = DesktopCommand.CloseSettings; }
            else if (index == 4 && !busy) { command = DesktopCommand.SelectModel; }
            else if (page == 0 && !busy && index >= FirstRecentModel && index < FirstRecentModel + preferences.RecentModelPaths.Count)
            { command = DesktopCommand.SelectRecentModel1 + (index - FirstRecentModel); }
            else if (page == 0 && !busy && index >= FirstRemoveRecentModel && index < FirstRemoveRecentModel + preferences.RecentModelPaths.Count)
            { command = DesktopCommand.RemoveRecentModel1 + (index - FirstRemoveRecentModel); }
            else if (index == 5) { command = DesktopCommand.ResetSettings; }
            else if (page == 1)
            {
                if (index == 6) { command = DesktopCommand.Smaller; }
                if (index == 7) { command = DesktopCommand.Larger; }
                if (index == 8) { command = DesktopCommand.Slower; }
                if (index == 9) { command = DesktopCommand.Faster; }
            }
            else if (page == 2)
            {
                if (index == 6) { command = DesktopCommand.IdleFpsDown; }
                if (index == 7) { command = DesktopCommand.IdleFpsUp; }
                if (index == 8) { command = DesktopCommand.ActiveFpsDown; }
                if (index == 9) { command = DesktopCommand.ActiveFpsUp; }
                if (index == 10) { command = DesktopCommand.ToggleSmoothing; }
            }
            else if (page == 3)
            {
                if (index == 6) { command = DesktopCommand.ToggleBlink; }
                if (index == 7) { command = DesktopCommand.ToggleGaze; }
                if (index == 8) { command = DesktopCommand.ToggleExpressions; }
                if (index == 9) { command = DesktopCommand.ToggleAutonomy; }
                if (index == 10) { command = DesktopCommand.ToggleSpontaneousDialogue; }
            }
            if (command != DesktopCommand.None) { enqueue(command); }
        }

        private IntPtr HandleMessage(IntPtr target, uint message, IntPtr parameter, IntPtr data)
        {
            if (speechVisible && (data == speechKey || data == voiceId) && (message == 0x0133 || message == 0x0138))
            {
                uint color = message == 0x0138 ? 0x35343Eu : 0x24222Eu;
                SetTextColor(parameter, NativeColor(0xEEE9F5));
                SetBkColor(parameter, NativeColor(color));
                return Brush(color);
            }
            if (message == 0x0111 && aiPage != null && aiPage.HandleCommand(parameter)) { return IntPtr.Zero; }
            if (message == 0x002B && aiPage != null && aiPage.DrawButton(data)) { return new IntPtr(1); }
            if ((message == 0x0133 || message == 0x0138 || message == 0x0134) && aiPage != null) { return aiPage.ColorControl(parameter, data); }
            if (message == 0x000F) { Paint(target); return IntPtr.Zero; }
            if (message == 0x0014) { return new IntPtr(1); }
            if (message == 0x0010) { enqueue(DesktopCommand.CloseSettings); return IntPtr.Zero; }
            if (message == 0x0084)
            {
                var point = new Point { X = unchecked((short)data.ToInt64()), Y = unchecked((short)(data.ToInt64() >> 16)) };
                ScreenToClient(target, ref point);
                if (point.Y / scale < 68 && Hit(point.X / scale, point.Y / scale) < 0) { return new IntPtr(2); }
            }
            if (message == 0x0200 || message == 0x0201 || message == 0x0202)
            {
                float x = unchecked((short)data.ToInt64()) / scale;
                int hit = Hit(x, unchecked((short)(data.ToInt64() >> 16)) / scale);
                if (page == 9 && ai?.Speech != null && (pressed == VolumeSlider || (message == 0x0201 && hit == VolumeSlider)))
                {
                    if (message == 0x0201)
                    {
                        pressed = keyboard = VolumeSlider;
                        SetFocus(target);
                        SetCapture(target);
                    }
                    ai.Speech.SetVolume(Mathf.RoundToInt((x - TrackStart) * 100 / TrackWidth));
                    if (message == 0x0202)
                    {
                        pressed = -1;
                        ReleaseCapture();
                        enqueue(DesktopCommand.SaveSpeechVolume);
                    }
                    InvalidateRect(target, IntPtr.Zero, false);
                    return IntPtr.Zero;
                }
                if (message == 0x0200)
                {
                    if (hover != hit) { hover = hit; keyboard = -1; InvalidateRect(target, IntPtr.Zero, false); }
                    var tracking = new MouseTracking { Size = (uint)Marshal.SizeOf<MouseTracking>(), Flags = 2, Window = target };
                    TrackMouseEvent(ref tracking);
                }
                else if (message == 0x0201) { pressed = hit; SetCapture(target); }
                else
                {
                    int started = pressed; pressed = -1; ReleaseCapture();
                    if (hit >= 0 && started == hit) { Activate(hit); }
                }
                return IntPtr.Zero;
            }
            if (message == 0x02A3) { hover = -1; InvalidateRect(target, IntPtr.Zero, false); }
            if (message == 0x0215 || message == 0x001F)
            {
                if (pressed == VolumeSlider) { enqueue(DesktopCommand.SaveSpeechVolume); }
                pressed = -1;
            }
            if (choosingKey && message == 0x0008)
            {
                choosingKey = false;
                InvalidateRect(window, IntPtr.Zero, false);
            }
            if (choosingKey && (message == 0x0100 || message == 0x0104 && parameter.ToInt32() == 121))
            {
                int key = parameter.ToInt32();
                if (key == 16 || key == 17 || (data.ToInt64() & (1L << 30)) != 0) { return IntPtr.Zero; }
                if (key == 27) { choosingKey = false; }
                else
                {
                    int shortcut = VoiceShortcut.FromKey(key, GetKeyState(17) < 0, GetKeyState(16) < 0);
                    unsupportedKey = shortcut == 0;
                    if (!unsupportedKey)
                    {
                        SelectedVoiceKey = shortcut;
                        choosingKey = false;
                        enqueue(DesktopCommand.SetVoiceShortcut);
                    }
                }
                InvalidateRect(window, IntPtr.Zero, false);
                return IntPtr.Zero;
            }
            if (message == 0x0100)
            {
                int key = parameter.ToInt32();
                if (key == 27) { enqueue(DesktopCommand.CloseSettings); return IntPtr.Zero; }
                if (page == 9 && keyboard == VolumeSlider && ai?.Speech != null && (key == 37 || key == 39))
                {
                    ai.Speech.SetVolume(ai.Speech.Volume + (key == 37 ? -5 : 5));
                    enqueue(DesktopCommand.SaveSpeechVolume);
                    InvalidateRect(target, IntPtr.Zero, false);
                    return IntPtr.Zero;
                }
                if (key == 9)
                {
                    do { keyboard = (keyboard + 1) % ControlCount; } while (HitBox(keyboard).width == 0);
                    InvalidateRect(target, IntPtr.Zero, false); return IntPtr.Zero;
                }
                if ((key == 13 || key == 32) && keyboard >= 0) { Activate(keyboard); return IntPtr.Zero; }
            }
            return DefWindowProc(target, message, parameter, data);
        }

        private void ChoiceMenu(bool slots)
        {
            string[] choices = slots ? AnimationSettingsView.SlotNames : animations.ClipLabels;
            IntPtr menu = CreatePopupMenu();
            try
            {
                for (int index = 0; index < choices.Length; index++)
                { AppendMenu(menu, slots && index == (int)animations.SelectedSlot ? 8u : 0u, new UIntPtr((uint)(1000 + index)), choices[index]); }
                GetCursorPos(out Point point);
                uint selected = TrackPopupMenuEx(menu, 0x0182, point.X, point.Y, window, IntPtr.Zero);
                if (selected >= 1000 && selected < 1000 + choices.Length)
                {
                    int index = (int)selected - 1000;
                    if (slots) { animations.SelectedSlot = (AnimationSlot)index; InvalidateRect(window, IntPtr.Zero, false); }
                    else { animations.Request(AnimationRequest.Operation.Select, animations.ClipIds[index]); }
                }
            }
            finally { DestroyMenu(menu); }
        }
        private void EmotionMenu()
        {
            IntPtr menu = CreatePopupMenu();
            int revision = expressions.Revision;
            try
            {
                for (int i = 0; i < ExpressionSettingsView.EmotionLabels.Length; i++)
                { AppendMenu(menu, i == expressions.EmotionIndex ? 8u : 0u, new UIntPtr((uint)(3000 + i)), ExpressionSettingsView.EmotionLabels[i]); }
                GetCursorPos(out Point point);
                uint selected = TrackPopupMenuEx(menu, 0x0182, point.X, point.Y, window, IntPtr.Zero);
                if (expressions.Revision == revision && selected >= 3000 && selected < 3006)
                { expressions.Request(ExpressionRequest.Operation.Emotion, (int)selected - 3000); }
            }
            finally { DestroyMenu(menu); }
        }
        private void ExpressionMenu()
        {
            IntPtr menu = CreatePopupMenu();
            int revision = expressions.Revision;
            var choices = expressions.Catalog.Entries;
            try
            {
                for (int i = 0; i < choices.Count; i++)
                {
                    uint flags = choices[i].Available ? (i == expressions.SelectedIndex ? 8u : 0u) : 3u;
                    AppendMenu(menu, flags, new UIntPtr((uint)(2000 + i)), choices[i].Label.Replace("&", "&&"));
                }
                GetCursorPos(out Point point);
                uint selected = TrackPopupMenuEx(menu, 0x0182, point.X, point.Y, window, IntPtr.Zero);
                if (expressions.Revision == revision && selected >= 2000 && selected < 2000 + choices.Count && choices[(int)selected - 2000].Available)
                { expressions.Request(ExpressionRequest.Operation.Select, (int)selected - 2000); }
            }
            finally { DestroyMenu(menu); }
        }

        private void BuildFonts()
        {
            foreach (IntPtr font in new[] { titleFont, headingFont, bodyFont, smallFont, iconFont }) { if (font != IntPtr.Zero) { DeleteObject(font); } }
            titleFont = Font(23, 700); headingFont = Font(16, 600); bodyFont = Font(14, 400); smallFont = Font(12, 400);
            iconFont = Font(16, 400, "Segoe MDL2 Assets");
        }
        private IntPtr Font(int size, int weight, string face = "Segoe UI") =>
            CreateFont(-Mathf.RoundToInt(size * scale), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, face);
        private static uint NativeColor(uint rgb) => (rgb >> 16 & 255) | (rgb & 0xFF00) | (rgb & 255) << 16;
        private IntPtr Brush(uint color)
        {
            if (!brushes.TryGetValue(color, out IntPtr brush)) { brush = CreateSolidBrush(NativeColor(color)); brushes.Add(color, brush); }
            return brush;
        }
        private RectI Box(float x, float y, float w, float h) => new RectI
        { Left = Mathf.RoundToInt(x * scale), Top = Mathf.RoundToInt(y * scale), Right = Mathf.RoundToInt((x + w) * scale), Bottom = Mathf.RoundToInt((y + h) * scale) };
        private void Round(IntPtr dc, float x, float y, float w, float h, uint color, int radius = 12)
        {
            RectI box = Box(x, y, w, h);
            IntPtr oldBrush = SelectObject(dc, Brush(color)), oldPen = SelectObject(dc, GetStockObject(8));
            RoundRect(dc, box.Left, box.Top, box.Right, box.Bottom, Mathf.RoundToInt(radius * scale), Mathf.RoundToInt(radius * scale));
            SelectObject(dc, oldBrush); SelectObject(dc, oldPen);
        }
        private void Text(IntPtr dc, string value, float x, float y, float w, float h, IntPtr font, uint color = 0xEEE9F5, bool center = false, bool wrap = false)
        {
            RectI box = Box(x, y, w, h); IntPtr old = SelectObject(dc, font);
            SetBkMode(dc, 1); SetTextColor(dc, NativeColor(color));
            DrawText(dc, value, -1, ref box, 0x800u | (wrap ? 0x10u : 0x8024u) | (center ? 1u : 0u));
            SelectObject(dc, old);
        }
        private void NavigationItem(IntPtr dc, int id, int section)
        {
            Rect box = HitBox(id);
            bool selected = page == section;
            bool highlighted = hover == id || keyboard == id;
            if (selected || highlighted)
            { Round(dc, box.x, box.y, box.width, box.height, highlighted ? 0x3B3248u : 0x312840u, 12); }
            if (selected || keyboard == id) { Round(dc, box.x + 2, box.y + 12, 3, 16, 0xB79BEB, 3); }
            uint color = selected ? 0xDFCCFFu : 0xBFB6CFu;
            Text(dc, DesktopSettings.PageIcons[section], box.x + 11, box.y, 20, box.height, iconFont, color, true);
            Text(dc, DesktopSettings.PageNames[section], box.x + 38, box.y, box.width - 44, box.height, smallFont, selected ? 0xF2EAFBu : 0xDBD5E5u);
        }

        private void Button(IntPtr dc, int id, string label)
        {
            Rect box = HitBox(id);
            bool disabled = page == 4 && (id >= 6 && id <= 10 || id == 13)
                && (animations == null || animations.Busy || id == 13 && !animations.CanFlip);
            disabled |= page == 5 && id >= 6 && id <= 10 && (expressions == null || expressions.Busy
                || id != 6 && expressions.Selected == null || id == 10 && !expressions.Previewing);
            disabled |= page == 5 && id >= 15 && id <= 17 && (expressions == null || expressions.Busy
                || id == 16 && !DesktopBoni.Character.FacialProfile.CanAssign(expressions.Selected));
            disabled |= page == 0 && (id == 4 || id >= FirstRemoveRecentModel) && busy;
            bool highlighted = !disabled && (hover == id || keyboard == id);
            if (id != 0 || highlighted)
            { Round(dc, box.x, box.y, box.width, box.height, highlighted ? 0x463851u : id == 4 ? 0x392D4Bu : 0x282530u); }
            Text(dc, label, box.x + 5, box.y, box.width - 10, box.height, bodyFont, disabled ? 0x92899Fu : 0xEEE9F5u, true);
        }

        private void DrawRecentModels(IntPtr dc)
        {
            Text(dc, "Modelos recientes", 196, 307, 360, 28, headingFont);
            var recent = preferences.RecentModelPaths;
            if (recent.Count == 0)
            { Text(dc, "Tus modelos anteriores aparecerán acá.", 196, 338, 360, 32, smallFont, 0xC7C0D2); }
            for (int index = 0; index < recent.Count; index++)
            {
                int id = FirstRecentModel + index;
                Rect row = HitBox(id);
                bool highlighted = !busy && (hover == id || keyboard == id);
                Round(dc, row.x, row.y, row.width, row.height, highlighted ? 0x3B3248u : 0x282530u, 8);
                Text(dc, DesktopSettings.PageIcons[0], row.x + 10, row.y, 20, row.height, iconFont, 0xBFB6CF, true);
                Text(dc, System.IO.Path.GetFileName(recent[index]), row.x + 40, row.y, row.width - 74, row.height,
                    bodyFont, busy ? 0x92899Fu : 0xEEE9F5u);
                Text(dc, "›", row.xMax - 30, row.y, 20, row.height, headingFont, 0xBFB6CF, true);
                Button(dc, FirstRemoveRecentModel + index, "Quitar");
            }
        }
        private void Stepper(IntPtr dc, string label, string description, string value, int first, float y, float progress)
        {
            Round(dc, 196, y + 105, 360, 1, 0x302B39, 0);
            Text(dc, label, 196, y + 10, 220, 30, headingFont);
            Text(dc, description, 196, y + 43, 214, 36, smallFont, 0xC7C0D2, false, true);
            Button(dc, first, "−"); Button(dc, first + 1, "+");
            Text(dc, value, 464, y + 11, 42, 36, smallFont, 0xD5BDF7, true);
            Round(dc, 196, y + 87, 360, 4, 0x3D384B, 4);
            Round(dc, 196, y + 87, Mathf.Max(4, 360 * progress), 4, 0xAA8FD3, 4);
        }
        private void Paint(IntPtr target)
        {
            IntPtr output = BeginPaint(target, out PaintData paint), dc = CreateCompatibleDC(output);
            IntPtr bitmap = CreateCompatibleBitmap(output, Math.Max(1, width), Math.Max(1, height)), old = SelectObject(dc, bitmap);
            try
            {
                RectI all = new RectI { Right = width, Bottom = height }; FillRect(dc, ref all, Brush(0x191820));
                Round(dc, 0, 0, 600, 520, 0x191820, 24);
                Text(dc, "Configuración", 24, 21, 410, 38, titleFont);
                Button(dc, 0, "×");
                Round(dc, 173, 92, 1, 348, 0x2D2936, 0);
                NavigationItem(dc, 1, 0);
                NavigationItem(dc, 2, 1);
                NavigationItem(dc, 3, 2);
                NavigationItem(dc, 11, 3);
                NavigationItem(dc, 12, 4);
                NavigationItem(dc, 14, 5);
                NavigationItem(dc, 18, 6);
                NavigationItem(dc, VoiceTab, 7);
                NavigationItem(dc, VisionTab, 8);
                NavigationItem(dc, SpeechTab, 9);
                if (page == 0)
                {
                    Text(dc, "Modelo actual", 184, 94, 384, 30, headingFont);
                    Round(dc, 184, 156, 46, 46, 0x312840);
                    Text(dc, DesktopSettings.PageIcons[0], 184, 156, 46, 46, iconFont, 0xD5BDF7, true);
                    Text(dc, modelName, 242, 152, 310, 28, headingFont);
                    Text(dc, "Archivo local · VRM", 242, 180, 310, 22, smallFont, 0xC7C0D2);
                    Button(dc, 4, busy ? "Cargando modelo…" : "Elegir archivo VRM");
                    DrawRecentModels(dc);
                    Text(dc, "VRM 0.x y 1.0 · Humanoid · texturas hasta 2K", 196, 443, 360, 15, smallFont, 0xC7C0D2);
                }
                else if (page == 1)
                {
                    Text(dc, "Tamaño y movimiento", 184, 94, 384, 30, headingFont);
                    Stepper(dc, "Tamaño", "60–120 % · pasos de 5 %", Mathf.RoundToInt(preferences.CharacterScale * 100) + "%", 6, 140, (preferences.CharacterScale - 0.6f) / 0.6f);
                    Stepper(dc, "Caminata", "20–160 píxeles por segundo", preferences.WalkSpeed.ToString("0"), 8, 264, (preferences.WalkSpeed - 20) / 140);
                    Button(dc, 5, "Restablecer tamaño, velocidad y FPS");
                    Text(dc, "Al cambiar el tamaño vuelve a la barra de tareas.", 196, 430, 360, 22, smallFont, 0xC7C0D2);
                }
                else if (page == 2)
                {
                    Text(dc, "Rendimiento", 184, 94, 384, 26, headingFont);
                    Round(dc, 196, 195, 360, 1, 0x302B39, 0);
                    Text(dc, "FPS en reposo", 196, 130, 220, 26, headingFont);
                    Text(dc, "10–24 · quieta o sentada", 196, 158, 220, 22, smallFont, 0xC7C0D2);
                    Button(dc, 6, "−"); Button(dc, 7, "+"); Text(dc, preferences.IdleFps.ToString(), 464, 127, 42, 34, bodyFont, 0xD5BDF7, true);
                    Round(dc, 196, 280, 360, 1, 0x302B39, 0);
                    Text(dc, "FPS en movimiento", 196, 213, 220, 26, headingFont);
                    Text(dc, "Hasta 30 · caminar y arrastrar", 196, 241, 220, 22, smallFont, 0xC7C0D2);
                    Button(dc, 8, "−"); Button(dc, 9, "+"); Text(dc, preferences.ActiveFps.ToString(), 464, 210, 42, 34, bodyFont, 0xD5BDF7, true);
                    Rect toggle = HitBox(10);
                    if (hover == 10 || keyboard == 10) { Round(dc, toggle.x, toggle.y, toggle.width, toggle.height, 0x26232F); }
                    Text(dc, "Suavizar bordes", 208, 303, 220, 26, headingFont);
                    Text(dc, "Antialiasing MSAA 2x", 208, 329, 220, 22, smallFont, 0xC7C0D2);
                    Round(dc, 484, 314, 56, 27, preferences.SmoothEdges ? 0x9F82CAu : 0x514B5Bu, 26);
                    Round(dc, preferences.SmoothEdges ? 515 : 487, 317, 21, 21, 0xF4F0FA, 21);
                    Button(dc, 5, "Restablecer tamaño, velocidad y FPS");
                    Text(dc, $"Render: {Screen.width} × {Screen.height} · sin posprocesado", 196, 430, 360, 22, smallFont, 0xC7C0D2);
                }
                else if (page == 3)
                {
                    Text(dc, "Vida y gestos", 184, 94, 384, 26, headingFont);
                    Toggle(dc, 6, "Parpadeo", "Intervalos naturales y aleatorios", preferences.BlinkEnabled);
                    Toggle(dc, 7, "Mirada al cursor", "Ojos y cabeza con movimiento suave", preferences.GazeEnabled);
                    Toggle(dc, 8, "Expresiones", "Sonrisa y reacciones al movimiento", preferences.ExpressionsEnabled);
                    Toggle(dc, 9, "Actividades espontáneas", "Mirar alrededor y variar el reposo", preferences.AutonomyEnabled);
                    Toggle(dc, 10, "Frases espontáneas", "Globos breves con el chat cerrado", preferences.SpontaneousDialogueEnabled);
                }
                else if (page == 4)
                {
                    Text(dc, "Animaciones", 184, 94, 384, 26, headingFont);
                    Button(dc, 6, (animations == null ? "Reposo de pie" : AnimationSettingsView.SlotNames[(int)animations.SelectedSlot]) + "  ▾");
                    Text(dc, "Animación para esta acción", 184, 194, 384, 24, smallFont, 0xC7C0D2);
                    Button(dc, 7, (animations?.CurrentLabel ?? "Original") + "  ▾");
                    Button(dc, 8, animations != null && animations.Previewing ? "Detener prueba" : "Probar");
                    Button(dc, 9, "Restaurar original");
                    Button(dc, 13, "Girar 180°");
                    Button(dc, 10, animations != null && animations.Busy ? "Importando…" : "Importar animaciones…");
                    Text(dc, ".anim · .unitypackage · .zip · .bonianim", 184, 421, 384, 22, smallFont, 0xC7C0D2);
                    Text(dc, "Los archivos nuevos se convierten con Unity.", 184, 441, 384, 16, smallFont, 0xC7C0D2);
                }
                else if (page == 5)
                {
                    Text(dc, expressions?.Catalog.Summary ?? "Cargando expresiones…", 184, 98, 384, 40, headingFont, 0xEEE9F5, false, true);
                    Button(dc, 6, (expressions?.CurrentLabel ?? "Sin modelo") + " ▾");
                    Text(dc, expressions?.Details ?? "", 184, 185, 384, 40, smallFont, 0xC7C0D2, false, true);
                    Button(dc, 7, "−"); Button(dc, 8, "+");
                    Text(dc, (expressions?.Intensity ?? 35) + " %", 265, 230, 170, 32, headingFont, 0xD5BDF7, true);
                    Button(dc, 9, expressions != null && expressions.Previewing ? "Probando…" : "Probar");
                    Button(dc, 10, "Detener prueba");
                    Button(dc, 15, "Emoción: " + (expressions?.EmotionLabel ?? "") + " ▾");
                    Text(dc, "Asignada: " + (expressions?.AssignmentLabel ?? ""), 184, 367, 384, 26, smallFont, 0xC7C0D2);
                    Button(dc, 16, "Asignar expresión"); Button(dc, 17, "Sin asignar");
                }
                else if (page == 6)
                {
                    Text(dc, "IA y personalidad", 184, 94, 384, 26, headingFont);
                    Text(dc, "Proveedor de IA", 184, 119, 384, 20, smallFont, 0xC7C0D2);
                    Text(dc, ai?.Endpoint ?? "", 184, 177, 384, 20, smallFont, 0xC7C0D2);
                    if (ai != null && ai.Local)
                    {
                        Text(dc, "Chat local · sin clave de API", 184, 201, 384, 22, bodyFont, 0xD5BDF7);
                        Text(dc, ai.LocalHint, 184, 226, 246, 24, smallFont, 0xC7C0D2);
                    }
                    else { Text(dc, ai != null && ai.KeyStored ? "API key · guardada en Windows" : "API key · no guardada", 184, 201, 384, 20, smallFont, 0xC7C0D2); }
                    Text(dc, "Modelo de IA · consultado al proveedor", 184, 260, 384, 20, smallFont, 0xC7C0D2);
                    Text(dc, "Personalidad de este personaje (system prompt)", 184, 320, 384, 20, smallFont, 0xC7C0D2);
                }
                else if (page == 9 && ai?.Speech != null)
                {
                    var speech = ai.Speech;
                    Text(dc, "ElevenLabs", 184, 88, 154, 30, headingFont);
                    Text(dc, speech.Usage, 345, 91, 223, 24, smallFont, 0xD5BDF7, true);
                    Text(dc, speech.Stored && !speech.Editing ? "API key guardada en Windows" : "API key de ElevenLabs", 184, 121, 384, 22, smallFont);
                    Text(dc, "Voice ID  ·  Mis voces → Chispa → Copiar ID", 184, 182, 384, 22, smallFont);
                    for (int i = 6; i <= 10; i++) { Button(dc, i, speech.Label(i)); }
                    float fill = TrackWidth * speech.Volume / 100f;
                    Text(dc, "Volumen", 184, 329, 65, 32, smallFont);
                    Round(dc, TrackStart, 342, TrackWidth, 6, 0x43384F, 6);
                    if (fill > 0) { Round(dc, TrackStart, 342, fill, 6, 0xB79BEB, 6); }
                    Round(dc, TrackStart + fill - 7, 338, 14, 14, keyboard == VolumeSlider || hover == VolumeSlider ? 0xFFFFFFu : 0xDFCCFFu, 14);
                    Text(dc, speech.Volume + " %", 522, 329, 46, 32, smallFont, 0xD5BDF7, true);
                    Button(dc, 16, speech.Label(16));
                    Text(dc, "La lectura envía texto a ElevenLabs incluso con IA local. Probar guarda y consume créditos, incluso al 0 %.", 184, 365, 384, 42, smallFont, 0xD5CBE4, false, true);
                    Button(dc, 15, speech.Label(15)); Button(dc, 13, speech.Label(13));
                }
                else if (page == 8 && ai != null)
                {
                    Text(dc, "Visión espontánea", 184, 92, 384, 30, headingFont);
                    for (int i = 0; i < 5; i++) { Button(dc, 6 + i, ai.AutoVision.Label(i)); }
                    Text(dc, DesktopSettings.VisionNote, 184, 374, 384, 82, smallFont, 0xC7C0D2, false, true);
                }
                else if (page == 7)
                {
                    Text(dc, "Pulsar para hablar", 184, 94, 384, 30, headingFont);
                    Text(dc, "Whisper Base  ·  Español  ·  Local", 184, 128, 384, 22, smallFont, 0xC7C0D2);
                    Text(dc, "Atajo de teclado", 184, 172, 384, 28, bodyFont);
                    Button(dc, 6, choosingKey ? "Presioná el atajo…" : preferences.VoiceKey == 0 ?
                        "Asignar atajo" : VoiceShortcut.Label(preferences.VoiceKey) + "  ·  Cambiar");
                    Button(dc, 7, "Quitar");
                    Text(dc, choosingKey && unsupportedKey ? "Atajo no válido. Usá F1–F11 o Ctrl + Mayús + letra." :
                        "F1–F11 o Ctrl + Mayús + letra. Esc para cancelar.", 184, 262, 384, 26, smallFont, 0xD5BDF7);
                    Round(dc, 184, 308, 380, 1, 0x37313F, 0);
                    Text(dc, "Con el cursor en el chat, mantené el atajo para hablar. Al soltarlo, podés revisar el texto antes de enviarlo.",
                        184, 324, 380, 64, bodyFont, 0xE6DFEE, false, true);
                    Text(dc, "Hasta 30 segundos por dictado.", 184, 397, 380, 24, smallFont, 0xC7C0D2);
                }
                Round(dc, 24, 458, 552, 1, 0x37313F, 0);
                Text(dc, page == 9 && ai?.Speech != null ? ai.Speech.Status : page == 8 && ai != null ? ai.AutoVision.Status : page == 6 && ai != null ? ai.Status : status, 24, 470, 552, 38, smallFont, 0xCFC4DF, false, true);
                BitBlt(output, 0, 0, width, height, dc, 0, 0, 0x00CC0020);
            }
            finally { SelectObject(dc, old); DeleteObject(bitmap); DeleteDC(dc); EndPaint(target, ref paint); }
        }

        [DllImport("user32.dll")] private static extern short GetKeyState(int key);
        [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);

        private void Toggle(IntPtr dc, int id, string label, string description, bool enabled)
        {
            Rect box = HitBox(id);
            if (hover == id || keyboard == id) { Round(dc, box.x, box.y, box.width, box.height, 0x26232F); }
            if (id < 10) { Round(dc, box.x + 12, box.yMax + 2, box.width - 24, 1, 0x302B39, 0); }
            Text(dc, label, box.x + 12, box.y + 6, 276, 25, headingFont);
            Text(dc, description, box.x + 12, box.y + 32, 276, 22, smallFont, 0xC7C0D2);
            Round(dc, box.x + 300, box.y + 17, 56, 27, enabled ? 0x9F82CAu : 0x514B5Bu, 26);
            Round(dc, box.x + (enabled ? 331 : 303), box.y + 20, 21, 21, 0xF4F0FA, 21);
        }

        public void Dispose()
        {
            aiPage?.Dispose(); aiPage = null;
            if (disposed) { return; } disposed = true;
            if (window != IntPtr.Zero) { DestroyWindow(window); window = IntPtr.Zero; }
            foreach (IntPtr font in new[] { titleFont, headingFont, bodyFont, smallFont, iconFont }) { if (font != IntPtr.Zero) { DeleteObject(font); } }
            foreach (IntPtr brush in brushes.Values) { DeleteObject(brush); }
            UnregisterClass(className, instance);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct WindowClass
        { public uint Size, Style; public IntPtr Procedure; public int ClassExtra, WindowExtra; public IntPtr Instance, Icon, Cursor, Background; public string MenuName, ClassName; public IntPtr SmallIcon; }
        [StructLayout(LayoutKind.Sequential)] private struct RectI { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct PaintData
        { public IntPtr DC; public int Erase; public RectI Rectangle; public int Restore, Update; public uint R0, R1, R2, R3, R4, R5, R6, R7; }
        [StructLayout(LayoutKind.Sequential)] private struct MouseTracking { public uint Size, Flags; public IntPtr Window; public uint HoverTime; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct OpenFile
        {
            public int Size; public IntPtr Owner, Instance;
            [MarshalAs(UnmanagedType.LPWStr)] public string Filter;
            public IntPtr CustomFilter; public int MaxCustomFilter, FilterIndex;
            public IntPtr File;
            public int MaxFile; public IntPtr FileTitle; public int MaxFileTitle;
            public string InitialDirectory, Title; public uint Flags; public short FileOffset, ExtensionOffset;
            public string DefaultExtension; public IntPtr CustomData, Hook; public string TemplateName;
            public IntPtr Reserved; public uint ReservedCount, FlagsEx;
        }
        private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr parameter, IntPtr data);
        [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool GetOpenFileName(ref OpenFile data);
        [DllImport("comdlg32.dll")] private static extern uint CommDlgExtendedError();
        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", EntryPoint = "RegisterClassExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WindowClass definition);
        [DllImport("user32.dll", EntryPoint = "UnregisterClassW", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string name, IntPtr instance);
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint extended, string name, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
        [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr parameter, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetWindowText(IntPtr window, string text);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr window, bool enabled);
        [DllImport("gdi32.dll")] private static extern uint SetBkColor(IntPtr dc, uint color);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr order, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref Point point);
        [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref MouseTracking tracking);
        [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string label);
        [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr parameters);
        [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
        [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr window, out PaintData data);
        [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr window, ref PaintData data);
        [DllImport("user32.dll")] private static extern int FillRect(IntPtr dc, ref RectI rect, IntPtr brush);
        [DllImport("user32.dll", EntryPoint = "DrawTextW", CharSet = CharSet.Unicode)] private static extern int DrawText(IntPtr dc, string text, int count, ref RectI rect, uint flags);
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
