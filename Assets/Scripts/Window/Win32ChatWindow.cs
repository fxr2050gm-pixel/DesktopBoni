#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DesktopBoni.Core;
using DesktopBoni.Config;
using UnityEngine;

namespace DesktopBoni.Window
{
    // Event-painted native UI; no additional Unity camera, render target or polling thread.
    internal sealed class Win32ChatWindow : IDisposable
    {
        private const uint BackgroundColor = 0x24212D;
        private const int HistoryTop = 53;
        private readonly IntPtr owner, instance;
        private readonly string className;
        private readonly WindowProcedure procedure, editProcedure;
        private readonly ChatSession session;
        private readonly Win32Microphone microphone = new Win32Microphone();
        private readonly string whisperFolder = VoiceFolder();
        private CancellationTokenSource dictation;
        private Task<string> transcript;
        private bool Dictating => microphone.Recording || transcript != null;
        private bool voiceKeyDown;

        private static string VoiceFolder()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-desktopBoniSettings");
            string data = index >= 0 && index + 1 < args.Length
                ? Path.GetDirectoryName(Path.GetFullPath(args[index + 1]))
                : Path.Combine(Application.dataPath, "..", "UserData");
            return Path.Combine(data, "Whisper");
        }
        private IntPtr input, bubble, history, edit, oldEditProcedure;
        private IntPtr bodyFont, titleFont, smallFont;
        private readonly IntPtr background = CreateSolidBrush(Color(BackgroundColor));
        private readonly IntPtr edge = CreateSolidBrush(Color(0x393244));
        private readonly IntPtr accent = CreateSolidBrush(Color(0xB599DE));
        private readonly IntPtr buttonBrush = CreateSolidBrush(Color(0x49385E));
        private readonly IntPtr outgoingBrush = CreateSolidBrush(Color(0x4A3864));
        private readonly IntPtr incomingBrush = CreateSolidBrush(Color(0x303541));
        private readonly List<Rect> historyRows = new List<Rect>(ChatSession.MaximumEntries);
        private bool unloadHover;
        private bool open, historyOpen, disposed, tailRight;
        private int pressed = -1, keyboard = -1, revision = -1;
        private int inputRevision = -1;
        private float scale;
        private Rect inputRect, bubbleRect, historyRect;
        private string measuredAside;
        private float measuredAsideDpi;
        private Vector2 asideTextSize;
        private string measuredReply, replyPreview;
        private float measuredReplyScale;
        private Vector2 replyTextSize;
        private bool showFullReply;
        private int historyRevision = -1, selectedMessage = -1;
        private float historyWidth, historyContentHeight, historyScroll;
        private bool scrollToLatest = true;
        public bool Focused
        {
            get { IntPtr foreground = GetForegroundWindow(); return InputOpen && (foreground == input || foreground == history); }
        }
        public bool Open => open;
        public bool InputOpen { get; private set; }

        public Win32ChatWindow(IntPtr owner, ChatSession session)
        {
            this.owner = owner; this.session = session;
            instance = GetModuleHandle(null);
            className = "DesktopBoniChat" + System.Diagnostics.Process.GetCurrentProcess().Id;
            procedure = HandleMessage; editProcedure = HandleEdit;
            var definition = new WindowClass { Size = (uint)Marshal.SizeOf<WindowClass>(), Style = 3,
                Instance = instance, Procedure = Marshal.GetFunctionPointerForDelegate(procedure), ClassName = className,
                Cursor = LoadCursor(IntPtr.Zero, new IntPtr(32512)) };
            if (RegisterClassEx(ref definition) == 0) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            try
            {
                // Bubble cannot activate or steal keyboard focus from other applications.
                bool inputTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniInputTest") >= 0;
                input = Create(inputTest ? 0x00040008u : 0x00000088u, "Desktop Boni · Chat", className, 0x82000000, owner);
                bubble = Create(0x08000088, "Desktop Boni · Respuesta", className, 0x80000000, owner);
                history = Create(inputTest ? 0x00040008u : 0x00000088u, "Desktop Boni · Historial", className, 0x82000000, input);
                edit = Create(0, "", "EDIT", 0x50010080, input);
                SendMessage(edit, 0x00C5, new IntPtr(ChatSession.MaximumMessageLength), IntPtr.Zero);
                SendText(edit, 0x1501, new IntPtr(1), "Escribí un mensaje…");
                oldEditProcedure = SetWindowLongPtr(edit, -4, Marshal.GetFunctionPointerForDelegate(editProcedure));
                if (oldEditProcedure == IntPtr.Zero) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            }
            catch { Dispose(); throw; }
        }

        private IntPtr Create(uint extended, string title, string type, uint style, IntPtr parent)
        {
            IntPtr result = CreateWindowEx(extended, type, title, style, 0, 0, 1, 1, parent, IntPtr.Zero, instance, IntPtr.Zero);
            if (result == IntPtr.Zero) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            return result;
        }

