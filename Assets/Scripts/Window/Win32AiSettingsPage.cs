#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using DesktopBoni.AI;
using UnityEngine;

namespace DesktopBoni.Window
{
    // Child controls of the existing settings window. Secrets never enter the settings DTO.
    internal sealed class Win32AiSettingsPage : IDisposable
    {
        private readonly IntPtr parent;
        private readonly Action close;
        private readonly Dictionary<int, IntPtr> controls = new Dictionary<int, IntPtr>();
        private readonly Dictionary<IntPtr, IntPtr> oldProcedures = new Dictionary<IntPtr, IntPtr>();
        private readonly WindowProcedure procedure;
        private readonly IntPtr background = CreateSolidBrush(Color(0x24222E));
        private readonly IntPtr buttonBrush = CreateSolidBrush(Color(0x49385E));
        private readonly IntPtr lockedBrush = CreateSolidBrush(Color(0x35343E));
        private AiSettingsState state;
        private IntPtr font;
        private float scale;
        private bool visible, updating;
        private int profileRevision = -1, connectionRevision = -1, keyRevision = -1;
        private const int Provider = 6100, Key = 6101, SaveKey = 6102, DeleteKey = 6103,
            Model = 6104, Refresh = 6105, Prompt = 6106, Save = 6107, Restore = 6108, Unload = 6109, Vision = 6110;

        public Win32AiSettingsPage(IntPtr parent, Action close)
        { this.parent = parent; this.close = close; procedure = HandleControl; }

