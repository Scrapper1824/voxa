using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Voxa
{
    /// <summary>
    /// waveIn recorder: 16 kHz mono 16-bit, four 100 ms buffers, CALLBACK_EVENT and a dedicated
    /// thread. Keeps the PCM in memory. One recording at a time; Start/Stop from one thread.
    /// </summary>
    public sealed class Recorder : IDisposable
    {
        public const int Rate = 16000, BufferSamples = 1600, Buffers = 4;
        const uint WAVE_MAPPER = unchecked((uint)-1), CALLBACK_EVENT = 0x50000, WHDR_DONE = 1;

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WAVEINCAPS { public ushort wMid, wPid; public uint vDriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname; public uint dwFormats; public ushort wChannels, wReserved1; }

        [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCaps(UIntPtr id, ref WAVEINCAPS caps, uint size);
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, uint id, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, uint flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInStop(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

        static readonly uint HdrSize = (uint)Marshal.SizeOf(typeof(WAVEHDR));
        static readonly int FlagsOff = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwFlags");
        static readonly int RecordedOff = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwBytesRecorded");

        IntPtr handle;
        readonly IntPtr[] hdrs = new IntPtr[Buffers], datas = new IntPtr[Buffers];
        AutoResetEvent signal;
        Thread thread;
        volatile bool stopping;
        List<short> pcm;
        volatile float level;
        int next;

        /// <summary>0..1, from the last buffer's peak, mapped like the OVERLAY_PS meter.</summary>
        public float Level => level;
        public bool Recording => thread != null;

        /// <summary>waveIn device names (Windows truncates them at 31 characters), in device order.</summary>
        public static IList<string> Devices()
        {
            var r = new List<string>();
            uint n = waveInGetNumDevs();
            for (uint i = 0; i < n; i++)
            {
                var c = new WAVEINCAPS();
                if (waveInGetDevCaps((UIntPtr)i, ref c, (uint)Marshal.SizeOf(typeof(WAVEINCAPS))) == 0) r.Add(c.szPname ?? "");
            }
            return r;
        }

        /// <summary>The device id for a saved name: exact, else prefix either way, else WAVE_MAPPER (null name: no warning).</summary>
        internal static uint Pick(IList<string> devs, string mic, out bool missing)
        {
            missing = false;
            if (string.IsNullOrEmpty(mic) || mic == "default") return WAVE_MAPPER;
            for (int i = 0; i < devs.Count; i++) if (devs[i] == mic) return (uint)i;
            for (int i = 0; i < devs.Count; i++)
                if (devs[i].Length > 0 && (devs[i].StartsWith(mic, StringComparison.OrdinalIgnoreCase) || mic.StartsWith(devs[i], StringComparison.OrdinalIgnoreCase)))
                    return (uint)i;
            missing = true;
            return WAVE_MAPPER;
        }

        /// <summary>Peak of a buffer (0..32768) to the overlay's 0..1 level: (sqrt(p) - 0.12) / 0.6, clamped.</summary>
        public static float LevelOf(int peak)
        {
            double p = peak / 32768.0;
            var v = (float)((Math.Sqrt(p) - 0.12) / 0.6);
            return Math.Max(0f, Math.Min(1f, v));
        }

        public void Start(string micName)
        {
            if (thread != null) throw new InvalidOperationException("already recording");
            var fmt = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = Rate, nAvgBytesPerSec = Rate * 2, nBlockAlign = 2, wBitsPerSample = 16, cbSize = 0 };
            signal = new AutoResetEvent(false);
            var id = Pick(Devices(), micName, out bool missing);
            if (missing) Log.Write("selected microphone not found, using default");
            int rc = waveInOpen(out handle, id, ref fmt, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            if (rc != 0 && id != WAVE_MAPPER)
            {
                Log.Write("selected microphone not found, using default (open failed, code " + rc + ")");
                rc = waveInOpen(out handle, WAVE_MAPPER, ref fmt, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            }
            if (rc != 0) { signal.Dispose(); signal = null; handle = IntPtr.Zero; throw new VoxaException("no microphone (waveIn error " + rc + ")"); }

            pcm = new List<short>(Rate * 10);
            level = 0f; next = 0; stopping = false;
            try
            {
                for (int i = 0; i < Buffers; i++)
                {
                    datas[i] = Marshal.AllocHGlobal(BufferSamples * 2);
                    var h = new WAVEHDR { lpData = datas[i], dwBufferLength = BufferSamples * 2 };
                    hdrs[i] = Marshal.AllocHGlobal((int)HdrSize);
                    Marshal.StructureToPtr(h, hdrs[i], false);
                    Check(waveInPrepareHeader(handle, hdrs[i], HdrSize), "prepare");
                    Check(waveInAddBuffer(handle, hdrs[i], HdrSize), "add buffer");
                }
                Check(waveInStart(handle), "start");
            }
            catch { Cleanup(); throw; }
            thread = new Thread(Loop) { IsBackground = true, Name = "recorder", Priority = ThreadPriority.AboveNormal };
            thread.Start();
        }

        static void Check(int rc, string what) { if (rc != 0) throw new VoxaException("microphone " + what + " failed (waveIn error " + rc + ")"); }

        void Loop()
        {
            while (!stopping)
            {
                signal.WaitOne(200);
                Drain(requeue: true);
            }
        }

        /// <summary>Copies every finished buffer, in order. Runs on the recorder thread, or after it has exited.</summary>
        void Drain(bool requeue)
        {
            for (int k = 0; k < Buffers; k++)
            {
                var hp = hdrs[next];
                if (hp == IntPtr.Zero || ((uint)Marshal.ReadInt32(hp, FlagsOff) & WHDR_DONE) == 0) return;
                int bytes = Marshal.ReadInt32(hp, RecordedOff);
                int n = Math.Min(bytes, BufferSamples * 2) / 2, peak = 0;
                var tmp = new short[n];
                Marshal.Copy(datas[next], tmp, 0, n);
                for (int i = 0; i < n; i++) { int a = tmp[i] < 0 ? -tmp[i] : tmp[i]; if (a > peak) peak = a; }
                lock (pcm) pcm.AddRange(tmp);
                if (n > 0) level = LevelOf(peak);
                if (requeue && !stopping)
                {
                    Marshal.WriteInt32(hp, FlagsOff, Marshal.ReadInt32(hp, FlagsOff) & ~(int)WHDR_DONE);
                    if (waveInAddBuffer(handle, hp, HdrSize) != 0) { stopping = true; Log.Write("microphone stopped delivering audio"); }
                }
                next = (next + 1) % Buffers;
            }
        }

        /// <summary>Stops and returns everything recorded (16 kHz mono).</summary>
        public short[] Stop()
        {
            if (thread == null) return new short[0];
            stopping = true;
            signal.Set();
            thread.Join();
            thread = null;
            waveInStop(handle);   // the partly filled buffer is returned as done
            waveInReset(handle);  // and every other pending one
            Drain(requeue: false);
            short[] r;
            lock (pcm) r = pcm.ToArray();
            pcm = null; // don't keep the last take in memory while idle
            Cleanup();
            level = 0f;
            return r;
        }

        void Cleanup()
        {
            if (handle != IntPtr.Zero)
            {
                waveInReset(handle);
                for (int i = 0; i < Buffers; i++) if (hdrs[i] != IntPtr.Zero) waveInUnprepareHeader(handle, hdrs[i], HdrSize);
                waveInClose(handle);
                handle = IntPtr.Zero;
            }
            for (int i = 0; i < Buffers; i++)
            {
                if (hdrs[i] != IntPtr.Zero) { Marshal.FreeHGlobal(hdrs[i]); hdrs[i] = IntPtr.Zero; }
                if (datas[i] != IntPtr.Zero) { Marshal.FreeHGlobal(datas[i]); datas[i] = IntPtr.Zero; }
            }
            signal?.Dispose(); signal = null;
        }

        public void Dispose() { try { Stop(); } catch { } }
    }
}
