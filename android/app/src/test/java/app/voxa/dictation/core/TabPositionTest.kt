package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class TabPositionTest {
    @Test fun clampsTop() {
        val t = TabPosition(0.5f); t.moveBy(-10_000f, 2000)
        assertEquals(0.1f, t.fraction, 0f)
    }
    @Test fun clampsBottom() {
        val t = TabPosition(0.5f); t.moveBy(10_000f, 2000)
        assertEquals(0.9f, t.fraction, 0f)
    }
    @Test fun movesByFraction() {
        val t = TabPosition(0.5f); t.moveBy(200f, 2000)
        assertEquals(0.6f, t.fraction, 1e-5f)
    }
    @Test fun constructorClamps() {
        assertEquals(0.9f, TabPosition(5f).fraction, 0f)
    }
    @Test fun dragIntoImeClampsStoredFraction() {
        val t = TabPosition(0.5f)
        // IME top at 1000, tab 200 tall: displayed y max 800 -> fraction 0.4 on a 2000 px screen
        t.moveBy(1000f, 2000, 200, 1000)
        assertEquals(0.4f, t.fraction, 1e-5f)
        t.moveBy(-100f, 2000, 200, 1000) // dragging back up moves immediately
        assertEquals(0.35f, t.fraction, 1e-5f)
    }
    @Test fun noImeLeavesFractionAlone() {
        val t = TabPosition(0.5f); t.moveBy(100f, 2000, 200, null)
        assertEquals(0.55f, t.fraction, 1e-5f)
    }
    @Test fun yPxStaysOnScreen() {
        for (f in listOf(0f, 0.1f, 0.5f, 0.9f, 1f)) {
            val y = TabPosition(f).yPx(2000, 216)
            assertTrue(y in 0..(2000 - 216))
        }
        assertTrue(TabPosition(0.9f).yPx(300, 400) >= 0)
    }
}
