package app.voxa.dictation

import android.content.Context
import android.content.SharedPreferences
import app.voxa.dictation.core.DictEntry
import app.voxa.dictation.core.PipelineConfig
import app.voxa.dictation.core.Snippet
import app.voxa.dictation.core.Style
import org.json.JSONArray
import org.json.JSONObject

class Settings(ctx: Context) {
    private val p: SharedPreferences = ctx.getSharedPreferences("voxa", Context.MODE_PRIVATE)

    var groqKey: String
        get() = p.getString("groqKey", "") ?: ""
        set(v) = p.edit().putString("groqKey", v).apply()

    var lang: String
        get() = p.getString("lang", "en") ?: "en"
        set(v) = p.edit().putString("lang", v).apply()

    var style: Style
        get() = Style.byId(p.getString("style", "clean") ?: "clean")
        set(v) = p.edit().putString("style", v.id).apply()

    var custom: String
        get() = p.getString("custom", DEFAULT_CUSTOM) ?: DEFAULT_CUSTOM
        set(v) = p.edit().putString("custom", v).apply()

    var aiClean: Boolean
        get() = p.getBoolean("aiClean", true)
        set(v) = p.edit().putBoolean("aiClean", v).apply()

    var dict: List<DictEntry>
        get() = readList("dict", DEFAULT_DICT) { DictEntry(it.optString("from"), it.optString("to")) }
        set(v) = p.edit().putString("dict", JSONArray(v.map { JSONObject().put("from", it.from).put("to", it.to) }).toString()).apply()

    var snips: List<Snippet>
        get() = readList("snips", DEFAULT_SNIPS) { Snippet(it.optString("trigger"), it.optString("text")) }
        set(v) = p.edit().putString("snips", JSONArray(v.map { JSONObject().put("trigger", it.trigger).put("text", it.text) }).toString()).apply()

    var tabY: Float
        get() = p.getFloat("tabY", 0.45f)
        set(v) = p.edit().putFloat("tabY", v).apply()

    fun keyValid(): Boolean = KEY_RE.matches(groqKey)

    fun pipelineConfig(): PipelineConfig = PipelineConfig(style, aiClean, custom, dict, snips)

    private fun <T> readList(name: String, def: List<T>, f: (JSONObject) -> T): List<T> {
        val s = p.getString(name, null) ?: return def
        return try {
            val a = JSONArray(s)
            (0 until a.length()).map { f(a.getJSONObject(it)) }
        } catch (e: Exception) {
            def
        }
    }

    companion object {
        private val KEY_RE = Regex("^[A-Za-z0-9_\\-]{20,}$")
        const val DEFAULT_CUSTOM = "Write like a confident founder: short sentences, no fluff."
        val DEFAULT_DICT = listOf(
            DictEntry("claude code", "Claude Code"),
            DictEntry("n eight n", "n8n"),
            DictEntry("go high level", "GoHighLevel"),
        )
        val DEFAULT_SNIPS = listOf(
            Snippet("my booking link", "You can grab a time that works for you here: https://cal.com/your-link"),
        )
    }
}
