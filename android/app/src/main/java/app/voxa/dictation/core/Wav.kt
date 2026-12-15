package app.voxa.dictation.core

object Wav {
    /** 16-bit mono PCM WAV with a 44-byte header. */
    fun encode(pcm: ShortArray, sampleRate: Int = 16000): ByteArray {
        val dataLen = pcm.size * 2
        val out = ByteArray(44 + dataLen)
        fun str(o: Int, s: String) { for (i in s.indices) out[o + i] = s[i].code.toByte() }
        fun i32(o: Int, v: Int) { for (i in 0..3) out[o + i] = (v ushr (8 * i)).toByte() }
        fun i16(o: Int, v: Int) { out[o] = v.toByte(); out[o + 1] = (v ushr 8).toByte() }
        str(0, "RIFF"); i32(4, 36 + dataLen); str(8, "WAVE"); str(12, "fmt ")
        i32(16, 16); i16(20, 1); i16(22, 1); i32(24, sampleRate); i32(28, sampleRate * 2)
        i16(32, 2); i16(34, 16); str(36, "data"); i32(40, dataLen)
        for (i in pcm.indices) i16(44 + i * 2, pcm[i].toInt())
        return out
    }
}
