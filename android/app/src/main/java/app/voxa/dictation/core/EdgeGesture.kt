package app.voxa.dictation.core

sealed class GestureEvent {
    data object Reposition : GestureEvent()
    data object StartRecording : GestureEvent()
    data object Cancel : GestureEvent()
    data object Stop : GestureEvent()
    data object Lock : GestureEvent()
}

/** Coordinates are screen pixels; the tab sits on the right edge, so inward = screenW - x. */
class EdgeGesture(val density: Float, val screenW: Int) {
    var recording: Boolean = false
        private set
    private var active = false

    fun down(x: Float, y: Float) {
        active = true
        recording = false
    }

    fun move(x: Float, y: Float): GestureEvent? {
        if (!active || recording) return null
        if (screenW - x >= START_DP * density) {
            recording = true
            return GestureEvent.StartRecording
        }
        return GestureEvent.Reposition
    }

    fun up(x: Float, y: Float): GestureEvent? {
        val wasRecording = recording
        active = false
        recording = false
        if (!wasRecording) return null
        return when {
            screenW - x < CANCEL_DP * density -> GestureEvent.Cancel
            x < screenW * LOCK_FRACTION -> GestureEvent.Lock
            else -> GestureEvent.Stop
        }
    }

    companion object {
        const val START_DP = 48f
        const val CANCEL_DP = 24f
        const val LOCK_FRACTION = 0.4f
    }
}
