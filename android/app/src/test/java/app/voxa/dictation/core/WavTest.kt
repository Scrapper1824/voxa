package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Test

class WavTest {
    @Test
    fun header() {
        val b = Wav.encode(ShortArray(16000))
        assertEquals(44 + 32000, b.size)
        assertEquals("RIFF", String(b, 0, 4, Charsets.US_ASCII))
        assertEquals("WAVE", String(b, 8, 4, Charsets.US_ASCII))
        val rate = (b[24].toInt() and 0xff) or ((b[25].toInt() and 0xff) shl 8) or
            ((b[26].toInt() and 0xff) shl 16) or ((b[27].toInt() and 0xff) shl 24)
        assertEquals(16000, rate)
    }

    @Test
    fun samplesLittleEndian() {
        val b = Wav.encode(shortArrayOf(0x0102))
        assertEquals(2, b[44].toInt())
        assertEquals(1, b[45].toInt())
    }
}
