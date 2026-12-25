using System;

namespace DesktopBoni.AI
{
    [Serializable]
    public sealed class AiChatMessage
    {
        public string role;
        public string content;
        public AiChatMessage(string role, string content) { this.role = role; this.content = content; }
    }
}