        public void Show(bool inputOpen)
        {
            if (inputOpen)
            {
                SendText(edit, 0x1501, new IntPtr(1), session.VoiceKey == 0 ? "Escribí un mensaje…" :
                    "Hablar · " + VoiceShortcut.Label(session.VoiceKey));
            }
            open = true; InputOpen = inputOpen; historyOpen = false; keyboard = -1;
            revision = -1;
            ShowWindow(history, 0);
        }
        public void FocusInput() { SetForegroundWindow(input); SetFocus(edit); }
        public void Hide()
        {
            CancelVoice();
            open = InputOpen = historyOpen = false;
            session.Cancel();
            ShowWindow(input, 0); ShowWindow(bubble, 0); ShowWindow(history, 0);
            session.DismissBubble();
        }

        public void Tick(Rect workArea, Rect character, Vector2 head, float dpiScale, double elapsed)
        {
            if (!open || disposed) { return; }
            if (inputRevision != session.InputRevision)
            { CancelVoice(); inputRevision = session.InputRevision; SendText(edit, 0x000C, IntPtr.Zero, ""); }
            if (InputOpen && Dictating) { UpdateVoice(); }
            ChatLayout layout = InputOpen ? ChatLayout.Place(workArea, character, head, dpiScale)
                : ChatLayout.PlaceAside(workArea, character, head, dpiScale, MeasureAside(dpiScale));
            bool fontsChanged = Mathf.Abs(scale - layout.Scale) > .001f;
            if (fontsChanged)
            {
                scale = layout.Scale;
                BuildFonts();
                SendMessage(edit, 0x0030, bodyFont, new IntPtr(1));
                historyRevision = -1;
                MoveWindow(edit, S(84), S(18), S(209), S(28), true);
            }
            bool tailChanged = tailRight != layout.TailOnRight;
            tailRight = layout.TailOnRight;
            if (InputOpen)
            {
                if (session.BubbleVisible)
                {
                    MeasureReply();
                    layout = layout.WithReply(replyTextSize, showFullReply);
                }
                Place(input, layout.Input, ref inputRect, fontsChanged, true);
            }
            Place(bubble, layout.Bubble, ref bubbleRect, fontsChanged || tailChanged, session.BubbleVisible && !historyOpen);
            if (InputOpen) { Place(history, layout.History, ref historyRect, fontsChanged, historyOpen); }
            bool reading = InputOpen && (historyOpen || GetCursorPos(out Point cursor) && bubbleRect.Contains(new Vector2(cursor.X, cursor.Y)));
            session.Tick(elapsed, reading);
            bool hover = historyOpen && session.LocalModel && GetCursorPos(out Point pos)
                && Hit(history, (pos.X - historyRect.x) / scale, (pos.Y - historyRect.y) / scale) == 3;
            if (hover != unloadHover) { unloadHover = hover; InvalidateRect(history, IntPtr.Zero, false); }
            if (revision != session.Revision)
            {
                revision = session.Revision;
                if (historyOpen) { InvalidateRect(history, IntPtr.Zero, false); }
                InvalidateRect(bubble, IntPtr.Zero, false);
                InvalidateRect(input, IntPtr.Zero, false);
            }
            ShowWindow(bubble, session.BubbleVisible && !historyOpen ? 8 : 0);
        }

        private void Place(IntPtr window, Rect rect, ref Rect previous, bool rebuild, bool visible)
        {
            bool resized = previous.size != rect.size;
            if (previous != rect || rebuild)
            {
                SetWindowPos(window, new IntPtr(-1), Mathf.RoundToInt(rect.x), Mathf.RoundToInt(rect.y),
                    Mathf.Max(1, Mathf.RoundToInt(rect.width)), Mathf.Max(1, Mathf.RoundToInt(rect.height)), 0x0010);
                previous = rect;
                if (resized || rebuild)
                {
                    IntPtr region;
                    if (window == bubble)
                    {
                        int x = tailRight ? 0 : S(ChatLayout.TailWidth);
                        float bodyWidth = rect.width / scale - ChatLayout.TailWidth;
                        region = CreateRoundRectRgn(x, 0, x + S(bodyWidth) + 1, Mathf.RoundToInt(rect.height) + 1, S(28), S(28));
                        Point[] triangle = TailPoints();
                        IntPtr tail = CreatePolygonRgn(triangle, 3, 1);
                        CombineRgn(region, region, tail, 2); DeleteObject(tail);
                    }
                    else { region = CreateRoundRectRgn(0, 0, Mathf.RoundToInt(rect.width) + 1, Mathf.RoundToInt(rect.height) + 1, S(28), S(28)); }
                    if (SetWindowRgn(window, region, true) == 0) { DeleteObject(region); }
                    InvalidateRect(window, IntPtr.Zero, false);
                }
            }
            ShowWindow(window, visible ? 8 : 0);
        }
        private Point[] TailPoints()
        {
            float center = bubbleRect.height / scale / 2;
            if (InputOpen) { center = Mathf.Min(ChatLayout.ReplyTailCenter, center); }
            float halfHeight = InputOpen ? 11 : 7;
            int inside = tailRight ? Mathf.RoundToInt(bubbleRect.width) - S(ChatLayout.TailWidth + 3) : S(ChatLayout.TailWidth + 3);
            return new[] { new Point { X = inside, Y = S(center - halfHeight) },
                new Point { X = tailRight ? Mathf.RoundToInt(bubbleRect.width) : 0, Y = S(center) },
                new Point { X = inside, Y = S(center + halfHeight) } };
        }

