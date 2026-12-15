package app.voxa.dictation.core

/** Filters transcripts Whisper makes up on silence (hint echoes, stock phrases). Deliberately conservative. */
object Hallucination {
    private const val MAX_TRAILING_FRAGMENT = 4

    private val SILENCE_PHRASES = setOf(
        "thanks for watching", "thank you for watching", "you",
        "subtitles by the amara.org community", "please subscribe", "so",
    )

    private val PUNCT = Regex("[^\\p{L}\\p{N}\\s]")
    private val SPACES = Regex("\\s+")

    private fun norm(s: String) = s.lowercase().replace(PUNCT, " ").replace(SPACES, " ").trim()

    fun isJunk(transcript: String, hintTerms: List<String>): Boolean {
        val t = norm(transcript)
        // the speech gate already confirmed voiced audio, so short replies ("好", "네", "Okay") are real
        if (t.isEmpty()) return true
        // amara.org keeps its dot in the stock phrase, so compare a lightly cleaned form too
        val light = transcript.lowercase().trim().trimEnd('.', '!', '?', ',').replace(SPACES, " ")
        if (t in SILENCE_PHRASES || light in SILENCE_PHRASES) return true
        return isHintEcho(t, hintTerms)
    }

    /**
     * Removes a trailing run of hint-term repetitions (at least 2, plus an optional short fragment)
     * that Whisper appends after real speech. Everything before it is kept exactly.
     */
    fun stripTrailingEcho(transcript: String, hintTerms: List<String>): String {
        if (hintTerms.isEmpty()) return transcript
        var i = 0
        while (i < transcript.length) {
            if (i == 0 || transcript[i - 1].isWhitespace()) {
                if (!transcript[i].isWhitespace() && isHintEcho(norm(transcript.substring(i)), hintTerms)) {
                    return transcript.substring(0, i).trimEnd()
                }
            }
            i++
        }
        return transcript
    }

    /** Only hint terms, one of them at least twice, then at most one short trailing fragment. */
    private fun isHintEcho(t: String, hintTerms: List<String>): Boolean {
        val terms = hintTerms.map(::norm).filter { it.isNotEmpty() }.distinct().sortedByDescending { it.length }
        if (terms.isEmpty()) return false
        var rest = t
        val counts = HashMap<String, Int>()
        while (rest.isNotEmpty()) {
            val m = terms.firstOrNull { rest == it || rest.startsWith("$it ") } ?: break
            rest = rest.removePrefix(m).trim()
            counts[m] = (counts[m] ?: 0) + 1
        }
        // the same term must repeat; two different terms in a row can be real dictation
        return (counts.values.maxOrNull() ?: 0) >= 2 && rest.length <= MAX_TRAILING_FRAGMENT
    }
}
