using System;
using System.Collections.Generic;
using DesktopBoni.AI;

namespace DesktopBoni.Core
{
    // Only completed turns enter the bounded context. All conversations live in RAM.
    public sealed class ChatSession
    {
        public const int MaximumMessageLength = 2000;
        public const int MaximumEntries = 100;
        public enum Speaker { User, Companion, System }

        public readonly struct Message
        {
            public Speaker Author { get; }
            public string Text { get; }

            public Message(Speaker author, string text) { Author = author; Text = text; }
        }

        private sealed class Conversation
        {
            public readonly List<Message> History = new List<Message>();
            public readonly List<AiChatMessage> Context = new List<AiChatMessage>();
            public string ContextKey = "";
        }
        private readonly Dictionary<string, Conversation> conversations = new Dictionary<string, Conversation>();
        private readonly Queue<string> order = new Queue<string>();
        private Conversation current = new Conversation();
        private string pending = "", pendingText = "";
        private double remaining;
        public IReadOnlyList<Message> History => current.History;
        public string CharacterId { get; private set; } = "";
        public string Reply { get; private set; } = "";
        public bool BubbleVisible { get; private set; }
        public bool Busy => pending.Length != 0;
        public int Revision { get; private set; }
        public int InputRevision { get; private set; }
        public int VoiceKey { get; internal set; }
        public int HistoryRevision { get; private set; }
        public event Action<string, string> Submitted;
        public event Action<string> Answered;
        public event Action Cleared;
        public event Action<string> Cancelled;
        public event Action HistoryOpened, UnloadRequested;
        public bool LocalModel { get; private set; }
        public bool Unloading { get; private set; }
        public string MemoryStatus { get; private set; } = "";
        private double statusSeconds;
        public void OpenHistory()
        {
            LocalModel = false;
            HistoryOpened?.Invoke();
        }
        internal void SetLocalModel(bool available) { LocalModel = available; Revision++; }
        public void RequestUnload()
        {
            if (!LocalModel || Unloading || UnloadRequested == null) { return; }
            if (Busy) { FinishUnload("Esperá la respuesta"); return; }
            Unloading = true; MemoryStatus = "Liberando…"; Revision++;
            UnloadRequested.Invoke();
        }
        internal void FinishUnload(string message)
        {
            Unloading = false; MemoryStatus = message; statusSeconds = 4; Revision++;
        }

