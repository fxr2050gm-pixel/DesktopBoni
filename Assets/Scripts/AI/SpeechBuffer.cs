using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace DesktopBoni.AI
{
    // One network writer and one Unity DSP reader. Only queued chunks occupy memory.
    public sealed class SpeechBuffer
    {
        public const int Rate = 24000;
        private readonly ConcurrentQueue<float[]> chunks = new ConcurrentQueue<float[]>();
        private float[] current;
        private int offset;
        private int received;
        public volatile bool Drained;
        public volatile bool Finished;
        public string Cost = "";
        public int Used;
        public readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        public long First, Total;
        public bool Ready => Volatile.Read(ref received) >= Rate / 8 || Finished;

        public void Receive(Stream stream, CancellationToken token)
        {
            var bytes = new byte[8192];
            int carry = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int read = stream.Read(bytes, carry, bytes.Length - carry);
                if (read == 0) { break; }
                if (received == 0) { First = Clock.ElapsedMilliseconds; }
                int count = (read + carry) / 2;
                carry = (read + carry) % 2;
                if (received + count > Rate * 240) { throw new InvalidDataException(); }
                if (count == 0) { continue; }
                var samples = new float[count];
                for (int i = 0; i < count; i++)
                { samples[i] = (short)(bytes[i * 2] | bytes[i * 2 + 1] << 8) / 32768f; }
                if (carry != 0) { bytes[0] = bytes[count * 2]; }
                chunks.Enqueue(samples);
                Interlocked.Add(ref received, count);
            }
            if (carry != 0 || received == 0) { throw new InvalidDataException(); }
            Total = Clock.ElapsedMilliseconds;
            Finished = true;
        }

        public void Read(float[] output)
        {
            int written = 0;
            while (written < output.Length)
            {
                if (current == null && !chunks.TryDequeue(out current))
                {
                    Array.Clear(output, written, output.Length - written);
                    if (Finished && chunks.IsEmpty) { Drained = true; }
                    break;
                }
                int n = Math.Min(current.Length - offset, output.Length - written);
                Array.Copy(current, offset, output, written, n);
                written += n;
                offset += n;
                if (offset == current.Length) { current = null; offset = 0; }
            }
        }
    }
}
