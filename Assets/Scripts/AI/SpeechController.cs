using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace DesktopBoni.AI
{
    public sealed class SpeechController : IDisposable
    {
        private static readonly string[] Models = { "eleven_v4", "eleven_v4_turbo", "eleven_multilingual_v2", "eleven_v3", "eleven_flash_v2_5" };
        private static readonly string[] Names = { "Eleven v4", "v4 Turbo", "Multilingual v2", "Eleven v3", "Flash v2.5" };
        private const int Unlimited = -1;
        private static readonly int[] ReplyLimits = { 240, 500, 1000, Unlimited };
        private int replyIndex = 1, savedReplyLimit = 500;
        private string remaining = "";
        private static readonly int[] Limits = { 200, 500, 1000, 2000, Unlimited };
        private readonly AiServiceClient service;
        private readonly GameObject owner;
        private readonly Action refresh;
        private AudioSource source;
        public int Volume { get; private set; } = 100;
        public void SetVolume(int percent) => Volume = Mathf.Clamp(percent, 0, 100);
        private readonly float[] output = new float[1024];
        public float MouthOpening { get; private set; }

        // Sample the playing source, never the network queue or the microphone.
        public static float MeasureOpening(float[] samples, float previous, float seconds)
        {
            float energy = 0;
            for (int i = 0; i < samples.Length; i++) { energy += samples[i] * samples[i]; }
            float rms = Mathf.Sqrt(energy / samples.Length);
            float target = .72f * Mathf.Sqrt(Mathf.Clamp01((rms - .008f) / .16f));
            float value = Mathf.Lerp(previous, target, 1 - Mathf.Exp(-(target > previous ? 46f : 25f) * seconds));
            return value < .01f ? 0 : value;
        }
        private AudioListener listener;
        private SpeechBuffer buffer;
        private CancellationTokenSource cancellation;
        private string active;
        private int model, limit = 1, used;
        private bool disposed, enabled, draft, pendingStop;
        private float drainedAt;
        private long playback;
        private Action queued;
        public bool Stored { get; private set; }
        public bool Editing { get; private set; }
        public bool Busy { get; private set; }
        public bool Playing => active != null;
        public string VoiceId { get; private set; } = "";
        public string Status { get; private set; } = "Guardá tu clave y el Voice ID. Probar consume créditos.";
        public int Revision { get; private set; }
        public string Usage => Limits[limit] == Unlimited ? $"Hoy · {used} caracteres" : $"Hoy · {used} / {Limits[limit]} caracteres";
        public string Label(int id) => id switch
        {
            6 => Stored && !Editing ? "Cambiar" : "Guardar",
            7 => "Quitar clave",
            8 => Names[model] + "  ▾",
            9 => Limits[limit] == Unlimited ? "Sin límite" : $"Límite · {Limits[limit]} / día",
            10 => "Leer chat  ·  " + (draft ? "Sí" : "No"),
            16 => ReplyLimits[replyIndex] == Unlimited ? "Respuesta completa" : $"Por respuesta · {ReplyLimits[replyIndex]}",
            13 => Playing ? "Detener" : "Probar voz",
            _ => "Guardar ajustes"
        };

        public SpeechController(AiServiceClient service, GameObject owner, Action refresh)
        { this.service = service; this.owner = owner; this.refresh = refresh; }

        // Native window callbacks only queue work. Unity objects belong to the main thread.
        public void Open()
        {
            if (!Busy && queued == null && !disposed) { queued = () => _ = Configure("state", null, false); }
        }
        public void Request(int button, string voice, string key)
        {
            if (Busy || queued != null || disposed) { return; }
            queued = () =>
            {
                if (button == 13 && Playing) { Stop(); return; }
                if (Playing) { Stop(); }
                switch (button)
                {
                    case 6 when Stored && !Editing:
                        VoiceId = voice; Editing = true; Revision++; Status = "Pegá la nueva clave y pulsá Guardar."; break;
                    case 7: _ = Configure("remove", null, false); return;
                    case 8: model = (model + 1) % Models.Length; Status = "Guardá los cambios o probá este modelo."; break;
                    case 9:
                        limit = (limit + 1) % Limits.Length;
                        Status = Limits[limit] == Unlimited
                            ? "Al guardar, se quita el tope diario. Cada lectura sigue consumiendo créditos."
                            : "Guardá el nuevo límite.";
                        break;
                    case 16:
                        replyIndex = (replyIndex + 1) % ReplyLimits.Length;
                        Status = "Guardá la longitud de lectura. El límite diario se mantiene.";
                        break;
                    case 10: draft = !draft; Status = "Guardá los ajustes para aplicar el cambio."; break;
                    default:
                        _ = Configure("save", new AiServiceRequest { apiKey = key.Trim(), voiceId = voice.Trim(),
                            model = Models[model], enabled = draft, dailyLimit = Limits[limit], replyLimit = ReplyLimits[replyIndex] }, button == 13);
                        return;
                }
                refresh();
            };
        }

        private async Task Configure(string operation, AiServiceRequest request, bool preview)
        {
            Busy = true;
            try
            {
                var state = await service.CallAsync("/v1/speech/" + operation, request ?? new AiServiceRequest());
                if (disposed) { return; }
                model = Math.Max(0, Array.IndexOf(Models, state.model));
                limit = Math.Max(0, Array.IndexOf(Limits, state.dailyLimit));
                replyIndex = Array.IndexOf(ReplyLimits, state.replyLimit);
                if (replyIndex < 0) { replyIndex = 1; }
                savedReplyLimit = ReplyLimits[replyIndex];
                used = state.used;
                Stored = state.keyStored;
                Editing = false;
                enabled = draft = Stored && state.enabled;
                VoiceId = state.voiceId ?? "";
                Revision++;
                if (operation != "state") { Status = Stored ? "Voz guardada. Clave protegida en Windows." : "Clave eliminada. Lectura desactivada."; }
                else if (Stored && Status.StartsWith("Guardá tu clave")) { Status = "Clave protegida en Windows. Probar guarda los ajustes y consume créditos."; }
                if (preview && !pendingStop) { Start("", true); }
            }
            catch (Exception e) { Status = Error(e); }
            finally
            {
                if (request != null) { request.apiKey = ""; }
                Busy = false;
                pendingStop = false;
                if (!disposed) { refresh(); }
            }
        }

        public static string Excerpt(string text, int maximum = 500)
        {
            string line = System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\s+", " ").Trim();
            if (maximum == Unlimited || line.Length <= maximum) { return line; }
            int end = line.LastIndexOfAny(new[] { '.', '?', '!' }, maximum - 1);
            if (end >= maximum / 4) { return line.Substring(0, end + 1); }
            end = line.LastIndexOf(' ', maximum - 1);
            int cut = end > 0 ? end : maximum - 1;
            if (char.IsHighSurrogate(line[cut - 1])) { cut--; }
            return line.Substring(0, cut) + "…";
        }

        // Keep full replies lossless across bounded audio requests.
        public static string NextPart(ref string rest)
        {
            int cut = rest.Length;
            if (cut > 1000)
            {
                cut = rest.LastIndexOfAny(new[] { '.', '?', '!' }, 999) + 1;
                if (cut < 500) { cut = rest.LastIndexOf(' ', 999); }
                if (cut <= 0) { cut = char.IsHighSurrogate(rest[999]) ? 999 : 1000; }
            }
            string part = rest.Substring(0, cut).TrimEnd();
            rest = rest.Substring(cut).TrimStart();
            return part;
        }

        public void Speak(string text)
        {
            if (!enabled || Busy || disposed) { return; }
            Stop();
            remaining = Excerpt(text, savedReplyLimit);
            if (remaining.Length != 0) { Start(NextPart(ref remaining), false); }
        }

        private void Start(string text, bool preview)
        {
            active = Guid.NewGuid().ToString("N");
            buffer = new SpeechBuffer();
            cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(245));
            drainedAt = 0;
            playback = 0;
            Status = "Esperando audio de ElevenLabs…";
            _ = Play(new AiServiceRequest { requestId = active, text = text, preview = preview, remainingLength = remaining.Length }, buffer, cancellation.Token);
        }

        private async Task Play(AiServiceRequest request, SpeechBuffer audio, CancellationToken token)
        {
            try
            {
                await service.StreamSpeech(request, audio, token);
                if (active != request.requestId) { return; }
                used = audio.Used;
                Metrics(audio);
            }
            catch (Exception e)
            {
                if (active != request.requestId) { return; }
                Release();
                Status = Error(e);
                refresh();
            }
        }

        private static string Error(Exception e) => e is InvalidOperationException ? e.Message : "Voz no disponible. Revisá la conexión y el dispositivo de audio.";
        private void Metrics(SpeechBuffer audio)
        {
            string cost = audio.Cost.Length > 0 ? audio.Cost + " créditos" : "Coste no informado";
            Status = $"Primer audio {audio.First} ms · Inicio {playback} ms · Total {audio.Total} ms · {cost}";
            refresh();
        }

        public void Tick()
        {
            var action = queued;
            queued = null;
            action?.Invoke();
            if (buffer == null) { return; }
            if (buffer.Ready && playback == 0)
            {
                if (source == null)
                {
                    if (UnityEngine.Object.FindFirstObjectByType<AudioListener>() == null) { listener = owner.AddComponent<AudioListener>(); }
                    source = owner.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.loop = true;
                    source.spatialBlend = 0;
                }
                source.clip = AudioClip.Create("DesktopBoni speech", SpeechBuffer.Rate, 1, SpeechBuffer.Rate, true, buffer.Read);
                playback = Math.Max(1, buffer.Clock.ElapsedMilliseconds);
                source.volume = Volume * .01f;
                source.Play();
                if (buffer.Finished) { Metrics(buffer); }
            }
            if (source != null && source.isPlaying)
            {
                float gain = Volume * .01f;
                if (source.volume != gain) { source.volume = gain; }
                source.GetOutputData(output, 0);
                MouthOpening = MeasureOpening(output, MouthOpening, Time.unscaledDeltaTime);
            }
            else { MouthOpening = 0; }
            if (buffer.Drained && drainedAt == 0) { drainedAt = Time.realtimeSinceStartup + .25f; }
            if (drainedAt > 0 && Time.realtimeSinceStartup >= drainedAt)
            {
                string rest = remaining;
                Release();
                remaining = rest;
                if (remaining.Length > 0) { Start(NextPart(ref remaining), false); }
                refresh();
            }
            else if (buffer.Clock.ElapsedMilliseconds > 490000) { Stop(); }
        }

        public void Leave()
        {
            queued = null;
            pendingStop = Busy;
            if (Playing) { Stop(); }
        }

        public void Stop()
        {
            if (Busy) { pendingStop = true; }
            if (active == null) { return; }
            string id = active;
            bool generating = !buffer.Finished;
            Release();
            if (generating) { _ = Cancel(id); }
            Status = "Lectura detenida.";
            if (!disposed) { refresh(); }
        }

        private async Task Cancel(string id)
        {
            try { await service.CallAsync("/v1/speech/cancel", new AiServiceRequest { requestId = id }); }
            catch (Exception) { }
        }

        private void Release()
        {
            MouthOpening = 0;
            remaining = "";
            active = null;
            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = null;
            if (source != null)
            {
                source.Stop();
                if (source.clip != null) { UnityEngine.Object.Destroy(source.clip); source.clip = null; }
            }
            buffer = null;
        }

        public void Dispose()
        {
            disposed = true;
            queued = null;
            Release();
            if (source != null) { UnityEngine.Object.Destroy(source); }
            if (listener != null) { UnityEngine.Object.Destroy(listener); }
        }
    }
}
