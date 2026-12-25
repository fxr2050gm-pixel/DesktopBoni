using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopBoni.Core
{
    public static class WhisperDictation
    {
        public const int BytesPerSecond = 32000;
        public const int MaxSeconds = 30;

        public static string Append(string draft, string transcript)
        {
            string text = transcript.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (text.Length == 0) { return draft; }
            return draft + (draft.Length > 0 && !char.IsWhiteSpace(draft[draft.Length - 1]) ? " " : "") + text;
        }

        public static bool Available(string folder) =>
            File.Exists(Path.Combine(folder, "whisper-cli.exe")) && File.Exists(Path.Combine(folder, "ggml-base.bin"));

        public static async Task<string> Recognize(string folder, byte[] pcm, CancellationToken cancel)
        {
            if (pcm.Length < BytesPerSecond / 3 || pcm.Length > MaxSeconds * BytesPerSecond) { return ""; }
            int voiced = 0;
            for (int i = 0; i + 1 < pcm.Length; i += 2)
            {
                if (Math.Abs((int)BitConverter.ToInt16(pcm, i)) > 160 && ++voiced >= 160) { break; }
            }
            if (voiced < 160) { return ""; }
            cancel.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo
            {
                FileName = Path.Combine(folder, "whisper-cli.exe"), WorkingDirectory = folder,
                Arguments = "-m ggml-base.bin -ng -l es -t 2 -nt -np -bs 1 -bo 1 -otxt -of - -f -",
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            };
            using (var process = Process.Start(info))
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            using (timeout.Token.Register(() =>
            {
                try { if (!process.HasExited) { process.Kill(); } }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }))
            {
                timeout.CancelAfter(30000);
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                using (var writer = new BinaryWriter(process.StandardInput.BaseStream))
                {
                    writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                    writer.Write(36 + pcm.Length);
                    writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                    writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                    writer.Write(BytesPerSecond / 2); writer.Write(BytesPerSecond);
                    writer.Write((short)2); writer.Write((short)16);
                    writer.Write(Encoding.ASCII.GetBytes("data"));
                    writer.Write(pcm.Length); writer.Write(pcm);
                }
                await Task.WhenAll(output, errors).ConfigureAwait(false);
                process.WaitForExit();
                timeout.Token.ThrowIfCancellationRequested();
                if (process.ExitCode != 0) { throw new IOException("Whisper failed."); }
                return output.Result.Trim();
            }
        }
    }
}
