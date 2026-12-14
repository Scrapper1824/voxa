package app.voxa.dictation.core

/** Hands-free lock stops 600 s after recording *started* (desktop index.html measures from start). */
object LockTimer {
    const val MAX_MS = 600_000L

    fun remainingMs(startMs: Long, nowMs: Long, maxMs: Long = MAX_MS): Long =
        (maxMs - (nowMs - startMs)).coerceAtLeast(0L)
}
