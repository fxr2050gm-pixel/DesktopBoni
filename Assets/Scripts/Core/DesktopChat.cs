using UnityEngine;
using DesktopBoni.Window;
using DesktopBoni.AI;
using DesktopBoni.Character;
using Situation = DesktopBoni.Core.SituationalDialogue.Situation;

namespace DesktopBoni.Core
{
    // The Editor fallback shares session state and layout with the native Windows UI.
    public sealed class DesktopChat : MonoBehaviour
    {
        private TransparentWindow desktop;
        private DesktopControls controls;
        private DesktopMovement movement;
        private readonly ChatAnchor anchor = new ChatAnchor();
        private Vector2 viewportSize;
        private readonly ChatSession session = new ChatSession();
        private readonly SituationalDialogue dialogue = new SituationalDialogue(Random.Range);
        private AiConversationController conversation;
        private AutoVisionController vision;
        private bool visionAside;
        private bool open, aside, native, historyOpen, focusInput;
        private Situation? pendingAside;
        private double asideAt, nextDialogueCheck;
        private string draft = "";
        private Vector2 scroll;
        private float nextTick, lastTick;
        private ChatLayout layout;
        private string measuredReply, replyPreview;
        private Vector2 replyTextSize;
        private float measuredReplyScale;
        private bool showFullReply;
        private GUIStyle text, heading, field, button;
        private Font chatFont;
        public bool Focused { get; private set; }

        public void Initialize(TransparentWindow window, DesktopControls owner, DesktopMovement characterMovement, AiServiceClient service)
        {
            desktop = window; controls = owner; movement = characterMovement;
            conversation = new AiConversationController(service, session, window.CaptureMonitorAsync);
            vision = new AutoVisionController(owner.AiSettings.AutoVision, service.CallAsync, window.CaptureMonitorAsync,
                () => CanObserve, line => ShowLine(line, Time.unscaledTimeAsDouble, true));
            vision.Skipped += reason => Debug.Log("Visión espontánea · " + reason, this);
            movement.Interacted += OnInteraction;
            movement.HeadPatted += OnHeadPat;
            movement.AutonomousWindowSeated += OnWindowSeat;
            movement.FloorRestStarted += OnFloorRest;
            movement.AutonomousWindowLanded += OnWindowLanding;
            movement.RecoveredFromLostSeat += OnSeatLost;
            movement.LandedOnAnotherMonitor += OnMonitorDrop;
            movement.WaveStarted += OnWave;
            session.Submitted += OnMessage;
            session.Answered += owner.AiSettings.Speech.Speak;
            session.Cleared += owner.AiSettings.Speech.Stop;
        }
        public void SetModel(string identity) { Close(); vision?.ClearMemory(); draft = ""; session.Bind(identity); OnInteraction(); }
        public void Show()
        {
            vision?.Reset(Time.unscaledTimeAsDouble);
            if (aside) { Close(); }
            pendingAside = null;
            open = true;
            session.VoiceKey = controls.Settings.VoiceKey;
            anchor.Reset();
            session.Greet();
            native = desktop.ShowChat(session, movement.DesktopAnchor, movement.State == CharacterState.Sit, movement.HasDesktopAnchor, true);
            focusInput = !native;
            lastTick = Time.unscaledTime;
            nextTick = 0;
        }
        public void Close()
        {
            if (open) { controls?.AiSettings?.Speech?.Stop(); }
            if (!aside) { vision?.Reset(Time.unscaledTimeAsDouble); }
            open = aside = historyOpen = Focused = false;
            pendingAside = null;
            session.Cancel();
            session.DismissBubble();
            desktop?.HideChat();
        }