        private Vector2 MeasureAside(float dpiScale)
        {
            if (measuredAside == session.Reply && measuredAsideDpi == dpiScale) { return asideTextSize; }
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            IntPtr font = CreateChatFont(Mathf.RoundToInt(16 * dpiScale), 400);
            IntPtr previous = SelectObject(dc, font);
            var measure = new RectI { Right = Mathf.CeilToInt(ChatLayout.AsideTextWidth * dpiScale) };
            DrawText(dc, session.Reply, -1, ref measure, 0x2C10);
            SelectObject(dc, previous);
            DeleteObject(font);
            DeleteDC(dc);
            measuredAside = session.Reply;
            measuredAsideDpi = dpiScale;
            asideTextSize = new Vector2(Mathf.Ceil(measure.Right / dpiScale) + 2, Mathf.Ceil(measure.Bottom / dpiScale) + 2);
            return asideTextSize;
        }

        private static Rect AsideClose(float width, float height) => new Rect(width - 28, (height - 24) / 2, 24, 24);

        private void MeasureReply()
        {
            if (measuredReply == session.Reply && measuredReplyScale == scale) { return; }
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            IntPtr oldFont = SelectObject(dc, bodyFont);
            try
            {
                replyPreview = ChatSession.Preview(session.Reply, value =>
                {
                    Vector2 size = MeasureReplyText(dc, value);
                    return size.x <= ChatLayout.ReplyTextWidth + 2 && size.y <= ChatLayout.ReplyTextHeight;
                });
                replyTextSize = MeasureReplyText(dc, replyPreview);
                showFullReply = replyPreview != session.Reply;
                measuredReply = session.Reply;
                measuredReplyScale = scale;
            }
            finally { SelectObject(dc, oldFont); DeleteDC(dc); }
        }

        private Vector2 MeasureReplyText(IntPtr dc, string value)
        {
            var measure = new RectI { Right = S(ChatLayout.ReplyTextWidth - 2) };
            DrawText(dc, value, -1, ref measure, 0x2C10);
            return new Vector2(measure.Right / scale + 2, measure.Bottom / scale + 2);
        }

        private void StartVoice()
        {
            if (Dictating || !InputOpen) { return; }
            if (historyOpen) { ToggleHistory(); }
            SetFocus(edit);
            if (!WhisperDictation.Available(whisperFolder))
            { session.ShowReply("Falta Whisper Base en UserData/Whisper.", false); return; }
            if (!microphone.Start())
            { session.ShowReply("Revisá el micrófono predeterminado y sus permisos en Windows.", false); return; }
            InvalidateRect(input, IntPtr.Zero, false);
        }

        private void FinishVoice()
        {
            if (!microphone.Recording) { return; }
            byte[] pcm = microphone.Finish();
            dictation = new CancellationTokenSource();
            CancellationToken token = dictation.Token;
            transcript = Task.Run(async () =>
            {
                try { return await WhisperDictation.Recognize(whisperFolder, pcm, token); }
                catch (Exception) { return null; }
            });
            InvalidateRect(input, IntPtr.Zero, false);
        }

        private void CancelVoice()
        {
            voiceKeyDown = false;
            if (!Dictating) { return; }
            microphone.Dispose();
            if (pressed == 3) { pressed = -1; ReleaseCapture(); }
            dictation?.Cancel();
            dictation?.Dispose();
            dictation = null;
            transcript = null;
            InvalidateRect(input, IntPtr.Zero, false);
        }

        private void UpdateVoice()
        {
            if (microphone.Full) { FinishVoice(); }
            if (transcript == null || !transcript.IsCompleted) { return; }
            string text = transcript.Result;
            transcript = null;
            dictation.Dispose();
            dictation = null;
            InvalidateRect(input, IntPtr.Zero, false);
            if (string.IsNullOrWhiteSpace(text))
            {
                session.ShowReply(text == null ? "No se pudo transcribir con Whisper." : "Mantené apretado Hablar mientras hablás.", false);
                return;
            }
            var draft = new StringBuilder(ChatSession.MaximumMessageLength + 1);
            GetWindowText(edit, draft, draft.Capacity);
            string combined = WhisperDictation.Append(draft.ToString(), text);
            if (combined.Length > ChatSession.MaximumMessageLength)
            { session.ShowReply("El dictado no entra. Acortá el borrador y probá otra vez.", false); return; }
            var end = new IntPtr(draft.Length);
            SendMessage(edit, 0x00B1, end, end); // EM_SETSEL
            SendText(edit, 0x00C2, new IntPtr(1), combined.Substring(draft.Length)); // Undoable EM_REPLACESEL
            SendMessage(edit, 0x00B7, IntPtr.Zero, IntPtr.Zero);
        }

