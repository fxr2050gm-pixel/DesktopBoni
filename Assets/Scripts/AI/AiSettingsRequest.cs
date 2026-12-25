namespace DesktopBoni.AI
{
    public readonly struct AiSettingsRequest
    {
        public enum Operation { Open, Provider, RefreshModels, SaveKey, DeleteKey, Save, SelectModel, RestorePrompt, EditKey, Unload, ToggleVision }
        public readonly Operation Kind;
        public readonly string Value, Prompt;
        public AiSettingsRequest(Operation kind, string value = "", string prompt = "") { Kind = kind; Value = value; Prompt = prompt; }
    }
}
