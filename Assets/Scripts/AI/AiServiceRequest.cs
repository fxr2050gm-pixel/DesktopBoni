using System;

namespace DesktopBoni.AI
{
    [Serializable]
    public sealed class AiServiceRequest
    {
        public bool enabled, preview;
        public int dailyLimit, replyLimit, remainingLength;
        public string voiceId = "";
        public bool spontaneous;
        public bool deepSeekVision;
        public int version = 1;
        public string provider = "";
        public string characterId = "";
        public string model = "";
        public string prompt = "";
        public string apiKey = "";
        public string requestId = "";
        public string text = "";
        public string screenshot = "";
        public string contextKey = "";
        public AiChatMessage[] messages = Array.Empty<AiChatMessage>();
    }
}