        private void Submit()
        {
            if (Dictating) { return; }
            var value = new StringBuilder(ChatSession.MaximumMessageLength + 1);
            GetWindowText(edit, value, value.Capacity);
            if (!session.Submit(value.ToString())) { return; }
            SendText(edit, 0x000C, IntPtr.Zero, "");
            historyOpen = false; ShowWindow(history, 0);
            FocusInput();
        }
        private void ToggleHistory()
        {
            historyOpen = !historyOpen;
            ShowWindow(history, historyOpen ? 5 : 0);
            if (historyOpen)
            {
                session.OpenHistory();
                selectedMessage = -1;
                scrollToLatest = true;
                SetForegroundWindow(history);
                SetFocus(history);
                InvalidateRect(history, IntPtr.Zero, false);
            }
            else { FocusInput(); }
        }
        private void CloseFromInput()
        {
            Hide();
            // Release the edit control's keyboard focus without changing the pause preference.
            SetForegroundWindow(owner);
        }
        private int Hit(IntPtr target, float x, float y)
        {
            if (target == input)
            {
                if (new Rect(8, 9, 68, 46).Contains(new Vector2(x, y))) { return 0; }
                if (new Rect(296, 12, 62, 40).Contains(new Vector2(x, y))) { return 3; }
                if (new Rect(362, 12, 42, 40).Contains(new Vector2(x, y))) { return 1; }
                if (new Rect(408, 12, 30, 40).Contains(new Vector2(x, y))) { return 2; }
            }
            else if (target == bubble)
            {
                float offset = tailRight ? 0 : ChatLayout.TailWidth;
                float width = bubbleRect.width / scale - ChatLayout.TailWidth, height = bubbleRect.height / scale;
                Rect close = InputOpen ? ChatLayout.ReplyClose(width) : AsideClose(width, height);
                Vector2 point = new Vector2(x, y);
                close.x += offset;
                if (close.Contains(point)) { return 2; }
                if (InputOpen && showFullReply && ChatLayout.ReplyFooter(width, height).Contains(new Vector2(x - offset, y))) { return 0; }
            }
            else if (target == history)
            {
                if (session.LocalModel && new Rect(286, 10, 32, 30).Contains(new Vector2(x, y))) { return 3; }
                if (new Rect(326, 10, 66, 30).Contains(new Vector2(x, y))) { return 1; }
                if (new Rect(400, 10, 30, 30).Contains(new Vector2(x, y))) { return 2; }
            }
            return -1;
        }
        private void Activate(IntPtr target, int hit)
        {
            if (target == input)
            {
                if (hit == 0) { ToggleHistory(); }
                else if (hit == 1) { if (session.Busy) { session.Cancel(); } else { Submit(); } }
                else if (hit == 2) { CloseFromInput(); }
            }
            else if (target == bubble)
            {
                if (hit == 2) { session.DismissBubble(); ShowWindow(bubble, 0); }
                else if (hit == 0) { ToggleHistory(); }
            }
            else if (target == history && hit == 3) { session.RequestUnload(); }
            else if (target == history && hit == 2) { ToggleHistory(); }
            else if (target == history && hit == 1) { session.NewConversation(); }
        }

        private float HistoryViewportHeight => Mathf.Max(1, historyRect.height / Mathf.Max(.1f, scale) - HistoryTop - 14);
        private float MaxHistoryScroll => Mathf.Max(0, historyContentHeight - HistoryViewportHeight);

        private void ScrollHistory(float pixels)
        {
            historyScroll = Mathf.Clamp(historyScroll + pixels, 0, MaxHistoryScroll);
            InvalidateRect(history, IntPtr.Zero, false);
        }

        private bool HandleHistoryKey(int key)
        {
            switch (key)
            {
                case 9: ToggleHistory(); return true;
                case 113: session.NewConversation(); return true;
                case 33: ScrollHistory(-HistoryViewportHeight); return true;
                case 34: ScrollHistory(HistoryViewportHeight); return true;
                case 35: ScrollHistory(historyContentHeight); return true;
                case 36: ScrollHistory(-historyContentHeight); return true;
                case 38: ScrollHistory(-32); return true;
                case 40: ScrollHistory(32); return true;
            }
            bool control = (GetKeyState(0x11) & 0x8000) != 0;
            if (control && key == 'A')
            {
                selectedMessage = -1;
                InvalidateRect(history, IntPtr.Zero, false);
                return true;
            }
            if (control && key == 'C' && session.History.Count != 0)
            {
                GUIUtility.systemCopyBuffer = selectedMessage >= 0 && selectedMessage < session.History.Count
                    ? session.History[selectedMessage].Text : session.CopyHistory();
                return true;
            }
            return false;
        }

