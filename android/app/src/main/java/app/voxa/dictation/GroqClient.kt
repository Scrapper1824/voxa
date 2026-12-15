package app.voxa.dictation

import app.voxa.dictation.core.GroqException
import app.voxa.dictation.core.GroqParse
import app.voxa.dictation.core.Multipart
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.util.UUID
import org.json.JSONArray
import org.json.JSONObject

class GroqClient(private val key: String) {
    fun transcribe(wav: ByteArray, lang: String, hint: String): String {
        val m = Multipart("----voxa" + UUID.randomUUID().toString().replace("-", ""))
        m.field("model", "whisper-large-v3-turbo")
        m.field("response_format", "text")
        if (lang != "auto") m.field("language", lang)
        m.field("prompt", hint)
        m.file("file", "rec.wav", "audio/wav", wav)
        return post("https://api.groq.com/openai/v1/audio/transcriptions", m.contentType, m.bytes(), 60_000).trim()
    }

    fun chat(prompt: String, big: Boolean): String {
        val body = JSONObject()
            .put("model", if (big) "openai/gpt-oss-120b" else "openai/gpt-oss-20b")
            .put("temperature", 0.2)
            .put("reasoning_effort", "low")
            .put("max_completion_tokens", 2000)
            .put("messages", JSONArray().put(JSONObject().put("role", "user").put("content", prompt)))
        val r = post(
            "https://api.groq.com/openai/v1/chat/completions", "application/json",
            body.toString().toByteArray(Charsets.UTF_8), 25_000,
        )
        return GroqParse.chatText(r)
    }

    private fun post(url: String, type: String, body: ByteArray, timeoutMs: Int): String {
        var c: HttpURLConnection? = null
        try {
            c = URL(url).openConnection() as HttpURLConnection
            c.requestMethod = "POST"
            c.connectTimeout = 15_000
            c.readTimeout = timeoutMs
            c.doOutput = true
            c.setRequestProperty("Authorization", "Bearer $key")
            c.setRequestProperty("Content-Type", type)
            c.setFixedLengthStreamingMode(body.size)
            c.outputStream.use { it.write(body) }
            val code = c.responseCode
            val stream = if (code >= 400) c.errorStream else c.inputStream
            val text = stream?.use { String(it.readBytes(), Charsets.UTF_8) } ?: ""
            if (code >= 400) throw GroqException(GroqParse.errorMessage(code, text))
            return text
        } catch (e: IOException) {
            throw GroqException("No connection to Groq")
        } finally {
            c?.disconnect()
        }
    }
}
