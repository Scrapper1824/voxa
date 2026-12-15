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

        /// <summary>pcmWav; see <see cref="Wav.Encode"/>.</summary>
        public static byte[] ToWav(short[] pcm) => Wav.Encode(pcm);

        /// <summary>wavPcm; see <see cref="Wav.Decode"/>.</summary>
        public static short[] WavPcm(byte[] b) => Wav.Decode(b);
    }
}
