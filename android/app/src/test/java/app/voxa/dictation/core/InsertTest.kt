package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Test

class InsertTest {
    @Test fun insertsMidTextWithLeadingSpaceAndNoDoubleSpace() =
        assertEquals(InsertPlan("Hello there world", 11), Insert.insertAt("Hello world", 5, 5, "there", false))

    @Test fun replacesSelection() =
        assertEquals(InsertPlan("Bye.", 4), Insert.insertAt("Hello", 0, 5, "Bye.", false))

    @Test fun hintTextCountsAsEmpty() =
        assertEquals(InsertPlan("Hi.", 3), Insert.insertAt("Type a message", -1, -1, "Hi.", true))

    @Test fun noSpaceBeforePunctuation() =
        assertEquals(InsertPlan("Hi, ok", 6), Insert.insertAt("Hi", 2, 2, ", ok", false))

    @Test fun nullTextAppends() =
        assertEquals(InsertPlan("x", 1), Insert.insertAt(null, -1, -1, "x", false))

    @Test fun negativeSelStartAppendsAtEnd() =
        assertEquals(InsertPlan("Hello there", 11), Insert.insertAt("Hello", -1, -1, "there", false))

    @Test fun addsTrailingSpaceBeforeWord() =
        assertEquals(InsertPlan("a big cat", 5), Insert.insertAt("acat", 1, 1, "big", false))

    @Test fun noLeadingSpaceAfterSpace() =
        assertEquals(InsertPlan("Hi there", 8), Insert.insertAt("Hi ", 3, 3, "there", false))

    @Test fun outOfRangeSelectionIsClamped() =
        assertEquals(InsertPlan("Hi yo", 5), Insert.insertAt("Hi", 7, 9, "yo", false))
}
