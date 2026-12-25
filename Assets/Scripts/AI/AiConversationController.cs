using System;
using System.Threading.Tasks;
using DesktopBoni.Core;

namespace DesktopBoni.AI
{
    // Continuations return to Unity's synchronization context; native callbacks only raise events.
    public sealed class AiConversationController : IDisposable
    {
        private readonly Func<string, AiServiceRequest, Task<AiServiceResponse>> call;
        private readonly ChatSession session;
        private readonly Func<bool, Task<string>> capture;
        private bool disposed;
        public AiConversationController(AiServiceClient service, ChatSession session, Func<bool, Task<string>> capture)
            : this(service.CallAsync, session, capture) { }
        public AiConversationController(Func<string, AiServiceRequest, Task<AiServiceResponse>> call, ChatSession session, Func<bool, Task<string>> capture = null)
        {
            this.capture = capture; this.call = call; this.session = session;
            session.Submitted += Submit; session.Cancelled += Cancel;
            session.HistoryOpened += Inspect; session.UnloadRequested += Unload;
        }
        private int inspection;
        private void Inspect() { _ = InspectAsync(++inspection, session.CharacterId); }
        private async Task InspectAsync(int ticket, string identity)
        {
            try
            {
                var state = await call("/v1/state", new AiServiceRequest { characterId = identity });
                if (!disposed && ticket == inspection && identity == session.CharacterId)
                { session.SetLocalModel((state.provider == "lmstudio" || state.provider == "ollama") && !string.IsNullOrEmpty(state.model)); }
            }
            catch (Exception) { /* History remains usable offline. */ }
        }
        private void Unload() { _ = UnloadAsync(session.CharacterId); }
        private async Task UnloadAsync(string identity)
        {
            string message;
            try { message = (await call("/v1/unload", new AiServiceRequest { characterId = identity })).message; }
            catch (Exception) { message = "Revisá IA y personalidad"; }
            if (!disposed && identity == session.CharacterId) { session.FinishUnload(message ?? ""); }
        }
        private void Submit(string id, string text) { _ = Send(id, text, session.CharacterId); }
        private async Task Send(string id, string text, string identity)
        {
            try
            {
                bool vision = ScreenRequest.TryParse(text, out bool primary);
                var state = await call(vision ? "/v1/vision/check" : "/v1/state", new AiServiceRequest { characterId = identity });
                if (disposed || !session.IsCurrent(id)) { return; }
                var request = new AiServiceRequest
                {
                    characterId = identity, requestId = id, text = text, contextKey = state.contextKey,
                    messages = session.GetContext(id, state.contextKey)
                };
                if (vision)
                {
                    bool remote = state.provider == "deepseek" && state.model == "deepseek-flash" && state.deepSeekVision;
                    if ((!remote && state.provider != "lmstudio") || string.IsNullOrEmpty(state.model) || capture == null)
                    { throw new InvalidOperationException("Activá la visión de DeepSeek Flash o elegí un modelo local con visión."); }
                    session.ShowReply(remote ? "Enviando captura a DeepSeek…" : primary ? "Mirando la pantalla principal…" : "Mirando tu pantalla…", false);
                    request.screenshot = await capture(primary);
                    if (disposed || !session.IsCurrent(id)) { return; }
                    if (string.IsNullOrEmpty(request.screenshot))
                    { throw new InvalidOperationException("No pude capturar la pantalla."); }
                }
                AiServiceResponse response;
                try { response = await call(vision ? "/v1/vision" : "/v1/chat", request); }
                finally { request.screenshot = ""; }
                if (!disposed && response.requestId == id)
                { session.Complete(id, response.reply, response.truncated, response.spokenReply); }
                else if (!disposed) { session.Fail(id, "Respuesta de otra solicitud descartada."); }
            }
            catch (Exception error)
            {
                if (!disposed) { session.Fail(id, error is InvalidOperationException ? error.Message : "No se pudo completar el mensaje."); }
                await Stop(id);
            }
        }
        private void Cancel(string id) { _ = Stop(id); }
        private async Task Stop(string id)
        {
            try { await call("/v1/chat/cancel", new AiServiceRequest { requestId = id }); }
            catch (Exception) { /* A stopped service cannot deliver a late reply to the session. */ }
        }
        public void Dispose()
        {
            session.Cancel(); disposed = true;
            session.Submitted -= Submit; session.Cancelled -= Cancel;
            session.HistoryOpened -= Inspect; session.UnloadRequested -= Unload;
        }
    }
}
