package app.voxa.dictation.core

data class InsertPlan(val newText: String, val cursor: Int)

/** What to do after ACTION_SET_TEXT, given the field's re-read text. */
enum class AfterSet { DONE, PASTE, RECHECK }

object Insert {
    private const val NO_SPACE_BEFORE = ".,!?;:)]}%'\"…"

    /**
     * Inserts [out] into [text] replacing [selStart, selEnd]. A negative [selStart] appends at the
     * end; hint text counts as empty. Adds a space before [out] after a non-space character unless
     * [out] starts with punctuation, and a space after it when a word follows directly.
     */
    fun insertAt(text: String?, selStart: Int, selEnd: Int, out: String, isHint: Boolean): InsertPlan {
        val cur = if (isHint || text == null) "" else text
        var a: Int
        var b: Int
        if (selStart < 0) {
            a = cur.length; b = cur.length
        } else {
            a = selStart.coerceIn(0, cur.length)
            b = (if (selEnd < 0) selStart else selEnd).coerceIn(0, cur.length)
            if (a > b) { val t = a; a = b; b = t }
        }
        val before = cur.substring(0, a)
        val after = cur.substring(b)
        val lead = if (before.isNotEmpty() && !before.last().isWhitespace() && out.isNotEmpty() &&
            !out.first().isWhitespace() && out.first() !in NO_SPACE_BEFORE) " " else ""
        val trail = if (after.isNotEmpty() && out.isNotEmpty() && !out.last().isWhitespace() &&
            (after.first().isLetterOrDigit())) " " else ""
        val head = before + lead + out
        return InsertPlan(head + trail + after, head.length)
    }

    /**
     * Decides whether SET_TEXT took. Paste only when it was refused, or accepted but the field still
     * shows its original text after a delayed [recheck] (async fields such as Chrome/WebView apply it
     * later, so pasting at once would insert twice). A field that reformatted the text is left alone.
     */
    fun afterSetText(setOk: Boolean, original: String?, now: String?, newText: String, recheck: Boolean): AfterSet =
        when {
            now == newText -> AfterSet.DONE
            !setOk -> AfterSet.PASTE
            now == original -> if (recheck) AfterSet.PASTE else AfterSet.RECHECK
            else -> AfterSet.DONE
        }
}
