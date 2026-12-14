package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Test

class TranscriptionHintTest {
    @Test fun joinsWriteAsTerms() =
        assertEquals("Claude Code, n8n", TranscriptionHint.from(listOf(DictEntry("a", "Claude Code"), DictEntry("b", "n8n"))))

    @Test fun stripsDisallowedChars() =
        assertEquals("Acme Co. x-y_z", TranscriptionHint.from(listOf(DictEntry("a", "Acme \"Co.\" x-y_z!?"))))

    @Test fun capsAt400() =
        assertEquals(400, TranscriptionHint.from(List(100) { DictEntry("a", "abcdefghij") }).length)

    @Test fun emptyDict() = assertEquals("", TranscriptionHint.from(emptyList()))
}
