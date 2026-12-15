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
    @Test fun thankYouIsReal() = assertFalse(Hallucination.isJunk("Thank you.", hints))
    @Test fun okayIsReal() = assertFalse(Hallucination.isJunk("Okay", hints))
    @Test fun thanksIsReal() = assertFalse(Hallucination.isJunk("Thanks", hints))
    @Test fun oneCharCjkIsReal() = assertFalse(Hallucination.isJunk("好", hints))
    @Test fun thanksForWatchingIsJunk() = assertTrue(Hallucination.isJunk("Thanks for watching!", hints))
    @Test fun youIsJunk() = assertTrue(Hallucination.isJunk("you", hints))
    @Test fun emptyIsJunk() = assertTrue(Hallucination.isJunk("", hints))
    @Test fun realThanksPasses() = assertFalse(Hallucination.isJunk("Thank you so much for the help.", hints))
    @Test fun realSentenceWithHintsPasses() =
        assertFalse(Hallucination.isJunk("Send the Claude Code update to n8n tomorrow.", hints))
    @Test fun coraPasses() = assertFalse(Hallucination.isJunk("Cora on the.", hints))
    @Test fun singleHintAlonePasses() = assertFalse(Hallucination.isJunk("n8n", hints))

    @Test fun stripsAppendedEcho() = org.junit.Assert.assertEquals(
        "It needs something to make it look cleaner, if you know what I mean.",
        Hallucination.stripTrailingEcho(
            "It needs something to make it look cleaner, if you know what I mean. Claude Code. Claude Code. Claude Code. Claude Code. Claude Code. C 12",
            hints))
    @Test fun keepsSingleTrailingHint() = org.junit.Assert.assertEquals(
        "Send it to Claude Code.", Hallucination.stripTrailingEcho("Send it to Claude Code.", hints))
    @Test fun stripsRepeatedShortTerm() = org.junit.Assert.assertEquals(
        "Hello.", Hallucination.stripTrailingEcho("Hello. n8n. n8n. n8n.", hints))
    @Test fun noHintsUnchanged() = org.junit.Assert.assertEquals(
        "Hello there. Hello there.", Hallucination.stripTrailingEcho("Hello there. Hello there.", emptyList()))

    @Test fun twoDifferentTermsPass() = assertFalse(Hallucination.isJunk("n8n GoHighLevel", hints))
    @Test fun sameTermTwiceIsJunk() = assertTrue(Hallucination.isJunk("Claude Code. Claude Code.", hints))
    @Test fun amaraIsJunk() = assertTrue(Hallucination.isJunk("Subtitles by the Amara.org community.", hints))
    @Test fun differentTermsNotStripped() = org.junit.Assert.assertEquals(
        "Ping Claude Code n8n", Hallucination.stripTrailingEcho("Ping Claude Code n8n", hints))
}
