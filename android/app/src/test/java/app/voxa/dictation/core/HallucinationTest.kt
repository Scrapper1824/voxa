package app.voxa.dictation.core

import org.junit.Test
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue

class HallucinationTest {
    private val hints = listOf("Claude Code", "n8n", "GoHighLevel")

    @Test fun hintEchoIsJunk() =
        assertTrue(Hallucination.isJunk("Claude Code. Claude Code. Claude Code. C 12", hints))
    @Test fun longHintEchoIsJunk() =
        assertTrue(Hallucination.isJunk("Claude Code. Claude Code. Claude Code. Claude Code. Claude Code. C 12", hints))
    @Test fun thankYouIsJunk() = assertTrue(Hallucination.isJunk("Thank you.", hints))
    @Test fun youIsJunk() = assertTrue(Hallucination.isJunk("you", hints))
    @Test fun emptyIsJunk() = assertTrue(Hallucination.isJunk("", hints))
    @Test fun singleCharIsJunk() = assertTrue(Hallucination.isJunk("a.", hints))
    @Test fun realThanksPasses() = assertFalse(Hallucination.isJunk("Thank you so much for the help.", hints))
    @Test fun realSentenceWithHintsPasses() =
        assertFalse(Hallucination.isJunk("Send the Claude Code update to n8n tomorrow.", hints))
    @Test fun coraPasses() = assertFalse(Hallucination.isJunk("Cora on the.", hints))
    @Test fun singleHintAlonePasses() = assertFalse(Hallucination.isJunk("n8n", hints))
}
