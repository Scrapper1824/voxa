package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Test

class AfterSetTextTest {
    private fun d(setOk: Boolean, original: String?, now: String?, recheck: Boolean) =
        Insert.afterSetText(setOk, original, now, "Hi there", recheck)

    @Test fun appliedIsDone() = assertEquals(AfterSet.DONE, d(true, "Hi", "Hi there", false))
    @Test fun refusedPastes() = assertEquals(AfterSet.PASTE, d(false, "Hi", "Hi", false))
    @Test fun refusedButChangedStillPastesUnlessApplied() = assertEquals(AfterSet.PASTE, d(false, "Hi", null, false))
    // Chrome/WebView: SET_TEXT returns true but applies later, so wait before pasting
    @Test fun acceptedButUnchangedRechecks() = assertEquals(AfterSet.RECHECK, d(true, "Hi", "Hi", false))
    @Test fun stillUnchangedOnRecheckPastes() = assertEquals(AfterSet.PASTE, d(true, "Hi", "Hi", true))
    @Test fun appliedByRecheckIsDone() = assertEquals(AfterSet.DONE, d(true, "Hi", "Hi there", true))
    // field reformatted what it was given: never paste on top of it
    @Test fun reformattedIsDone() = assertEquals(AfterSet.DONE, d(true, "Hi", "Hi ther", false))
    @Test fun nullOriginalUnchangedRechecks() = assertEquals(AfterSet.RECHECK, d(true, null, null, false))
}