        private void SelectMessage(float x, float y)
        {
            if (y < HistoryTop || y >= HistoryTop + HistoryViewportHeight) { return; }
            selectedMessage = -1;
            for (int index = 0; index < historyRows.Count; index++)
            {
                if (!historyRows[index].Contains(new Vector2(x, y - HistoryTop + historyScroll))) { continue; }
                selectedMessage = index;
                break;
            }
            InvalidateRect(history, IntPtr.Zero, false);
        }

        private void DrawHistory(IntPtr dc, float width)
        {
            if (historyRevision != session.HistoryRevision || historyWidth != width)
            {
                scrollToLatest |= historyScroll >= MaxHistoryScroll - 2;
                if (historyRevision != session.HistoryRevision) { selectedMessage = -1; }
                historyRevision = session.HistoryRevision;
                historyWidth = width;
                historyRows.Clear();
                float top = 0;
                IntPtr oldFont = SelectObject(dc, bodyFont);
                foreach (ChatSession.Message message in session.History)
                {
                    bool system = message.Author == ChatSession.Speaker.System;
                    float limit = Mathf.Max(48, width * (system ? .84f : .77f) - 26);
                    var measure = new RectI { Right = S(limit) };
                    DrawText(dc, message.Text, -1, ref measure, 0x2C10);
                    float rowWidth = Mathf.Clamp(measure.Right / scale + 26, 48, limit + 26);
                    float rowHeight = Mathf.Max(18, measure.Bottom / scale) + 20;
                    float left = system ? (width - rowWidth) / 2 : message.Author == ChatSession.Speaker.User ? width - rowWidth - 18 : 18;
                    historyRows.Add(new Rect(left, top, rowWidth, rowHeight));
                    top += rowHeight + 8;
                }
                SelectObject(dc, oldFont);
                historyContentHeight = Mathf.Max(0, top - 8);
            }
            historyScroll = scrollToLatest ? MaxHistoryScroll : Mathf.Clamp(historyScroll, 0, MaxHistoryScroll);
            scrollToLatest = false;
            if (historyRows.Count == 0)
            {
                Text(dc, "Todavía no hay mensajes.", 18, HistoryTop, width - 36, HistoryViewportHeight, bodyFont, 0xBDB3CD, 0x8025);
                return;
            }
            int saved = SaveDC(dc);
            IntersectClipRect(dc, 0, S(HistoryTop), S(width), S(HistoryTop + HistoryViewportHeight));
            for (int index = 0; index < historyRows.Count; index++)
            {
                Rect row = historyRows[index];
                if (row.yMax <= historyScroll) { continue; }
                if (row.y >= historyScroll + HistoryViewportHeight) { break; }
                row.y += HistoryTop - historyScroll;
                ChatSession.Message message = session.History[index];
                bool system = message.Author == ChatSession.Speaker.System;
                if (index == selectedMessage) { Round(dc, row.x - 1, row.y - 1, row.width + 2, row.height + 2, accent, 20); }
                if (!system)
                { Round(dc, row.x, row.y, row.width, row.height, message.Author == ChatSession.Speaker.User ? outgoingBrush : incomingBrush, 20); }
                Text(dc, message.Text, row.x + 13, row.y + 10, row.width - 26, row.height - 20, bodyFont,
                    system ? 0xC8BED4u : 0xF5F1FAu, system ? 0x2811u : 0x2810u);
            }
            RestoreDC(dc, saved);
            if (MaxHistoryScroll > 0)
            {
                float thumb = Mathf.Min(HistoryViewportHeight, Mathf.Max(12, HistoryViewportHeight * HistoryViewportHeight / historyContentHeight));
                float y = HistoryTop + (HistoryViewportHeight - thumb) * historyScroll / MaxHistoryScroll;
                Round(dc, width - 8, y, 3, thumb, buttonBrush, 3);
            }
        }

        private bool HandleVoiceKey(uint message, IntPtr w, IntPtr l)
        {
            if (session.VoiceKey == 0 || !InputOpen) { return false; }
            if (message == 0x0008 && voiceKeyDown)
            {
                voiceKeyDown = false;
                if (microphone.Recording) { CancelVoice(); }
            }
            if (message != 0x0100 && message != 0x0101 && message != 0x0104 && message != 0x0105) { return false; }
            int key = w.ToInt32();
            if (message == 0x0101 || message == 0x0105)
            {
                if (!voiceKeyDown || !VoiceShortcut.Releases(session.VoiceKey, key)) { return false; }
                voiceKeyDown = false;
                FinishVoice();
                return true;
            }
            if (voiceKeyDown && key == (session.VoiceKey & 255)) { return true; }
            if (VoiceShortcut.FromKey(key, GetKeyState(17) < 0, GetKeyState(16) < 0) != session.VoiceKey ||
                GetKeyState(18) < 0 || GetKeyState(91) < 0 || GetKeyState(92) < 0) { return false; }
            if ((l.ToInt64() & (1L << 30)) == 0 && !Dictating && GetForegroundWindow() == input)
            {
                StartVoice();
                voiceKeyDown = microphone.Recording;
            }
            return true;
        }