        private void OnInteraction() { vision?.Reset(Time.unscaledTimeAsDouble); dialogue.Interacted(Time.unscaledTimeAsDouble); }
        private void OnMessage(string id, string text) { controls.AiSettings.Speech.Stop(); OnInteraction(); }
        private void OnHeadPat() { OnInteraction(); QueueAside(Situation.HeadPat, 0); }
        private void OnWindowSeat() { QueueAside(Situation.WindowSeat, .3); }
        private void OnFloorRest() { QueueAside(Situation.FloorRest, .85); }
        private void OnWindowLanding() { QueueAside(Situation.WindowLanding, .2); }
        private void OnMonitorDrop()
        {
            if (aside) { Close(); }
            QueueAside(Situation.MonitorDrop, .25);
        }
        private void OnWave() { QueueAside(Situation.Wave, 1.15); }
        private void OnSeatLost()
        {
            if (aside) { Close(); }
            QueueAside(Situation.SeatLost, .25);
        }

        private bool CanShow => !open && !aside && !desktop.IsInputProtected && movement.HasDesktopAnchor && !session.Busy
            && !controls.State.MovementSuspended && !controls.State.WalkingPaused
            && movement.State != CharacterState.Drag && movement.State != CharacterState.Fall;

        private bool CanSpeak => CanShow && controls.Settings.SpontaneousDialogueEnabled;
        private bool CanObserve => CanShow && !pendingAside.HasValue && !session.Unloading && !controls.LoadingModel
            && !controls.AiSettings.Busy && !desktop.IsPresentationSuppressed;

        private void QueueAside(Situation situation, double delay)
        {
            if (!CanSpeak || pendingAside == Situation.HeadPat) { return; }
            pendingAside = situation;
            asideAt = Time.unscaledTimeAsDouble + delay;
        }

        private void TickDialogue(double now)
        {
            if (!CanSpeak) { pendingAside = null; return; }
            if (pendingAside.HasValue)
            {
                if (now < asideAt) { return; }
                Situation situation = pendingAside.Value;
                pendingAside = null;
                if (situation == Situation.WindowSeat && movement.State != CharacterState.Sit ||
                    situation == Situation.FloorRest && movement.Activities.Activity != CompanionActivity.FloorRest ||
                    situation == Situation.Wave && movement.Activities.Activity != CompanionActivity.Wave) { return; }
                ShowAside(situation, now);
            }
            else if (now >= nextDialogueCheck)
            {
                nextDialogueCheck = now + .5;
                if (controls.Settings.AutonomyEnabled && movement.State == CharacterState.Idle && !movement.Activities.IsGesture)
                { ShowAside(Situation.Bored, now); }
            }
        }

        private void ShowAside(Situation situation, double now)
        {
            string line = dialogue.Take(situation, now);
            if (line != null && ShowLine(line, now, false)) { Debug.Log($"Frase espontánea ({situation}): {line}", this); }
        }

        private bool ShowLine(string line, double now, bool automatic)
        {
            if (!session.TryShowAside(line)) { return false; }
            visionAside = automatic;
            anchor.Reset();
            aside = true;
            native = desktop.ShowChat(session, movement.DesktopAnchor, movement.State == CharacterState.Sit, movement.HasDesktopAnchor, false);
            lastTick = (float)now;
            nextTick = 0;
            if (automatic) { Debug.Log("Visión espontánea · globo mostrado.", this); }
            return true;
        }

