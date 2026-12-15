using System;

namespace Voxa
{
    /// <summary>16 kHz mono 16-bit WAV helpers (index.html pcmWav / wavPcm).</summary>
    public static class Wav
    {
        /// <summary>A 44-byte RIFF header (16 kHz, mono, 16-bit) and the samples.</summary>
        public static byte[] Encode(short[] pcm)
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

        /// <summary>The samples of the first "data" chunk, skipping other chunks (truncated to what the buffer holds).</summary>
        public static short[] Decode(byte[] b)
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
