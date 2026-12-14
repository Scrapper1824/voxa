package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class EdgeGestureTest {
    private fun started(): EdgeGesture {
        val g = EdgeGesture(3f, 1080)
        g.down(1075f, 500f)
        assertEquals(GestureEvent.StartRecording, g.move(1075f - 150f, 500f))
        return g
    }

    @Test fun verticalDragIsReposition() {
        val g = EdgeGesture(3f, 1080)
        g.down(1075f, 500f)
        assertEquals(GestureEvent.Reposition, g.move(1075f, 700f))
        assertFalse(g.recording)
    }
    @Test fun startsOnceAt48dp() {
        val g = EdgeGesture(3f, 1080)
        g.down(1075f, 500f)
        assertEquals(GestureEvent.StartRecording, g.move(925f, 500f))
        assertTrue(g.recording)
        assertNull(g.move(800f, 500f))
    }
    @Test fun justUnder48dpIsNotStart() {
        val g = EdgeGesture(3f, 1080)
        g.down(1075f, 500f)
        assertEquals(GestureEvent.Reposition, g.move(1080f - 143f, 500f))
    }
    @Test fun upCancel() { assertEquals(GestureEvent.Cancel, started().up(1070f, 500f)) }
    @Test fun upLock() { assertEquals(GestureEvent.Lock, started().up(300f, 500f)) }
    @Test fun upStop() { assertEquals(GestureEvent.Stop, started().up(800f, 500f)) }
    @Test fun upWithoutStartIsNull() {
        val g = EdgeGesture(3f, 1080)
        g.down(1075f, 500f)
        g.move(1075f, 600f)
        assertNull(g.up(1075f, 600f))
    }
    @Test fun recordingResetsAfterUp() {
        val g = started(); g.up(800f, 500f)
        assertFalse(g.recording)
    }
}