        private IntPtr HandleEdit(IntPtr target, uint message, IntPtr w, IntPtr l)
        {
            if (HandleVoiceKey(message, w, l)) { return IntPtr.Zero; }
            if (message == 0x0102 && session.VoiceKey >= VoiceShortcut.ControlShift &&
                w.ToInt32() == (session.VoiceKey & 255) - 64 && GetKeyState(17) < 0 && GetKeyState(16) < 0)
            { return IntPtr.Zero; }
            if (message == 0x0100)
            {
                if (w.ToInt32() == 13) { Submit(); return IntPtr.Zero; }
                if (w.ToInt32() == 27) { CloseFromInput(); return IntPtr.Zero; }
                if (w.ToInt32() == 9) { keyboard = 0; SetFocus(input); InvalidateRect(input, IntPtr.Zero, false); return IntPtr.Zero; }
            }
            if (message == 0x0102 && (w.ToInt32() == 13 || w.ToInt32() == 27 || w.ToInt32() == 9)) { return IntPtr.Zero; }
            return CallWindowProc(oldEditProcedure, target, message, w, l);
        }
        private IntPtr HandleMessage(IntPtr target, uint message, IntPtr w, IntPtr l)
        {
            if (target == input && HandleVoiceKey(message, w, l)) { return IntPtr.Zero; }
            if (message == 0x000F) { Paint(target); return IntPtr.Zero; }
            if (message == 0x0014) { return new IntPtr(1); }
            if (message == 0x0010) { if (target == history) { ToggleHistory(); } else { CloseFromInput(); } return IntPtr.Zero; }
            if (message == 0x0133 || message == 0x0138)
            { SetTextColor(w, Color(0xF1EBFA)); SetBkColor(w, Color(BackgroundColor)); return background; }
            if (message == 0x0100)
            {
                int key = w.ToInt32();
                if (key == 27) { if (target == history) { ToggleHistory(); } else { CloseFromInput(); } return IntPtr.Zero; }
                if (target == history && HandleHistoryKey(key)) { return IntPtr.Zero; }
                if (target == input && key == 9)
                { keyboard++; if (keyboard > 2) { keyboard = -1; SetFocus(edit); } InvalidateRect(input, IntPtr.Zero, false); return IntPtr.Zero; }
                if (target == input && (key == 13 || key == 32) && keyboard >= 0) { Activate(input, keyboard); return IntPtr.Zero; }
            }
            if (target == history && message == 0x020A)
            {
                ScrollHistory(-unchecked((short)(w.ToInt64() >> 16)) / 120f * 58);
                return IntPtr.Zero;
            }
            if (message == 0x0201)
            {
                pressed = Hit(target, unchecked((short)l.ToInt64()) / scale, unchecked((short)(l.ToInt64() >> 16)) / scale);
                if (pressed >= 0) { SetCapture(target); }
                if (target == input && pressed == 3 && GetCapture() == input) { StartVoice(); }
                return IntPtr.Zero;
            }
            if (message == 0x0202)
            {
                int started = pressed; pressed = -1;
                if (target == input && started == 3 && !voiceKeyDown) { FinishVoice(); }
                ReleaseCapture();
                int hit = Hit(target, unchecked((short)l.ToInt64()) / scale, unchecked((short)(l.ToInt64() >> 16)) / scale);
                if (hit >= 0 && hit == started) { Activate(target, hit); }
                else if (target == history && hit < 0)
                { SelectMessage(unchecked((short)l.ToInt64()) / scale, unchecked((short)(l.ToInt64() >> 16)) / scale); }
                return IntPtr.Zero;
            }
            if (message == 0x0215 || message == 0x001F || (message == 0x001C && w == IntPtr.Zero))
            {
                if (target == input && microphone.Recording && (!voiceKeyDown || message != 0x0215)) { CancelVoice(); }
                pressed = -1;
            }
            return DefWindowProc(target, message, w, l);
        }

