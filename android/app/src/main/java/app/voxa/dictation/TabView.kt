package app.voxa.dictation

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.view.View

/** Pink tab on the right edge, rounded on its left side. */
class TabView(ctx: Context) : View(ctx) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = 0xFFFF2E93.toInt() }
    private val path = Path()

    override fun onDraw(canvas: Canvas) {
        val r = 7f * resources.displayMetrics.density
        path.reset()
        path.addRoundRect(
            RectF(0f, 0f, width.toFloat(), height.toFloat()),
            floatArrayOf(r, r, 0f, 0f, 0f, 0f, r, r),
            Path.Direction.CW,
        )
        canvas.drawPath(path, paint)
    }
}
