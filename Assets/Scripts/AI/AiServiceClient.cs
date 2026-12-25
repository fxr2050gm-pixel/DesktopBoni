using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using UnityEngine;

namespace DesktopBoni.AI
{
    // Starts lazily on the first visit to AI settings. Never logs bodies, keys or tokens.
    public sealed class AiServiceClient : IDisposable
    {
        private readonly string script, dataRoot;
        private Process process;
        private HttpClient client;
        private bool disposed;
        private readonly SemaphoreSlim startup = new SemaphoreSlim(1, 1);
        public AiServiceClient(string script, string dataRoot) { this.script = script; this.dataRoot = dataRoot; }

        private async Task EnsureStarted()
        {
            if (disposed) { throw new InvalidOperationException("El servicio de IA está cerrado."); }
            await startup.WaitAsync();
            try
            {
                if (disposed) { throw new InvalidOperationException("El servicio de IA está cerrado."); }
                if (client == null || process == null || process.HasExited) { await StartAsync(); }
            }
            finally { startup.Release(); }
        }

        public async Task<AiServiceResponse> CallAsync(string route, AiServiceRequest request)
        {
            await EnsureStarted();
            string body = JsonUtility.ToJson(request);
            try
            {
                using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage response = await client.PostAsync(route, content))
                {
                    if (response.Content.Headers.ContentLength > 262144) { throw new InvalidDataException(); }
                    string text = await response.Content.ReadAsStringAsync();
                    if (text.Length > 262144) { throw new InvalidDataException(); }
                    AiServiceResponse result = JsonUtility.FromJson<AiServiceResponse>(text);
                    if (result == null || result.version != 1) { throw new InvalidDataException(); }
                    if (!result.ok) { throw new InvalidOperationException(string.IsNullOrEmpty(result.error) ? "La operación de IA no se completó." : result.error); }
                    if (!response.IsSuccessStatusCode) { throw new InvalidDataException(); }
                    return result;
                }
            }
            catch (HttpRequestException) { throw new InvalidOperationException("El servicio local de IA no responde. Volvé a abrir esta sección."); }
            catch (TaskCanceledException) { throw new InvalidOperationException("La conexión tardó demasiado. Volvé a intentar."); }
            catch (InvalidDataException) { throw new InvalidOperationException("Respuesta inválida del servicio local de IA."); }
            finally { request.apiKey = ""; }
        }

        public async Task StreamSpeech(AiServiceRequest request, SpeechBuffer buffer, CancellationToken token)
        {
            await EnsureStarted();
            using (var message = new HttpRequestMessage(HttpMethod.Post, "/v1/speech/play"))
            {
                message.Content = new StringContent(JsonUtility.ToJson(request), Encoding.UTF8, "application/json");
                using (var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        string error = await response.Content.ReadAsStringAsync();
                        throw new InvalidOperationException(JsonUtility.FromJson<AiServiceResponse>(error)?.error ?? "Falló la voz.");
                    }
                    if (response.Content.Headers.ContentType?.MediaType != "audio/pcm") { throw new InvalidDataException(); }
                    if (response.Headers.TryGetValues("X-Character-Cost", out var costs)) { buffer.Cost = string.Join("", costs); }
                    if (response.Headers.TryGetValues("X-Used", out var used)) { int.TryParse(string.Join("", used), out buffer.Used); }
                    using (var stream = await response.Content.ReadAsStreamAsync())
                    using (token.Register(stream.Dispose))
                    {
                        await Task.Run(() => buffer.Receive(stream, token), token);
                    }
                }
            }
        }

        private async Task StartAsync()
        {
            Stop();
            if (!File.Exists(script)) { throw new InvalidOperationException("Falta AIService/boni_ai_service.py junto al ejecutable."); }
            if (script.IndexOf('"') >= 0) { throw new InvalidOperationException("Ruta del servicio inválida."); }
            byte[] secret = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) { rng.GetBytes(secret); }
            string token = Convert.ToBase64String(secret);
            Array.Clear(secret, 0, secret.Length);
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates = { Path.Combine(user, "miniconda3", "python.exe"), Path.Combine(user, "anaconda3", "python.exe"), "python.exe", "py.exe" };
            foreach (string executable in candidates)
            {
                if (disposed) { throw new InvalidOperationException("El servicio de IA está cerrado."); }
                if (Path.IsPathRooted(executable) && !File.Exists(executable)) { continue; }
                Process candidate = null;
                try
                {
                    candidate = new Process { StartInfo = new ProcessStartInfo
                    {
                        FileName = executable, Arguments = (executable == "py.exe" ? "-3 " : "") + "-I -u \"" + script + "\"",
                        WorkingDirectory = Path.GetDirectoryName(script), UseShellExecute = false, CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardInput = true, RedirectStandardOutput = true,
                        RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                    } };
                    candidate.Start();
                    process = candidate;
                    candidate.BeginErrorReadLine();
                    string bootstrap = "{\"token\":\"" + token + "\",\"dataRoot\":\"" + Escape(dataRoot) + "\"}";
                    await candidate.StandardInput.WriteLineAsync(bootstrap);
                    await candidate.StandardInput.FlushAsync();
                    Task<string> ready = candidate.StandardOutput.ReadLineAsync();
                    if (await Task.WhenAny(ready, Task.Delay(10000)) != ready) { throw new TimeoutException(); }
                    string line = await ready;
                    AiServiceResponse hello = string.IsNullOrEmpty(line) || line.Length > 2048 ? null : JsonUtility.FromJson<AiServiceResponse>(line);
                    if (hello == null || hello.version != 1 || hello.port < 1 || hello.port > 65535 || disposed) { throw new InvalidDataException(); }
                    client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
                    { BaseAddress = new Uri("http://127.0.0.1:" + hello.port), Timeout = TimeSpan.FromSeconds(80), MaxResponseContentBufferSize = 262144 };
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    return;
                }
                catch (Exception) { StopCandidate(candidate); if (process == candidate) { process = null; } }
            }
            throw new InvalidOperationException("No se pudo iniciar IA. Se necesita Python 3.9 o posterior con acceso al almacén de credenciales de Windows.");
        }
        private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        private static void StopCandidate(Process candidate)
        {
            if (candidate == null) { return; }
            try { candidate.StandardInput.Close(); if (!candidate.HasExited) { candidate.Kill(); } }
            catch (Exception) { }
            candidate.Dispose();
        }
        private void Stop() { client?.Dispose(); client = null; StopCandidate(process); process = null; }
        public void Dispose()
        {
            disposed = true;
            client?.Dispose();
            client = null;
            // EOF lets the service cancel generation and unload local models outside Unity.
            var current = process;
            process = null;
            if (current == null) { return; }
            try { current.StandardInput.Close(); }
            catch (Exception) { StopCandidate(current); return; }
            current.Dispose();
        }
    }
}
