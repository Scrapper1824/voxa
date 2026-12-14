package app.voxa.dictation.core

class TabPosition(initial: Float) {
    var fraction: Float = initial.coerceIn(MIN, MAX)
        set(v) { field = v.coerceIn(MIN, MAX) }

    fun moveBy(dyPx: Float, screenH: Int) {
        if (screenH <= 0) return
        fraction += dyPx / screenH
    }

    /** Like [moveBy], but never lets the stored fraction sit below the IME-clamped (shown) position. */
    fun moveBy(dyPx: Float, screenH: Int, tabH: Int, imeTop: Int?) {
        moveBy(dyPx, screenH)
        if (screenH <= 0 || imeTop == null) return
        val shown = minOf(yPx(screenH, tabH), imeTop - tabH).coerceAtLeast(0)
        if (shown < yPx(screenH, tabH)) fraction = shown.toFloat() / screenH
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
