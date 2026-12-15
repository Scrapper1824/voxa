package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class TextPipelineTest {
    private val dict = listOf(DictEntry("claude code", "Claude Code"), DictEntry("n eight n", "n8n"))

    private fun cfg(
        style: Style = Style.CLEAN,
        aiClean: Boolean = true,
        custom: String = "",
        d: List<DictEntry> = dict,
        s: List<Snippet> = emptyList(),
    ) = PipelineConfig(style, aiClean, custom, d, s)

    @Test fun basicRemovesFillerAndPunctuates() {
        val r = TextPipeline.basic("um so like send it tomorrow")
        assertFalse(r.contains("um"))
        assertTrue(r.endsWith("."))
        assertEquals("Hello.", TextPipeline.basic("hello"))
    }

    @Test fun voiceCmdsParsesNewLineAndEnter() {
        assertEquals(
            Pair("sounds good [[NL]] thanks", true),
            TextPipeline.voiceCmds("sounds good new line thanks press enter"),
        )
    }

    @Test fun fixTokensConvertsTokens() {
        assertEquals("Hi\nThere\n\nBye", TextPipeline.fixTokens("Hi [[NL]] there [[NP]] bye"))
    }

    @Test fun applyDictReplaces() {
        assertEquals("use Claude Code and n8n", TextPipeline.applyDict("use claude code and n eight n", dict))
    }

    @Test fun applySnipsReplacesAndEatsTrailingPunct() {
        assertEquals(
            "here is https://cal.com/x",
            TextPipeline.applySnips("here is my booking link.", listOf(Snippet("my booking link", "https://cal.com/x"))),
        )
    }

    @Test fun needsAi() {
        assertTrue(TextPipeline.needsAi("coffee at 2, actually 3"))
        assertTrue(TextPipeline.needsAi("one eggs two milk"))
        assertFalse(TextPipeline.needsAi("hello there"))
    }

    @Test fun styleByIdDefaultsToClean() {
        assertEquals(Style.EMAIL, Style.byId("email"))
        assertEquals(Style.CLEAN, Style.byId("nope"))
    }

    @Test fun shortCleanSkipsAi() {
        var called = false
        val r = TextPipeline.process("um hello there", cfg()) { _, _ -> called = true; "x" }
        assertFalse(called)
        assertEquals("Hello there.", r.text)
        assertFalse(r.pressEnter)
    }

    @Test fun rawSkipsAiButAppliesDict() {
        var called = false
        val r = TextPipeline.process("um use claude code", cfg(style = Style.RAW)) { _, _ -> called = true; "x" }
        assertFalse(called)
        assertEquals("um use Claude Code", r.text)
    }

    @Test fun aiDisabledSkipsAi() {
        var called = false
        val r = TextPipeline.process("this is a fairly long sentence that has many words in it", cfg(aiClean = false)) { _, _ -> called = true; "x" }
        assertFalse(called)
        assertEquals("This is a fairly long sentence that has many words in it.", r.text)
    }

    @Test fun aiThrowingFallsBackToBasic() {
        val r = TextPipeline.process(
            "um this is a fairly long sentence that has many words in it", cfg(),
        ) { _, _ -> throw RuntimeException("boom") }
        assertEquals("This is a fairly long sentence that has many words in it.", r.text)
    }

    @Test fun aiNullFallsBackToBasic() {
        val r = TextPipeline.process("this is a fairly long sentence that has many words in it", cfg()) { _, _ -> null }
        assertEquals("This is a fairly long sentence that has many words in it.", r.text)
    }

    @Test fun aiOutputGetsDictAgainAndTokensFixed() {
        val r = TextPipeline.process("this is a fairly long sentence that has many words in it", cfg()) { _, _ ->
            "use claude code [[NL]] ok"
        }
        assertEquals("use Claude Code\nOk", r.text)
    }

    @Test fun emailIsBigAndPromptHasTerms() {
        var big: Boolean? = null
        var prompt: String? = null
        TextPipeline.process("please send the quarterly report to the team about claude code", cfg(style = Style.EMAIL)) { p, b ->
            prompt = p; big = b; "ok"
        }
        assertEquals(true, big)
        assertNotNull(prompt)
        assertTrue(prompt!!.contains(Style.EMAIL.prompt))
        assertTrue(prompt!!.contains("Spell these terms exactly: Claude Code, n8n."))
    }

    @Test fun cleanIsNotBig() {
        var big: Boolean? = null
        TextPipeline.process("please send the quarterly report to the team about it today", cfg()) { _, b -> big = b; "ok" }
        assertEquals(false, big)
    }

    @Test fun customUsesCustomInstructionsAndBig() {
        var big: Boolean? = null
        var prompt: String? = null
        TextPipeline.process("please send the quarterly report to the team about it today", cfg(style = Style.CUSTOM, custom = "Be a pirate.", d = emptyList())) { p, b ->
            prompt = p; big = b; "ok"
        }
        assertEquals(true, big)
        assertTrue(prompt!!.startsWith("Be a pirate.\nSpell these terms exactly: (none)."))
        assertTrue(prompt!!.endsWith("\"\"\""))
    }

    @Test fun pressEnterAndTrailingNewline() {
        val r = TextPipeline.process("sounds good new line press enter", cfg()) { _, _ -> error("no ai") }
        assertTrue(r.pressEnter)
        assertEquals("Sounds good.\n", r.text)
    }
}
