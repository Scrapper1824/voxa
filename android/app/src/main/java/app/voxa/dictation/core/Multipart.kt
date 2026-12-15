package app.voxa.dictation.core

import java.io.ByteArrayOutputStream

class Multipart(private val boundary: String) {
    private val out = ByteArrayOutputStream()
    val contentType: String get() = "multipart/form-data; boundary=$boundary"

    private fun w(s: String) = out.write(s.toByteArray(Charsets.UTF_8))

    fun field(name: String, value: String) {
        w("--$boundary\r\nContent-Disposition: form-data; name=\"$name\"\r\n\r\n$value\r\n")
    }

    fun file(name: String, filename: String, type: String, bytes: ByteArray) {
        w("--$boundary\r\nContent-Disposition: form-data; name=\"$name\"; filename=\"$filename\"\r\nContent-Type: $type\r\n\r\n")
        out.write(bytes)
        w("\r\n")
    }

    fun bytes(): ByteArray = out.toByteArray() + "--$boundary--\r\n".toByteArray(Charsets.UTF_8)
}
