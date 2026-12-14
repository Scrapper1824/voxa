package app.voxa.dictation.core

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class FocusRulesTest {
    private val msg = "com.google.android.apps.messaging"

    @Test fun showsForEditableFieldWithKeyboard() {
        assertTrue(FocusRules.shouldShowTab(true, false, true, msg, false))
    }
    @Test fun neverOnPasswordField() {
        assertFalse(FocusRules.shouldShowTab(true, true, true, msg, false))
    }
    @Test fun hiddenWithoutKeyboard() {
        assertFalse(FocusRules.shouldShowTab(true, false, false, msg, false))
    }
    @Test fun hiddenWhenNotEditable() {
        assertFalse(FocusRules.shouldShowTab(false, false, true, msg, false))
    }
    @Test fun hiddenInOwnAppUnlessTestField() {
        assertFalse(FocusRules.shouldShowTab(true, false, true, "app.voxa.dictation", false))
        assertTrue(FocusRules.shouldShowTab(true, false, true, "app.voxa.dictation", true))
    }
}