        private int S(float value) => Mathf.RoundToInt(value * Mathf.Max(.1f, scale));
        private static uint Color(uint rgb) => (rgb >> 16 & 255) | (rgb & 0x00FF00) | (rgb & 255) << 16;
        private void BuildFonts()
        {
            // Child controls must stop referencing old GDI fonts before deletion.
            IntPtr oldBody = bodyFont, oldTitle = titleFont, oldSmall = smallFont;
            bodyFont = Font(16, 400); titleFont = Font(17, 600); smallFont = Font(12, 400);
            SendMessage(edit, 0x0030, bodyFont, IntPtr.Zero);
            if (oldBody != IntPtr.Zero) { DeleteObject(oldBody); }
            if (oldTitle != IntPtr.Zero) { DeleteObject(oldTitle); }
            if (oldSmall != IntPtr.Zero) { DeleteObject(oldSmall); }
        }
        private IntPtr Font(int size, int weight) => CreateChatFont(S(size), weight);
        private static IntPtr CreateChatFont(int pixels, int weight) =>
            CreateFont(-pixels, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI Variable Text");
        private void Round(IntPtr dc, float x, float y, float width, float height, IntPtr brush, float radius)
        {
            IntPtr previous = SelectObject(dc, brush), pen = SelectObject(dc, GetStockObject(8));
            RoundRect(dc, S(x), S(y), S(x + width), S(y + height), S(radius), S(radius));
            SelectObject(dc, previous); SelectObject(dc, pen);
        }
        private void Text(IntPtr dc, string text, float x, float y, float width, float height, IntPtr font, uint color, uint flags = 0x8024)
        {
            IntPtr previous = SelectObject(dc, font);
            SetTextColor(dc, Color(color)); SetBkMode(dc, 1);
            var rect = new RectI { Left = S(x), Top = S(y), Right = S(x + width), Bottom = S(y + height) };
            DrawText(dc, text, -1, ref rect, flags); SelectObject(dc, previous);
        }
        private void Paint(IntPtr target)
        {
            IntPtr output = BeginPaint(target, out PaintData paint);
            GetClientRect(target, out RectI client);
            IntPtr dc = CreateCompatibleDC(output), bitmap = CreateCompatibleBitmap(output, Math.Max(1, client.Right), Math.Max(1, client.Bottom));
            IntPtr previous = SelectObject(dc, bitmap);
            try
            {
                FillRect(dc, ref client, background);
                float width = client.Right / Mathf.Max(.1f, scale), height = client.Bottom / Mathf.Max(.1f, scale);
                float offset = target == bubble && !tailRight ? ChatLayout.TailWidth : 0;
                float bodyWidth = target == bubble ? width - ChatLayout.TailWidth : width;
                Round(dc, offset, 0, bodyWidth, height, edge, 28);
                Round(dc, offset + 1, 1, bodyWidth - 2, height - 2, background, 26);
                if (target == input)
                {
                    Text(dc, "◷", 22, 8, 36, 24, titleFont, 0xDCD2ED, 0x8025);
                    Text(dc, "Historial", 8, 32, 68, 22, smallFont, 0xDCD2ED, 0x8025);
                    Round(dc, 296, 12, 62, 40, Dictating ? buttonBrush : edge, 12);
                    Text(dc, microphone.Recording ? "● REC" : transcript != null ? "Pasando…" : "Hablar",
                        296, 12, 62, 40, smallFont, microphone.Recording ? 0xFFB3C5u : 0xE5CFFFu, 0x8025);
                    Round(dc, 362, 12, 42, 40, buttonBrush, 12);
                    Text(dc, session.Busy ? "■" : "➤", 362, 12, 42, 40, titleFont, 0xE5CFFF, 0x8025);
                    Text(dc, "×", 408, 12, 30, 40, titleFont, 0xDDD4EB, 0x8025);
                    if (keyboard >= 0 && GetFocus() == input)
                    { Round(dc, keyboard == 0 ? 12 : keyboard == 1 ? 365 : 410, 55, keyboard == 0 ? 60 : 24, 2, accent, 0); }
                }
                else if (target == history)
                {
                    Text(dc, "Historial", 18, 12, 300, 30, titleFont, 0xEFE9F8);
                    if (session.LocalModel)
                    {
                        string hint = unloadHover && session.MemoryStatus.Length == 0 ? "Liberar VRAM" : session.MemoryStatus;
                        Text(dc, hint, 104, 10, 178, 30, smallFont, 0xDCD2ED, 0x8026);
                        if (unloadHover) { Round(dc, 286, 10, 32, 30, buttonBrush, 10); }
                        IntPtr oldPen = SelectObject(dc, GetStockObject(8)), oldBrush = SelectObject(dc, accent);
                        Polygon(dc, new[] { new Point { X = S(302), Y = S(17) },
                            new Point { X = S(311), Y = S(26) }, new Point { X = S(293), Y = S(26) } }, 3);
                        SelectObject(dc, oldBrush); SelectObject(dc, oldPen);
                        Round(dc, 294, 29, 16, 3, accent, 2);
                    }
                    Round(dc, 326, 10, 66, 30, buttonBrush, 10);
                    Text(dc, "Nueva", 326, 10, 66, 30, smallFont, 0xE5CFFF, 0x8025);
                    Text(dc, "×", 400, 10, 30, 30, titleFont, 0xDDD4EB, 0x8025);
                    DrawHistory(dc, width);
                }
                else if (target == bubble)
                {
                    IntPtr brush = SelectObject(dc, background), pen = SelectObject(dc, GetStockObject(8));
                    Polygon(dc, TailPoints(), 3); SelectObject(dc, brush); SelectObject(dc, pen);
                    if (InputOpen) { DrawReply(dc, offset, bodyWidth, height); }
                    else
                    {
                        Rect close = AsideClose(bodyWidth, height);
                        Text(dc, "×", offset + close.x, close.y, close.width, close.height, titleFont, 0xDDD4EB, 0x8025);
                        float textWidth = bodyWidth - ChatLayout.AsidePadding - ChatLayout.AsideCloseSpace;
                        float textY = Mathf.Max(ChatLayout.AsideVerticalPadding, (height - asideTextSize.y) / 2);
                        Text(dc, session.Reply, offset + ChatLayout.AsidePadding, textY, textWidth,
                            height - textY, bodyFont, 0xF1EBFA, 0x2810);
                    }
                }
                BitBlt(output, 0, 0, client.Right, client.Bottom, dc, 0, 0, 0x00CC0020);
            }
            finally { SelectObject(dc, previous); DeleteObject(bitmap); DeleteDC(dc); EndPaint(target, ref paint); }
        }

        private void DrawReply(IntPtr dc, float offset, float width, float height)
        {
            Rect close = ChatLayout.ReplyClose(width);
            Text(dc, "×", offset + close.x, close.y, close.width, close.height, titleFont, 0xDDD4EB, 0x8025);
            if (replyPreview != null)
            {
                Rect text = ChatLayout.ReplyText(width, height, showFullReply);
                Text(dc, replyPreview, offset + text.x, text.y, text.width, text.height, bodyFont, 0xF1EBFA, 0x2810);
            }
            if (showFullReply)
            {
                Rect footer = ChatLayout.ReplyFooter(width, height);
                Text(dc, "Ver completo", offset + footer.x, footer.y, footer.width, footer.height, smallFont, 0xC7B3F0);
            }
        }

        public void Dispose()
        {
            if (disposed) { return; } disposed = true;
            CancelVoice();
            if (edit != IntPtr.Zero && oldEditProcedure != IntPtr.Zero) { SetWindowLongPtr(edit, -4, oldEditProcedure); }
            if (history != IntPtr.Zero) { DestroyWindow(history); }
            if (bubble != IntPtr.Zero) { DestroyWindow(bubble); }
            if (input != IntPtr.Zero) { DestroyWindow(input); }
            foreach (IntPtr item in new[] { bodyFont, titleFont, smallFont, background, edge, accent, buttonBrush, outgoingBrush, incomingBrush })
            { if (item != IntPtr.Zero) { DeleteObject(item); } }
            UnregisterClass(className, instance);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct WindowClass
        {
            public uint Size, Style; public IntPtr Procedure; public int ClassExtra, WindowExtra;
            public IntPtr Instance, Icon, Cursor, Background; public string MenuName, ClassName; public IntPtr SmallIcon;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RectI { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct PaintData
        {
            public IntPtr DC; public int Erase; public RectI Rectangle; public int Restore, Update;
            public uint R0, R1, R2, R3, R4, R5, R6, R7;
        }
        private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", EntryPoint = "RegisterClassExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WindowClass definition);
        [DllImport("user32.dll", EntryPoint = "UnregisterClassW", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string name, IntPtr instance);
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint extended, string name, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] private static extern IntPtr CallWindowProc(IntPtr procedure, IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] private static extern IntPtr SendText(IntPtr window, uint message, IntPtr w, string text);
        [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr order, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetFocus();
        [DllImport("user32.dll")] private static extern short GetKeyState(int key);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetCapture();
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out RectI rect);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
        [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr window, out PaintData data);
        [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr window, ref PaintData data);
        [DllImport("user32.dll")] private static extern int FillRect(IntPtr dc, ref RectI rect, IntPtr brush);
        [DllImport("user32.dll", EntryPoint = "DrawTextW", CharSet = CharSet.Unicode)] private static extern int DrawText(IntPtr dc, string text, int count, ref RectI rect, uint flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool RestoreDC(IntPtr dc, int saved);
        [DllImport("gdi32.dll")] private static extern int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
        [DllImport("gdi32.dll")] private static extern IntPtr CreatePolygonRgn(Point[] points, int count, int fillMode);
        [DllImport("gdi32.dll")] private static extern int CombineRgn(IntPtr dest, IntPtr source1, IntPtr source2, int mode);
        [DllImport("gdi32.dll")] private static extern bool Polygon(IntPtr dc, Point[] points, int count);
        [DllImport("gdi32.dll")] private static extern bool RoundRect(IntPtr dc, int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
        [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] private static extern uint SetBkColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll", EntryPoint = "CreateFontW", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeout, uint charset, uint outputPrecision, uint clipPrecision, uint quality, uint family, string face);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
    }
}
#endif
