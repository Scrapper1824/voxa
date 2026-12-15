using System;
using Xunit;

namespace Voxa.Tests
{
    public class WavTests
    {
        [Fact]
        public void WavRoundTrip()
        {
            var pcm = new short[] { 0, 1, -1, 32767, -32768, 1234 };
            var w = Wav.Encode(pcm);
            Assert.Equal(44 + pcm.Length * 2, w.Length);
            Assert.Equal(pcm, Wav.Decode(w));
        }

        [Fact]
        public void DecodeFindsDataAfterExtraChunk()
        {
            var pcm = new short[] { 5, -6, 7 };
            var w = Wav.Encode(pcm);
            // insert an odd-sized LIST chunk (padded to even) between fmt and data
            var list = new byte[] { (byte)'L', (byte)'I', (byte)'S', (byte)'T', 3, 0, 0, 0, 1, 2, 3, 0 };
            var o = new byte[w.Length + list.Length];
            Array.Copy(w, 0, o, 0, 36);
            Array.Copy(list, 0, o, 36, list.Length);
            Array.Copy(w, 36, o, 36 + list.Length, w.Length - 36);
            Assert.Equal(pcm, Wav.Decode(o));
        }
    }
}
