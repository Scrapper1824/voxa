using System;

namespace Voxa
{
    /// <summary>Silence gate from index.html (d029695): wavPcm, frameRms, speechStats, pcmWav. 16 kHz mono 16-bit.</summary>
    public static class SpeechGate
    {
        public const int Frame = 480, PeakMin = 600, VoicedMin = 400, VoicedFrames = 8, Pad = 4800;

        public sealed class Stats
        {
            /// <summary>Loudest frame RMS.</summary>
            public double Max;
            /// <summary>Frames with RMS ≥ VoicedMin.</summary>
            public int Voiced;
            /// <summary>Start sample of the first voiced frame, or -1.</summary>
            public int First = -1;
            /// <summary>End sample (exclusive) of the last voiced frame, or -1.</summary>
            public int Last = -1;
            public bool Speech;
        }

        static double FrameRms(short[] pcm, int s)
        {
            long sum = 0;
            for (int j = s; j < s + Frame; j++) sum += (long)pcm[j] * pcm[j];
            return Math.Sqrt((double)sum / Frame);
        }

        public static Stats Analyze(short[] pcm)
        {
            var st = new Stats();
            for (int i = 0; i + Frame <= pcm.Length; i += Frame)
            {
                double r = FrameRms(pcm, i);
                if (r > st.Max) st.Max = r;
                if (r >= VoicedMin) { st.Voiced++; if (st.First < 0) st.First = i; st.Last = i + Frame; }
            }
            st.Speech = st.Max >= PeakMin && st.Voiced >= VoicedFrames;
            return st;
        }

        /// <summary>The voiced span plus Pad samples each side, as transcribe() sends. No voiced frame: pcm unchanged.</summary>
        public static short[] Trim(short[] pcm, Stats s)
        {
            if (s.First < 0) return pcm;
            int from = Math.Max(0, s.First - Pad), to = Math.Min(pcm.Length, s.Last + Pad);
            var o = new short[to - from];
            Array.Copy(pcm, from, o, 0, o.Length);
            return o;
        }

        /// <summary>pcmWav: a 44-byte RIFF header (16 kHz, mono, 16-bit) and the samples.</summary>
        public static byte[] ToWav(short[] pcm)
        {
            int n = pcm.Length;
            var b = new byte[44 + n * 2];
            void Str(int p, string s) { for (int i = 0; i < s.Length; i++) b[p + i] = (byte)s[i]; }
            void U32(int p, uint v) { b[p] = (byte)v; b[p + 1] = (byte)(v >> 8); b[p + 2] = (byte)(v >> 16); b[p + 3] = (byte)(v >> 24); }
            void U16(int p, int v) { b[p] = (byte)v; b[p + 1] = (byte)(v >> 8); }
            Str(0, "RIFF"); U32(4, (uint)(36 + n * 2)); Str(8, "WAVE"); Str(12, "fmt ");
            U32(16, 16); U16(20, 1); U16(22, 1); U32(24, 16000); U32(28, 32000); U16(32, 2); U16(34, 16);
            Str(36, "data"); U32(40, (uint)(n * 2));
            Buffer.BlockCopy(pcm, 0, b, 44, n * 2);
            return b;
        }

        /// <summary>wavPcm: the samples of the first "data" chunk (truncated to what the buffer holds).</summary>
        public static short[] WavPcm(byte[] b)
        {
            long p = 12;
            while (p + 8 <= b.Length)
            {
                int ip = (int)p;
                string id = new string(new[] { (char)b[ip], (char)b[ip + 1], (char)b[ip + 2], (char)b[ip + 3] });
                uint n = BitConverter.ToUInt32(b, ip + 4);
                if (id == "data")
                {
                    int len = (int)(Math.Min(n, (long)b.Length - p - 8) >> 1);
                    var pcm = new short[len];
                    Buffer.BlockCopy(b, ip + 8, pcm, 0, len * 2);
                    return pcm;
                }
                p += 8 + n + (n & 1);
            }
            return new short[0];
        }
    }
}
