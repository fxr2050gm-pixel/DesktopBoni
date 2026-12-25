using System;

namespace DesktopBoni.AI
{
    [Serializable]
    public sealed class AiServiceResponse
    {
        public bool enabled;
        public string voiceId = "";
        public int dailyLimit, replyLimit, used;
        public bool deepSeekVision;
        public int version;
        public int port;
        public bool ok;
        public string provider = "";
        public string characterId = "";
        public string model = "";
        public string prompt = "";
        public bool keyStored;
        public string error = "";
        public string message = "";
        public string requestId = "";
        public string reply = "";
        public string spokenReply;
        public string contextKey = "";
        public bool truncated;
        public AiModel[] models = Array.Empty<AiModel>();
    }
}