        private void Update()
        {
            if (open && native && !desktop.IsChatInputOpen) { Close(); }
            if (aside && (!session.BubbleVisible || (visionAside ? !controls.AiSettings.AutoVision.Enabled : !controls.Settings.SpontaneousDialogueEnabled) || controls.State.MovementSuspended
                || controls.State.WalkingPaused || movement.State == CharacterState.Drag || movement.State == CharacterState.Fall)) { Close(); }
            vision?.Tick(Time.unscaledTimeAsDouble, session.CharacterId);
            if (!open && !aside && vision?.Busy != true) { TickDialogue(Time.unscaledTimeAsDouble); }
            if ((!open && !aside) || Time.unscaledTime < nextTick) { return; }
            float now = Time.unscaledTime, elapsed = now - lastTick;
            lastTick = now; nextTick = now + .1f;
            if (native)
            {
                desktop.TickChat(elapsed, movement.DesktopAnchor, movement.State == CharacterState.Sit, movement.HasDesktopAnchor);
                Focused = open && desktop.IsChatFocused;
                return;
            }
            Rect character = desktop.GetCharacterClientBounds();
            Vector2 size = new Vector2(Screen.width, Screen.height);
            if (viewportSize != size) { anchor.Reset(); viewportSize = size; }
            anchor.Resolve(character, new Vector2(character.center.x, character.yMin + character.height * .14f),
                movement.DesktopAnchor, movement.State == CharacterState.Sit, movement.HasDesktopAnchor, now);
            layout = GetLayout();
            Vector2 pointer = new Vector2(UnityEngine.Input.mousePosition.x, Screen.height - UnityEngine.Input.mousePosition.y);
            session.Tick(elapsed, open && (historyOpen || layout.Bubble.Contains(pointer)));
            if (!Application.isFocused) { Focused = false; }
        }
        public bool ContainsClientPoint(int x, int y, int width, int height)
        {
            if (native || (!open && !aside) || width <= 0 || height <= 0) { return false; }
            Vector2 point = new Vector2(x * (float)Screen.width / width, y * (float)Screen.height / height);
            return open && layout.Input.Contains(point) || (historyOpen ? layout.History.Contains(point) : session.BubbleVisible && layout.Bubble.Contains(point));
        }
        private void EnsureStyles()
        {
            if (text != null) { return; }
            chatFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Variable Text", "Segoe UI" }, 16);
            text = new GUIStyle(GUI.skin.label) { font = chatFont, fontSize = 16, wordWrap = true, padding = new RectOffset() };
            text.normal.textColor = new Color32(241, 235, 250, 255);
            heading = new GUIStyle(text) { fontStyle = FontStyle.Bold, fontSize = 17 };
            field = new GUIStyle(GUI.skin.textField) { font = chatFont, fontSize = 16 };
            button = new GUIStyle(GUI.skin.button) { font = chatFont, fontSize = 13 };
        }
        private static void Panel(Rect area)
        {
            GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color32(57, 50, 68, 255), 0, 15);
            GUI.DrawTexture(new Rect(area.x + 1, area.y + 1, area.width - 2, area.height - 2), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, new Color32(36, 33, 45, 255), 0, 14);
        }

        private ChatLayout GetAsideLayout(Rect workArea)
        {
            var content = new GUIContent(session.Reply);
            float width = Mathf.Min(ChatLayout.AsideTextWidth, text.CalcSize(content).x + 2);
            return ChatLayout.PlaceAside(workArea, anchor.Bounds, anchor.Head, 1, new Vector2(width, text.CalcHeight(content, width) + 2));
        }

        private ChatLayout GetLayout()
        {
            var workArea = new Rect(0, 0, Screen.width, Screen.height);
            if (aside && text != null) { return GetAsideLayout(workArea); }
            ChatLayout placed = ChatLayout.Place(workArea, anchor.Bounds, anchor.Head, 1);
            if (text == null || !session.BubbleVisible) { return placed; }

            float scale = placed.Scale;
            if (measuredReply != session.Reply || measuredReplyScale != scale)
            {
                int originalSize = text.fontSize;
                text.fontSize = Mathf.Max(1, Mathf.RoundToInt(originalSize * scale));
                replyPreview = ChatSession.Preview(session.Reply, value => MeasureReply(value, scale).y <= ChatLayout.ReplyTextHeight);
                replyTextSize = MeasureReply(replyPreview, scale);
                text.fontSize = originalSize;
                showFullReply = replyPreview != session.Reply;
                measuredReply = session.Reply;
                measuredReplyScale = scale;
            }
            return placed.WithReply(replyTextSize, showFullReply);
        }

