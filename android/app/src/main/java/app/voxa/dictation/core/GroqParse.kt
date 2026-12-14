package app.voxa.dictation.core

import org.json.JSONObject

class GroqException(msg: String) : Exception(msg)

object GroqParse {
    fun chatText(body: String): String {
        val j = try { JSONObject(body) } catch (e: Exception) { throw GroqException("bad reply from Groq") }
        val t = j.optJSONArray("choices")?.optJSONObject(0)?.optJSONObject("message")?.optString("content", "") ?: ""
        if (t.isEmpty()) throw GroqException(j.optJSONObject("error")?.optString("message", "")?.takeIf { it.isNotEmpty() } ?: "empty reply")
        return t.trim()
    }

    fun errorMessage(code: Int, body: String): String {
        if (code == 401) return "Groq key was rejected"
        if (code == 429) return "Groq rate limit, try again shortly"
        val m = try { JSONObject(body).optJSONObject("error")?.optString("message", "") } catch (e: Exception) { null }
        return if (!m.isNullOrEmpty()) m else "Groq error $code"
    }
}
