package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class MultipartTest {
    @Test
    fun body() {
        val m = Multipart("b")
        m.field("model", "whisper-large-v3-turbo")
        m.file("file", "a.wav", "audio/wav", byteArrayOf(1, 2, 3))
        val s = String(m.bytes(), Charsets.ISO_8859_1)
        assertTrue(s.contains("--b\r\nContent-Disposition: form-data; name=\"model\"\r\n\r\nwhisper-large-v3-turbo\r\n"))
        assertTrue(s.contains("name=\"file\"; filename=\"a.wav\"\r\nContent-Type: audio/wav\r\n\r\n"))
        assertTrue(s.endsWith("--b--\r\n"))
        assertEquals("multipart/form-data; boundary=b", m.contentType)
    }
}
