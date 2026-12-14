package app.voxa.dictation.core

class TabPosition(initial: Float) {
    var fraction: Float = initial.coerceIn(MIN, MAX)
        set(v) { field = v.coerceIn(MIN, MAX) }

    fun moveBy(dyPx: Float, screenH: Int) {
        if (screenH <= 0) return
        fraction += dyPx / screenH
    }

    fun yPx(screenH: Int, tabH: Int): Int {
        val maxY = (screenH - tabH).coerceAtLeast(0)
        return (fraction * screenH).toInt().coerceIn(0, maxY)
    }

    companion object {
        const val MIN = 0.1f
        const val MAX = 0.9f
    }
}
