using System;

namespace DesktopBoni.AI
{
    public sealed class AiSettingsState
    {
        public SpeechController Speech { get; internal set; }
        public AutoVisionSettings AutoVision { get; } = new AutoVisionSettings();
        public const string DefaultPrompt = "Sos una compañía de escritorio. Respondés en español de forma natural, amable y breve. No afirmás ver la pantalla ni realizar acciones que no tenés disponibles.";
        public string Provider { get; internal set; } = "deepseek";
        public string Model { get; internal set; } = "";
        public string CharacterId { get; internal set; } = "";
        public string DraftPrompt { get; set; } = DefaultPrompt;
        public bool Busy { get; internal set; }
        public bool KeyStored { get; internal set; }
        private bool editingKey;
        internal static readonly string[] Providers = { "deepseek", "gemini", "lmstudio", "ollama" };
        internal static readonly string[] Names = { "DeepSeek", "Gemini", "LM Studio", "Ollama" };
        public int ProviderIndex => Array.IndexOf(Providers, Provider);
        public bool Flash => Provider == "deepseek" && Model == "deepseek-flash";
        public bool DeepSeekVision { get; private set; }
        public string VisionLabel => DeepSeekVision ? "Enviar capturas a DeepSeek · Sí" : "Enviar capturas a DeepSeek · No";
        public void ToggleVision()
        {
            if (!Flash || Busy) { return; }
            DeepSeekVision = !DeepSeekVision;
            Status = DeepSeekVision ? "Permiso de visión. El envío automático requiere otro permiso en Visión. Guardá los ajustes."
                : "Guardá los ajustes para desactivar la visión remota.";
        }
        public bool Local => Provider == "lmstudio" || Provider == "ollama";
        public bool KeyEditable => !Local && (!KeyStored || editingKey);
        public void BeginKeyReplacement()
        { if (KeyStored && !Busy) { editingKey = true; KeyRevision++; } }
        public string Status { get; internal set; } = "Abrí IA para configurar la conexión del chat.";
        public AiModel[] Models { get; internal set; } = Array.Empty<AiModel>();
        public int ProfileRevision { get; internal set; }
        public int ConnectionRevision { get; internal set; }
        public int KeyRevision { get; internal set; }
        public Action<AiSettingsRequest> Enqueue { get; set; }
        public string Endpoint => Provider == "lmstudio" ? "http://127.0.0.1:1234" :
            Provider == "ollama" ? "http://127.0.0.1:11434" :
            Provider == "gemini" ? "https://generativelanguage.googleapis.com" : "https://api.deepseek.com";
        public string LocalHint => Provider == "lmstudio" ? "Iniciá LM Studio y pulsá Verificar." :
            "Abrí Ollama y pulsá Verificar.";
        public void ApplyConnection(AiServiceResponse result, AiSettingsRequest.Operation operation)
        {
            if (Array.IndexOf(Providers, result.provider) < 0) { throw new InvalidOperationException("El servicio devolvió un proveedor no admitido."); }
            bool changedProvider = Provider != result.provider;
            bool wasEditable = KeyEditable;
            if (changedProvider || operation == AiSettingsRequest.Operation.SaveKey || operation == AiSettingsRequest.Operation.DeleteKey)
            { Models = Array.Empty<AiModel>(); }
            if (changedProvider || operation == AiSettingsRequest.Operation.Open || operation == AiSettingsRequest.Operation.Provider || operation == AiSettingsRequest.Operation.Save)
            { Model = result.model ?? ""; DeepSeekVision = result.deepSeekVision; }
            Provider = result.provider; KeyStored = !Local && result.keyStored;
            if (changedProvider || operation == AiSettingsRequest.Operation.Open || operation == AiSettingsRequest.Operation.Provider
                || operation == AiSettingsRequest.Operation.SaveKey || operation == AiSettingsRequest.Operation.DeleteKey) { editingKey = false; }
            if (wasEditable != KeyEditable || changedProvider || operation == AiSettingsRequest.Operation.Open
                || operation == AiSettingsRequest.Operation.SaveKey || operation == AiSettingsRequest.Operation.DeleteKey) { KeyRevision++; }
            if (operation == AiSettingsRequest.Operation.RefreshModels) { Models = result.models ?? Array.Empty<AiModel>(); }
            ConnectionRevision++;
        }
        public void Request(AiSettingsRequest.Operation operation, string value = "", string prompt = "") => Enqueue?.Invoke(new AiSettingsRequest(operation, value, prompt));
    }
}
