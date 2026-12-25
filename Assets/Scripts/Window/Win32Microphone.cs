#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using DesktopBoni.Core;

namespace DesktopBoni.Window
{
    // One bounded buffer, owned by WinMM only between AddBuffer and Reset.
    internal sealed class Win32Microphone : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct Format
        {
            public ushort Encoding, Channels;
            public uint Rate, BytesPerSecond;
            public ushort Alignment, Bits, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public IntPtr Data;
            public uint Capacity, Recorded;
            public UIntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }

        private const int Capacity = WhisperDictation.BytesPerSecond * WhisperDictation.MaxSeconds;
        private static readonly int Size = Marshal.SizeOf<Header>();
        private IntPtr device, header, buffer;
        private bool prepared;
        public bool Recording => device != IntPtr.Zero;
        public bool Full => Recording && (Marshal.PtrToStructure<Header>(header).Flags & 1) != 0;

        public bool Start()
        {
            var format = new Format { Encoding = 1, Channels = 1, Rate = 16000, BytesPerSecond = 32000, Alignment = 2, Bits = 16 };
            if (waveInOpen(out device, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            { device = IntPtr.Zero; return false; }
            buffer = Marshal.AllocHGlobal(Capacity);
            header = Marshal.AllocHGlobal(Size);
            Marshal.StructureToPtr(new Header { Data = buffer, Capacity = Capacity }, header, false);
            prepared = waveInPrepareHeader(device, header, Size) == 0;
            if (prepared && waveInAddBuffer(device, header, Size) == 0 && waveInStart(device) == 0) { return true; }
            Dispose();
            return false;
        }

        public byte[] Finish()
        {
            try
            {
                if (waveInStop(device) != 0) { return Array.Empty<byte>(); }
                int count = (int)Math.Min(Capacity, Marshal.PtrToStructure<Header>(header).Recorded);
                var data = new byte[count];
                Marshal.Copy(buffer, data, 0, count);
                return data;
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            if (!Recording) { return; }
            waveInReset(device);
            if (prepared) { waveInUnprepareHeader(device, header, Size); }
            waveInClose(device);
            device = IntPtr.Zero;
            Marshal.FreeHGlobal(header);
            Marshal.FreeHGlobal(buffer);
        }

        [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr device, int id, ref Format format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr device);
        [DllImport("winmm.dll")] private static extern int waveInStop(IntPtr device);
        [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr device);
        [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr device);
    }
}
#endif
