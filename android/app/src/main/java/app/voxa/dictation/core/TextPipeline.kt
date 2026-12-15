package app.voxa.dictation.core

data class DictEntry(val from: String, val to: String)

data class Snippet(val trigger: String, val text: String)

/** Desktop `MODES`, copied verbatim. */
enum class Style(val id: String, val label: String, val desc: String, val prompt: String) {
    CLEAN(
        "clean", "Clean", "Removes ums and repeats, fixes punctuation. Keeps your words.",
        "Clean up this dictated text: remove filler words (um, uh, like, you know), false starts and repetitions, fix punctuation, capitalization and obvious mis-hearings. Keep the speaker's wording, tone and meaning. If the speaker corrects themselves (\"no wait, I mean…\"), keep only the correction.",
    ),
    EMAIL(
        "email", "Email", "Polished, friendly and professional, with paragraphs.",
        "Turn this dictated text into a polished, friendly, professional email body. Use short paragraphs. Keep every fact and request. Do not invent a subject, names or a signature that were not said.",
    ),
    CHAT(
        "chat", "Chat", "Short and casual for Slack, Discord or texts.",
        "Turn this dictated text into a short, casual chat message for Slack or a text. Lowercase is fine, no greeting or sign-off, keep it brief and natural.",
    ),
    PROMPT(
        "prompt", "AI prompt", "Clear, structured instructions for Claude Code, Cursor or ChatGPT.",
        "Turn this dictated text into a clear, well-structured prompt for an AI coding assistant. Keep every requirement, file name and technical term exactly. Use short paragraphs or a numbered list of steps where it helps. Do not add requirements that were not said.",
    ),
    NOTES(
        "notes", "Notes", "Bullet points you can scan later.",
        "Turn this dictated text into concise bullet-point notes using \"- \" bullets. Keep every fact, number, name and action item.",
    ),
    CUSTOM("custom", "Custom", "Your own instructions, below.", ""),
    RAW("raw", "Raw", "Exactly what the engine heard. No AI.", "");

    companion object {
        fun byId(id: String): Style = entries.firstOrNull { it.id == id } ?: CLEAN
    }
}

data class PipelineConfig(
    val style: Style,
    val aiClean: Boolean,
    val custom: String,
    val dict: List<DictEntry>,
    val snips: List<Snippet>,
)

data class PipelineResult(val text: String, val pressEnter: Boolean)

/** Port of the desktop `finish()` text path (index.html 651-686), minus Command Mode. */
object TextPipeline {
    private val FILL = Regex("""\b(um+|uh+|erm|uhm|you know|i mean|sort of|kind of)\b[,.]?\s*""", RegexOption.IGNORE_CASE)
    private val NEEDAI = Regex(
        """\b(actually|i mean|no wait|scratch that|rather)\b|\b(one|first)\b.*\b(two|second)\b""",
        RegexOption.IGNORE_CASE,
    )
    private const val SMART =
        "Also: if the speaker corrects themselves (\"actually\", \"I mean\", \"no wait\", \"scratch that\"), keep only the corrected version. If they list things with number or sequence words (\"one … two …\", \"first … second …\"), format them as a numbered list with one item per line. Keep the tokens [[NL]] and [[NP]] exactly as written."

    private fun words(s: String): Int = Regex("""\S+""").findAll(s.trim()).count()

    fun needsAi(s: String): Boolean = NEEDAI.containsMatchIn(s)

    fun voiceCmds(s: String): Pair<String, Boolean> {
        var enter = false
        var t = Regex("""[\s,.]*\b(press|hit)\s+enter\b[\s.!]*\z""", RegexOption.IGNORE_CASE).replace(s) {
            enter = true
            ""
        }
        t = Regex("""[\s,.]*\bnew\s+paragraph\b[\s,.]*""", RegexOption.IGNORE_CASE).replace(t) { " [[NP]] " }
        t = Regex("""[\s,.]*\b(new\s+line|next\s+line)\b[\s,.]*""", RegexOption.IGNORE_CASE).replace(t) { " [[NL]] " }
        return Pair(t.trim(), enter)
    }

    fun applyDict(s: String, d: List<DictEntry>): String {
        var t = s
        for (e in d) {
            if (e.from.isEmpty()) continue
            t = Regex("""\b""" + Regex.escape(e.from) + """\b""", RegexOption.IGNORE_CASE).replace(t) { e.to }
        }
        return t
    }

    fun applySnips(s: String, n: List<Snippet>): String {
        var t = s
        for (e in n) {
            if (e.trigger.isEmpty()) continue
            t = Regex("""\b""" + Regex.escape(e.trigger) + """\b[.!]?""", RegexOption.IGNORE_CASE).replace(t) { e.text }
        }
        return t
    }

    fun basic(s: String): String {
        var t = FILL.replace(s, "")
        t = Regex("""\s+([,.!?])""").replace(t, "$1")
        t = Regex("""\s{2,}""").replace(t, " ").trim()
        if (t.isEmpty()) return t
        t = t.substring(0, 1).uppercase() + t.substring(1)
        if (!Regex("""[.!?]\z""").containsMatchIn(t)) t += "."
        return t
    }

    fun fixTokens(s: String): String {
        var t = Regex("""\s*\[\[NP]]\s*""").replace(s, "\n\n")
        t = Regex("""\s*\[\[NL]]\s*""").replace(t, "\n")
        t = Regex("""(\n)([a-z])""").replace(t) { it.groupValues[1] + it.groupValues[2].uppercase() }
        return t.trim()
    }

    fun buildCleanupPrompt(s: String, cfg: PipelineConfig): String {
        val instr = if (cfg.style == Style.CUSTOM) cfg.custom else cfg.style.prompt
        val terms = cfg.dict.joinToString(", ") { it.to }
        val shown = terms.ifEmpty { "(none)" }
        return "$instr\nSpell these terms exactly: $shown.\nKeep any URLs or snippet text exactly as written. $SMART\nReturn ONLY the final text with no preamble, quotes or explanation.\nDictated text:\n\"\"\"$s\"\"\""
    }

    fun process(raw: String, cfg: PipelineConfig, ai: (prompt: String, big: Boolean) -> String?): PipelineResult {
        val (vs, enter) = voiceCmds(raw)
        var s = applySnips(applyDict(vs, cfg.dict), cfg.snips)
        var trail = ""
        s = Regex("""(\[\[N[PL]]]\s*)+\z""").replace(s) {
            trail = if (it.value.contains("NP")) "\n\n" else "\n"
            ""
        }
        val style = cfg.style
        var out: String
        if (style == Style.RAW || !cfg.aiClean || (style == Style.CLEAN && words(s) < 7 && !needsAi(s))) {
            out = if (style == Style.RAW) s else basic(s)
        } else {
            val big = style == Style.EMAIL || style == Style.CUSTOM
            val r = try {
                ai(buildCleanupPrompt(s, cfg), big)
            } catch (e: Exception) {
                null
            }
            out = applyDict(r ?: basic(s), cfg.dict)
        }
        out = fixTokens(out) + trail
        return PipelineResult(out, enter)
    }
}