        private Vector2 MeasureReply(string value, float scale)
        {
            var content = new GUIContent(value);
            float width = Mathf.Min(ChatLayout.ReplyTextWidth * scale, text.CalcSize(content).x + 2);
            return new Vector2(width, text.CalcHeight(content, width) + 2) / scale;
        }

        private void OnGUI()
        {
            if ((!open && !aside) || native) { return; }
            EnsureStyles();
            if (aside)
            {
                layout = GetLayout();
                if (!session.BubbleVisible) { return; }
                GUI.depth = -120;
                Rect bounds = layout.Bubble;
                Panel(bounds);
                float padding = ChatLayout.AsidePadding * layout.Scale;
                float textWidth = Mathf.Max(1, bounds.width - padding - (ChatLayout.AsideCloseSpace + ChatLayout.TailWidth) * layout.Scale);
                int originalSize = text.fontSize;
                text.fontSize = Mathf.Max(1, Mathf.RoundToInt(originalSize * layout.Scale));
                var content = new GUIContent(session.Reply);
                float textHeight = text.CalcHeight(content, textWidth);
                GUI.Label(new Rect(bounds.x + padding, bounds.center.y - textHeight / 2, textWidth, textHeight), content, text);
                text.fontSize = originalSize;
                if (GUI.Button(new Rect(bounds.xMax - 31, bounds.center.y - 12, 24, 24), "×", button)) { session.DismissBubble(); }
                return;
            }
            var e = Event.current;
            if (open && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                if (historyOpen) { historyOpen = false; focusInput = true; }
                else { Close(); }
                e.Use(); return;
            }
            if (historyOpen && e.type == EventType.KeyDown && (e.control || e.command) && e.keyCode == KeyCode.C)
            { if (session.History.Count > 0) { GUIUtility.systemCopyBuffer = session.CopyHistory(); } e.Use(); }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Return && Focused)
            { if (session.Submit(draft)) { draft = ""; } e.Use(); }
            GUI.depth = -120;
            if (open)
            {
                Rect input = layout.Input;
                Panel(input);
                if (GUI.Button(new Rect(input.x + 8, input.y + 12, 68, 40), "Historial", button)) { historyOpen = !historyOpen; if (historyOpen) { session.OpenHistory(); } }
                GUI.SetNextControlName("BoniChatInput");
                draft = GUI.TextField(new Rect(input.x + 84, input.y + 15, Mathf.Max(20, input.width - 170), 34), draft, ChatSession.MaximumMessageLength, field);
                if (focusInput) { GUI.FocusControl("BoniChatInput"); focusInput = false; }
                Focused = Application.isFocused && (GUI.GetNameOfFocusedControl() == "BoniChatInput" || historyOpen);
                if (GUI.Button(new Rect(input.xMax - 78, input.y + 14, 40, 36), session.Busy ? "■" : "➤", button))
                { if (session.Busy) { session.Cancel(); } else if (session.Submit(draft)) { draft = ""; } }
                if (GUI.Button(new Rect(input.xMax - 33, input.y + 18, 26, 28), "×", button)) { Close(); return; }
            }
            if (!historyOpen && !session.BubbleVisible) { return; }
            if (!historyOpen)
            {
                layout = GetLayout();
                DrawReply();
                return;
            }
            Rect box = layout.History;
            Panel(box);
            GUI.Label(new Rect(box.x + 18, box.y + 14, box.width - 140, 28), "Historial", heading);
            if (GUI.Button(new Rect(box.xMax - 34, box.y + 10, 24, 26), "×", button)) { historyOpen = false; }
            if (session.LocalModel)
            {
                Rect unload = new Rect(box.xMax - 146, box.y + 10, 32, 28);
                if (GUI.Button(unload, "⏏", button)) { session.RequestUnload(); }
                GUI.Label(new Rect(box.x + 103, box.y + 12, 180, 26),
                    session.MemoryStatus.Length == 0 && unload.Contains(e.mousePosition) ? "Liberar VRAM" : session.MemoryStatus);
            }
            if (GUI.Button(new Rect(box.xMax - 108, box.y + 10, 66, 28), "Nueva", button)) { session.NewConversation(); draft = ""; }
            DrawHistory(new Rect(box.x + 18, box.y + 53, box.width - 36, Mathf.Max(1, box.height - 67)));
        }

        private void DrawReply()
        {
            Rect box = layout.Bubble;
            Panel(box);
            float scale = layout.Scale;
            float width = box.width / scale - ChatLayout.TailWidth, height = box.height / scale;
            Rect close = ChatLayout.ReplyClose(width);
            Rect label = ChatLayout.ReplyText(width, height, showFullReply);
            int originalSize = text.fontSize;
            text.fontSize = Mathf.Max(1, Mathf.RoundToInt(originalSize * scale));
            GUI.Label(new Rect(box.position + label.position * scale, label.size * scale), replyPreview, text);
            text.fontSize = originalSize;
            if (GUI.Button(new Rect(box.position + close.position * scale, close.size * scale), "×", button)) { session.DismissBubble(); }
            if (!showFullReply) { return; }
            Rect footer = ChatLayout.ReplyFooter(width, height);
            if (GUI.Button(new Rect(box.position + footer.position * scale, footer.size * scale), "Ver completo", button)) { historyOpen = true; session.OpenHistory(); }
        }

        private void DrawHistory(Rect viewport)
        {
            if (session.History.Count == 0)
            { GUI.Label(viewport, "Todavía no hay mensajes.", text); return; }

            float width = Mathf.Max(1, viewport.width - 16);
            float limit = Mathf.Max(1, width * .8f - 26);
            float height = 0;
            foreach (ChatSession.Message message in session.History)
            { height += text.CalcHeight(new GUIContent(message.Text), limit) + 28; }
            scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0, 0, width, height));
            float top = 0;
            foreach (ChatSession.Message message in session.History)
            {
                var content = new GUIContent(message.Text);
                float rowWidth = Mathf.Min(limit, text.CalcSize(content).x + 1) + 26;
                float rowHeight = text.CalcHeight(content, limit) + 20;
                bool system = message.Author == ChatSession.Speaker.System;
                bool outgoing = message.Author == ChatSession.Speaker.User;
                float left = system ? (width - rowWidth) / 2 : outgoing ? width - rowWidth : 0;
                if (!system)
                {
                    Color fill = outgoing ? new Color32(74, 56, 100, 255) : new Color32(48, 53, 65, 255);
                    GUI.DrawTexture(new Rect(left, top, rowWidth, rowHeight), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, fill, 0, 10);
                }
                text.normal.textColor = system ? new Color32(200, 190, 212, 255) : new Color32(245, 241, 250, 255);
                GUI.Label(new Rect(left + 13, top + 10, rowWidth - 26, rowHeight - 20), content, text);
                top += rowHeight + 8;
            }
            text.normal.textColor = new Color32(241, 235, 250, 255);
            GUI.EndScrollView();
        }
        private void OnDisable() { Close(); }
        private void OnDestroy()
        {
            if (movement != null)
            {
                movement.Interacted -= OnInteraction;
                movement.HeadPatted -= OnHeadPat;
                movement.AutonomousWindowSeated -= OnWindowSeat;
                movement.FloorRestStarted -= OnFloorRest;
                movement.AutonomousWindowLanded -= OnWindowLanding;
                movement.RecoveredFromLostSeat -= OnSeatLost;
                movement.LandedOnAnotherMonitor -= OnMonitorDrop;
                movement.WaveStarted -= OnWave;
            }
            session.Submitted -= OnMessage;
            if (controls != null && controls.AiSettings?.Speech != null)
            {
                session.Answered -= controls.AiSettings.Speech.Speak;
                session.Cleared -= controls.AiSettings.Speech.Stop;
            }
            if (chatFont != null) { Destroy(chatFont); }
            conversation?.Dispose();
        }
    }
}
