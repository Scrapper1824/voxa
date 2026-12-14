package app.voxa.dictation.core

/** Filters transcripts Whisper makes up on silence (hint echoes, stock phrases). Deliberately conservative. */
object Hallucination {
    private const val MAX_TRAILING_FRAGMENT = 4

    private val SILENCE_PHRASES = setOf(
        "thank you", "thanks for watching", "thank you for watching", "thanks", "you", "bye",
        "subtitles by the amara.org community", "please subscribe", "so", "okay",
    )

    private val PUNCT = Regex("[^\\p{L}\\p{N}\\s]")
    private val SPACES = Regex("\\s+")

    private fun norm(s: String) = s.lowercase().replace(PUNCT, " ").replace(SPACES, " ").trim()

    fun isJunk(transcript: String, hintTerms: List<String>): Boolean {
        val t = norm(transcript)
        if (t.length <= 1) return true
        // amara.org keeps its dot in the stock phrase, so compare a lightly cleaned form too
        val light = transcript.lowercase().trim().trimEnd('.', '!', '?', ',').replace(SPACES, " ")
        if (t in SILENCE_PHRASES || light in SILENCE_PHRASES) return true
        return isHintEcho(t, hintTerms)
    }

    /** Only hint terms, at least twice in total, then at most one short trailing fragment. */
    private fun isHintEcho(t: String, hintTerms: List<String>): Boolean {
        val terms = hintTerms.map(::norm).filter { it.isNotEmpty() }.distinct().sortedByDescending { it.length }
        if (terms.isEmpty()) return false
        var rest = t
        var count = 0
        while (rest.isNotEmpty()) {
            val m = terms.firstOrNull { rest == it || rest.startsWith("$it ") } ?: break
            rest = rest.removePrefix(m).trim()
            count++
        }
        return count >= 2 && rest.length <= MAX_TRAILING_FRAGMENT
    }
}
