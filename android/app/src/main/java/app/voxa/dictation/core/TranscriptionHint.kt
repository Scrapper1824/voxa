package app.voxa.dictation.core

/** Whisper prompt from the dictionary "write as" terms, as in index.html transcribe(). */
object TranscriptionHint {
    private val DISALLOWED = Regex("[^\\w ,.\\-]")

    fun from(dict: List<DictEntry>): String =
        dict.joinToString(", ") { it.to }.replace(DISALLOWED, "").take(400)
}