        public void Update(AiSettingsState value, float dpiScale, bool show)
        {
            state = value;
            if (state == null || !show)
            {
                if (visible && controls.Count > 0) { SetWindowText(controls[Key], ""); }
                visible = false;
                foreach (IntPtr control in controls.Values) { ShowWindow(control, 0); }
                return;
            }
            if (controls.Count == 0) { CreateControls(); }
            bool resized = Mathf.Abs(scale - dpiScale) > .001f;
            scale = dpiScale;
            if (resized)
            {
                IntPtr previous = font;
                font = CreateFont(-S(14), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
                foreach (IntPtr control in controls.Values) { SendMessage(control, 0x0030, font, new IntPtr(1)); }
                if (previous != IntPtr.Zero) { DeleteObject(previous); }
                Place(Provider, 184, 140, 384, 200); Place(Key, 184, 222, 236, 28);
                Place(SaveKey, 428, 222, 70, 28); Place(DeleteKey, 506, 222, 62, 28);
                Place(Vision, 335, 173, 233, 28);
                Place(Unload, 436, 208, 132, 34);
                Place(Model, 184, 282, 260, 180); Place(Refresh, 454, 282, 114, 30);
                Place(Prompt, 184, 342, 384, 64); Place(Save, 184, 417, 184, 32); Place(Restore, 384, 417, 184, 32);
            }
            updating = true;
            try
            {
                if (profileRevision != state.ProfileRevision)
                { SetWindowText(controls[Prompt], state.DraftPrompt); profileRevision = state.ProfileRevision; }
                if (keyRevision != state.KeyRevision)
                {
                    // Fixed mask only: the stored secret is never fetched for display.
                    SetWindowText(controls[Key], state.Local || state.KeyEditable ? "" : "********"); keyRevision = state.KeyRevision;
                    SendText(controls[Key], 0x1501, new IntPtr(1), state.KeyStored ? "Pegá la nueva API key" : "Pegá tu API key");
                }
                if (connectionRevision != state.ConnectionRevision)
                {
                    SendMessage(controls[Provider], 0x014E, new IntPtr(state.ProviderIndex), IntPtr.Zero);
                    SendMessage(controls[Model], 0x014B, IntPtr.Zero, IntPtr.Zero);
                    int selected = -1;
                    for (int i = 0; i < state.Models.Length; i++)
                    {
                        AiModel model = state.Models[i];
                        SendText(controls[Model], 0x0143, IntPtr.Zero, model.name == model.id ? model.id : model.name + " · " + model.id);
                        if (model.id == state.Model) { selected = i; }
                    }
                    if (selected < 0 && !string.IsNullOrEmpty(state.Model))
                    { selected = state.Models.Length; SendText(controls[Model], 0x0143, IntPtr.Zero, state.Model + " (sin verificar)"); }
                    if (selected >= 0) { SendMessage(controls[Model], 0x014E, new IntPtr(selected), IntPtr.Zero); }
                    connectionRevision = state.ConnectionRevision;
                }
                foreach (var control in controls)
                {
                    bool hide = state.Local && control.Key >= Key && control.Key <= DeleteKey || control.Key == Unload && !state.Local
                        || control.Key == Vision && !state.Flash;
                    EnableWindow(control.Value, !hide && (control.Key != Unload || !string.IsNullOrEmpty(state.Model)) && !state.Busy && state.CharacterId.Length == 64);
                    ShowWindow(control.Value, hide ? 0 : 5);
                }
                EnableWindow(controls[Key], !state.Busy && state.CharacterId.Length == 64 && state.KeyEditable);
                EnableWindow(controls[DeleteKey], !state.Busy && state.KeyStored);
                SetWindowText(controls[Vision], state.VisionLabel);
                SetWindowText(controls[SaveKey], state.KeyEditable ? "Guardar" : "Cambiar");
            }
            finally { updating = false; }
            visible = true;
        }

        private void CreateControls()
        {
            Add(Provider, "COMBOBOX", "", 0x50210203); Add(Key, "EDIT", "", 0x500100A0);
            Add(SaveKey, "BUTTON", "Guardar", 0x5001000B); Add(DeleteKey, "BUTTON", "Quitar", 0x5001000B);
            Add(Model, "COMBOBOX", "", 0x50210203); Add(Refresh, "BUTTON", "Verificar / ↻", 0x5001000B);
            Add(Prompt, "EDIT", "", 0x50211044); Add(Save, "BUTTON", "Guardar ajustes", 0x5001000B);
            Add(Vision, "BUTTON", "", 0x5001000B);
            Add(Unload, "BUTTON", "Liberar VRAM", 0x5001000B);
            Add(Restore, "BUTTON", "Restaurar prompt", 0x5001000B);
            foreach (string name in AiSettingsState.Names) { SendText(controls[Provider], 0x0143, IntPtr.Zero, name); }
            SendMessage(controls[Key], 0x00C5, new IntPtr(1024), IntPtr.Zero);
            SendMessage(controls[Prompt], 0x00C5, new IntPtr(8000), IntPtr.Zero);
        }
        private void Add(int id, string kind, string caption, uint style)
        {
            IntPtr control = CreateWindowEx(0, kind, caption, style, 0, 0, 1, 1, parent, new IntPtr(id), IntPtr.Zero, IntPtr.Zero);
            if (control == IntPtr.Zero) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            controls.Add(id, control);
            oldProcedures.Add(control, SetWindowLongPtr(control, -4, Marshal.GetFunctionPointerForDelegate(procedure)));
        }
        private IntPtr HandleControl(IntPtr target, uint message, IntPtr w, IntPtr l)
        {
            if (message == 0x0100)
            {
                if (w.ToInt32() == 27) { close(); return IntPtr.Zero; }
                if (w.ToInt32() == 9)
                {
                    if (state == null || state.Busy || state.CharacterId.Length != 64) { return IntPtr.Zero; }
                    int current = -1;
                    for (int id = Provider; id <= Vision; id++) { if (controls[id] == target) { current = id; break; } }
                    int direction = (GetAsyncKeyState(16) & 0x8000) != 0 ? -1 : 1;
                    int next = current;
                    for (int count = 0; count < controls.Count; count++)
                    { next += direction; if (next > Vision) { next = Provider; } if (next < Provider) { next = Vision; } if (IsWindowEnabled(controls[next])) { break; } }
                    SetFocus(controls[next]); return IntPtr.Zero;
                }
            }
            if (message == 0x0102 && (w.ToInt32() == 27 || w.ToInt32() == 9)) { return IntPtr.Zero; }
            return CallWindowProc(oldProcedures[target], target, message, w, l);
        }
        public bool HandleCommand(IntPtr parameter)
        {
            int id = parameter.ToInt32() & 0xFFFF, notification = (parameter.ToInt32() >> 16) & 0xFFFF;
            if (!visible || state == null || id < Provider || id > Vision) { return false; }
            if (updating || state.Busy) { return true; }
            if (id == Prompt && notification == 0x0300) { state.DraftPrompt = Text(Prompt, 8000); return true; }
            if (id == Provider && notification == 1)
            {
                int index = SendMessage(controls[Provider], 0x0147, IntPtr.Zero, IntPtr.Zero).ToInt32();
                if (index >= 0 && index < AiSettingsState.Providers.Length)
                { state.Request(AiSettingsRequest.Operation.Provider, AiSettingsState.Providers[index]); }
                return true;
            }
            if (id == Model && notification == 1)
            {
                int index = SendMessage(controls[Model], 0x0147, IntPtr.Zero, IntPtr.Zero).ToInt32();
                if (index >= 0 && index < state.Models.Length) { state.Request(AiSettingsRequest.Operation.SelectModel, state.Models[index].id); }
                return true;
            }
            if (notification != 0) { return true; }
            if (id == SaveKey)
            {
                if (!state.KeyEditable) { state.Request(AiSettingsRequest.Operation.EditKey); }
                else { string key = Text(Key, 1024); SetWindowText(controls[Key], ""); state.Request(AiSettingsRequest.Operation.SaveKey, key); }
            }
            if (id == DeleteKey) { state.Request(AiSettingsRequest.Operation.DeleteKey); }
            if (id == Refresh) { state.Request(AiSettingsRequest.Operation.RefreshModels); }
            if (id == Save) { state.Request(AiSettingsRequest.Operation.Save, prompt: Text(Prompt, 8000)); }
            if (id == Vision && state.Flash) { state.Request(AiSettingsRequest.Operation.ToggleVision); }
            if (id == Unload && state.Local) { state.Request(AiSettingsRequest.Operation.Unload); }
            if (id == Restore) { state.Request(AiSettingsRequest.Operation.RestorePrompt); }
            return true;
        }
        public IntPtr ColorControl(IntPtr dc, IntPtr target)
        {
            bool locked = state != null && !state.KeyEditable && controls.TryGetValue(Key, out IntPtr field) && target == field;
            SetTextColor(dc, Color(locked ? 0xAAA6B6u : 0xF1EBFAu)); SetBkColor(dc, Color(locked ? 0x35343Eu : 0x24222Eu));
            return locked ? lockedBrush : background;
        }
        public bool DrawButton(IntPtr data)
        {
            var item = Marshal.PtrToStructure<DrawItem>(data);
            int id = (int)item.ControlId;
            if (id != SaveKey && id != DeleteKey && id != Refresh && id != Save && id != Restore && id != Unload && id != Vision) { return false; }
            FillRect(item.DC, ref item.Rect, buttonBrush);
            IntPtr previous = SelectObject(item.DC, font);
            SetTextColor(item.DC, Color((item.State & 4) != 0 ? 0x99909Fu : 0xF1EBFAu)); SetBkMode(item.DC, 1);
            string label = Text((int)item.ControlId, 80);
            DrawText(item.DC, label, -1, ref item.Rect, 0x8025);
            if ((item.State & 16) != 0) { DrawFocusRect(item.DC, ref item.Rect); }
            SelectObject(item.DC, previous); return true;
        }
        private string Text(int id, int maximum)
        { var text = new StringBuilder(maximum + 1); GetWindowText(controls[id], text, text.Capacity); return text.ToString(); }
        private int S(int value) => Mathf.RoundToInt(value * scale);
        private void Place(int id, int x, int y, int width, int height) => MoveWindow(controls[id], S(x), S(y), S(width), S(height), true);
        private static uint Color(uint rgb) => (rgb >> 16 & 255) | (rgb & 0x00FF00) | (rgb & 255) << 16;
        public void Dispose()
        {
            foreach (var item in oldProcedures) { SetWindowLongPtr(item.Key, -4, item.Value); }
            foreach (IntPtr control in controls.Values) { DestroyWindow(control); }
            controls.Clear(); oldProcedures.Clear();
            if (font != IntPtr.Zero) { DeleteObject(font); }
            DeleteObject(background); DeleteObject(buttonBrush); DeleteObject(lockedBrush);
        }
        [StructLayout(LayoutKind.Sequential)] private struct RectI { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct DrawItem
        { public uint ControlType, ControlId, ItemId, Action, State; public IntPtr Window, DC; public RectI Rect; public UIntPtr Data; }
        private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint extended, string name, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] private static extern IntPtr CallWindowProc(IntPtr procedure, IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] private static extern IntPtr SendText(IntPtr window, uint message, IntPtr w, string text);
        [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
        [DllImport("user32.dll", EntryPoint = "SetWindowTextW", CharSet = CharSet.Unicode)] private static extern bool SetWindowText(IntPtr window, string text);
        [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr window, bool enable);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
        [DllImport("user32.dll")] private static extern int FillRect(IntPtr dc, ref RectI rect, IntPtr brush);
        [DllImport("user32.dll")] private static extern bool DrawFocusRect(IntPtr dc, ref RectI rect);
        [DllImport("user32.dll", EntryPoint = "DrawTextW", CharSet = CharSet.Unicode)] private static extern int DrawText(IntPtr dc, string text, int count, ref RectI rect, uint flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] private static extern uint SetBkColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll", EntryPoint = "CreateFontW", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeout, uint charset, uint outputPrecision, uint clipPrecision, uint quality, uint family, string face);
    }
}
#endif