        public void Bind(string identity)
        {
            Cancel(); DismissBubble();
            LocalModel = false; MemoryStatus = ""; Unloading = false;
            CharacterId = identity ?? "";
            if (!conversations.TryGetValue(CharacterId, out current))
            {
                if (order.Count >= 8) { conversations.Remove(order.Dequeue()); }
                current = new Conversation(); conversations[CharacterId] = current; order.Enqueue(CharacterId);
            }
            InputRevision++; HistoryRevision++; Revision++;
        }
        public bool Submit(string text)
        {
            if (Busy || Unloading || string.IsNullOrWhiteSpace(text)) { return false; }
            text = text.Trim();
            if (text.Length > MaximumMessageLength) { text = text.Substring(0, MaximumMessageLength); }
            pending = Guid.NewGuid().ToString("N"); pendingText = text;
            Append(Speaker.User, text); ShowReply("Respondiendo…", false);
            Submitted?.Invoke(pending, text);
            return true;
        }
        public AiChatMessage[] GetContext(string requestId, string key)
        {
            if (!IsCurrent(requestId)) { return Array.Empty<AiChatMessage>(); }
            if (current.ContextKey != key)
            {
                if (current.Context.Count > 0) { Append(Speaker.System, "Cambió la conexión o personalidad. Se reinició el contexto enviado."); }
                current.Context.Clear(); current.ContextKey = key;
            }
            return current.Context.ToArray();
        }
        public bool IsCurrent(string requestId) => Busy && pending == requestId;
        public void Complete(string requestId, string text, bool truncated = false, string spokenReply = null)
        {
            if (!IsCurrent(requestId)) { return; }
            if (string.IsNullOrWhiteSpace(text)) { Fail(requestId, "El proveedor devolvió una respuesta vacía."); return; }
            text = text.Length > 12000 ? text.Substring(0, 12000) : text;
            current.Context.Add(new AiChatMessage("user", pendingText));
            current.Context.Add(new AiChatMessage("assistant", text));
            int characters = 0;
            foreach (AiChatMessage message in current.Context) { characters += message.content.Length; }
            while (current.Context.Count > 20 || characters > 12000)
            {
                characters -= current.Context[0].content.Length + current.Context[1].content.Length;
                current.Context.RemoveRange(0, 2);
            }
            pending = pendingText = ""; ShowReply(text);
            // A missing channel is compatible with older services. An empty one means display only.
            string speech = spokenReply ?? text;
            if (!string.IsNullOrWhiteSpace(speech)) { Answered?.Invoke(speech); }
            if (truncated) { Append(Speaker.System, "Respuesta recortada por el límite de salida del proveedor."); }
        }
        public void Fail(string requestId, string error)
        {
            if (!IsCurrent(requestId)) { return; }
            pending = pendingText = "";
            Append(Speaker.System, error); ShowReply(error, false);
        }
        public void Cancel()
        {
            if (!Busy) { return; }
            string id = pending; pending = pendingText = "";
            Append(Speaker.System, "Solicitud detenida."); ShowReply("Solicitud detenida.", false);
            Cancelled?.Invoke(id);
        }
        public void NewConversation()
        {
            Cleared?.Invoke(); Cancel(); current.History.Clear(); current.Context.Clear(); current.ContextKey = "";
            DismissBubble(); Greet(); InputRevision++; HistoryRevision++; Revision++;
        }
        public void Greet()
        {
            if (BubbleVisible) { return; }
            ShowReply("¿Qué hacemos hoy?", false);
        }
        public void ShowReply(string text, bool addToHistory = true)
        {
            if (string.IsNullOrWhiteSpace(text)) { return; }
            Reply = text.Length > 12000 ? text.Substring(0, 12000) : text;
            const double charactersPerSecond = 12;
            const double readingBufferSeconds = 5;
            remaining = Math.Min(60, Math.Max(10, readingBufferSeconds + Reply.Length / charactersPerSecond));
            BubbleVisible = true;
            if (addToHistory) { Append(Speaker.Companion, Reply); }
            Revision++;
        }
        public bool TryShowAside(string text)
        {
            if (Busy || BubbleVisible || string.IsNullOrWhiteSpace(text)) { return false; }
            ShowReply(text, false);
            remaining = 6;
            return true;
        }
        public void Tick(double seconds, bool reading)
        {
            if (!Unloading && MemoryStatus.Length > 0 && (statusSeconds -= seconds) <= 0)
            { MemoryStatus = ""; Revision++; }
            if (!BubbleVisible || reading || Busy) { return; }
            remaining -= Math.Max(0, seconds);
            if (remaining <= 0) { DismissBubble(); }
        }
        public void DismissBubble() { if (BubbleVisible) { BubbleVisible = false; Revision++; } }
        public string CopyHistory()
        {
            var lines = new string[History.Count];
            for (int index = 0; index < lines.Length; index++) { lines[index] = History[index].Text; }
            return string.Join(Environment.NewLine + Environment.NewLine, lines);
        }

        public static string Preview(string text, Func<string, bool> fits)
        {
            const int maxLength = 180;
            if (text.Length <= maxLength && fits(text)) { return text; }
            int start = 0, end = Math.Min(maxLength, text.Length - 1);
            while (start < end)
            {
                int middle = (start + end + 1) / 2;
                if (fits(WithEllipsis(text, middle))) { start = middle; }
                else { end = middle - 1; }
            }
            return WithEllipsis(text, start);
        }

        private static string WithEllipsis(string text, int length)
        {
            if (length > 0 && char.IsHighSurrogate(text[length - 1])) { length--; }
            return text.Substring(0, length).TrimEnd() + "…";
        }

        private void Append(Speaker author, string text)
        {
            if (current.History.Count >= MaximumEntries) { current.History.RemoveAt(0); }
            current.History.Add(new Message(author, text)); HistoryRevision++; Revision++;
        }
    }
}
