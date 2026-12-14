package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Assert.fail
import org.junit.Test

class GroqParseTest {
    @Test
    fun chatTextTrims() {
        assertEquals("hi", GroqParse.chatText("""{"choices":[{"message":{"content":" hi "}}]}"""))
    }

    @Test
    fun chatTextError() {
        try {
            GroqParse.chatText("""{"error":{"message":"bad"}}""")
            fail()
        } catch (e: GroqException) {
            assertEquals("bad", e.message)
        }
    }

    @Test
    fun chatTextGarbage() {
        try {
            GroqParse.chatText("not json")
            fail()
        } catch (e: GroqException) {
        }
    }

    @Test
    fun errorMessages() {
        assertEquals("Groq key was rejected", GroqParse.errorMessage(401, ""))
        assertEquals("Groq rate limit, try again shortly", GroqParse.errorMessage(429, ""))
        assertEquals("oops", GroqParse.errorMessage(500, """{"error":{"message":"oops"}}"""))
        assertEquals("Groq error 500", GroqParse.errorMessage(500, "<html>"))
    }

    @Test
    fun chatTextNullContent() {
        try {
            GroqParse.chatText("""{"choices":[{"message":{"content":null}}]}""")
            fail()
        } catch (e: GroqException) {
            assertEquals("empty reply", e.message)
        }
    }

    @Test
    fun nullErrorMessage() {
        assertEquals("Groq error 500", GroqParse.errorMessage(500, """{"error":{"message":null}}"""))
    }
}
