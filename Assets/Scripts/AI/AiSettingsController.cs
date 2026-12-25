using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DesktopBoni.AI
{
    public sealed class AiSettingsController : IDisposable
    {
        private readonly AiServiceClient service;
        private readonly Queue<AiSettingsRequest> requests = new Queue<AiSettingsRequest>();
        private bool visited, pendingLoad, disposed;
        private int generation;
        public AiSettingsState State { get; } = new AiSettingsState();
        public AiServiceClient Service => service;
        public event Action Changed;
        public AiSettingsController(string script, string root)
        {
            State.AutoVision.Load(root);
            service = new AiServiceClient(script, root);
            State.Enqueue = request => { if (!disposed && requests.Count < 8) { requests.Enqueue(request); } };
        }
        public void Bind(string characterId)
        {
            generation++; requests.Clear();
            State.CharacterId = characterId ?? "";
            State.DraftPrompt = AiSettingsState.DefaultPrompt;
            State.ProfileRevision++; State.KeyRevision++;
            State.Status = "Personalidad de este personaje. Guardá los ajustes antes de conversar.";
            pendingLoad = visited;
            Changed?.Invoke();
        }
        public void Tick()
        {
            if (disposed || State.Busy) { return; }
            if (pendingLoad && State.CharacterId.Length == 64)
            { pendingLoad = false; _ = Run(new AiSettingsRequest(AiSettingsRequest.Operation.Open), true); return; }
            if (requests.Count == 0) { return; }
            AiSettingsRequest request = requests.Dequeue();
            if (request.Kind == AiSettingsRequest.Operation.ToggleVision)
            { State.ToggleVision(); Changed?.Invoke(); return; }
            if (request.Kind == AiSettingsRequest.Operation.EditKey)
            {
                State.BeginKeyReplacement();
                State.Status = "Ingresá la nueva clave y pulsá Guardar. La anterior se conserva hasta reemplazarla.";
                Changed?.Invoke(); return;
            }
            if (request.Kind == AiSettingsRequest.Operation.SelectModel)
            {
                foreach (AiModel model in State.Models) { if (model.id == request.Value) { State.Model = model.id; State.ConnectionRevision++; } }
                Changed?.Invoke(); return;
            }
            if (request.Kind == AiSettingsRequest.Operation.RestorePrompt)
            { State.DraftPrompt = AiSettingsState.DefaultPrompt; State.ProfileRevision++; Changed?.Invoke(); return; }
            if (request.Kind == AiSettingsRequest.Operation.Provider)
            {
                if (Array.IndexOf(AiSettingsState.Providers, request.Value) < 0) { return; }
                State.Provider = request.Value; State.Models = Array.Empty<AiModel>(); State.Model = "";
                State.KeyStored = false; State.KeyRevision++; State.ConnectionRevision++;
            }
            visited = true;
            _ = Run(request, request.Kind == AiSettingsRequest.Operation.Open);
        }
        private async Task Run(AiSettingsRequest operation, bool loadProfile)
        {
            if (State.CharacterId.Length != 64) { State.Status = "Esperá a que cargue el personaje."; Changed?.Invoke(); return; }
            int context = generation;
            State.Busy = true; State.Status = "Procesando configuración de IA…"; Changed?.Invoke();
            var request = new AiServiceRequest { provider = operation.Kind == AiSettingsRequest.Operation.Open ? "" : State.Provider,
                characterId = State.CharacterId, model = State.Model, deepSeekVision = State.Flash && State.DeepSeekVision,
                prompt = operation.Prompt, apiKey = operation.Kind == AiSettingsRequest.Operation.SaveKey ? operation.Value : "" };
            try
            {
                string route = "/v1/state";
                switch (operation.Kind)
                {
                    case AiSettingsRequest.Operation.Unload: route = "/v1/unload"; break;
                    case AiSettingsRequest.Operation.RefreshModels: route = "/v1/models"; break;
                    case AiSettingsRequest.Operation.SaveKey: route = "/v1/credentials/save"; break;
                    case AiSettingsRequest.Operation.DeleteKey: route = "/v1/credentials/delete"; break;
                    case AiSettingsRequest.Operation.Save: route = "/v1/settings/save"; break;
                }
                AiServiceResponse result = await service.CallAsync(route, request);
                if (disposed || context != generation) { return; }
                if (operation.Kind == AiSettingsRequest.Operation.Unload) { State.Status = result.message; return; }
                State.ApplyConnection(result, operation.Kind);
                if (loadProfile || operation.Kind == AiSettingsRequest.Operation.Save)
                { State.DraftPrompt = result.prompt; State.ProfileRevision++; }
                State.Status = operation.Kind == AiSettingsRequest.Operation.RefreshModels ? result.message
                    : operation.Kind == AiSettingsRequest.Operation.SaveKey ? "Clave protegida en Windows. Usá Verificar para consultar modelos."
                    : operation.Kind == AiSettingsRequest.Operation.DeleteKey ? "Clave eliminada de Windows."
                    : operation.Kind == AiSettingsRequest.Operation.Save ? "Conexión y personalidad guardadas. Ya podés abrir Chat."
                    : State.Local ? "Verificá los modelos locales y guardá la selección antes de conversar."
                    : "Ajustes cargados. Verificar consulta modelos sin generar texto.";
            }
            catch (Exception error)
            { if (!disposed && context == generation) { State.Status = error is InvalidOperationException ? error.Message : "No se pudo completar la configuración de IA."; } }
            finally
            {
                request.apiKey = "";
                State.Busy = false;
                if (!disposed) { Changed?.Invoke(); }
            }
        }
        public void Dispose() { disposed = true; generation++; requests.Clear(); State.Enqueue = null; service.Dispose(); }
    }
}
