package app.voxa.dictation.core

import org.json.JSONObject

class GroqException(msg: String) : Exception(msg)

object GroqParse {
    /** Non-empty string value, or null. Android's optString returns "null" for JSON null, so check explicitly. */
    private fun str(o: JSONObject?, key: String): String? {
        val v = o?.opt(key)
        return if (v is String && v.isNotEmpty()) v else null
    }

    fun chatText(body: String): String {
        val j = try { JSONObject(body) } catch (e: Exception) { throw GroqException("bad reply from Groq") }
        val msg = j.optJSONArray("choices")?.optJSONObject(0)?.optJSONObject("message")
        val t = str(msg, "content") ?: throw GroqException(str(j.optJSONObject("error"), "message") ?: "empty reply")
        return t.trim()
    }

    fun errorMessage(code: Int, body: String): String {
        if (code == 401) return "Groq key was rejected"
        if (code == 429) return "Groq rate limit, try again shortly"
        val m = try { str(JSONObject(body).optJSONObject("error"), "message") } catch (e: Exception) { null }
        return m ?: "Groq error $code"
    }
}
