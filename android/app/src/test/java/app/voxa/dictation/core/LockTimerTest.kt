package app.voxa.dictation.core

import org.junit.Assert.assertEquals
import org.junit.Test

class LockTimerTest {
    @Test fun measuresFromRecordingStart() =
        assertEquals(590_000L, LockTimer.remainingMs(startMs = 1_000L, nowMs = 11_000L, maxMs = 600_000L))

    @Test fun neverNegative() =
        assertEquals(0L, LockTimer.remainingMs(startMs = 0L, nowMs = 700_000L, maxMs = 600_000L))

    @Test fun defaultMaxIs600s() =
        assertEquals(600_000L, LockTimer.remainingMs(startMs = 5L, nowMs = 5L))
}
