package app.voxa.dictation

import android.animation.ValueAnimator
import android.content.Context
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Rect
import android.graphics.RectF
import android.graphics.Shader
import android.view.View

/**
 * Edge handle: a floating gradient pill on the right of a transparent touch window.
 * Pressing widens the pill and strengthens its glow.
 */
class TabView(ctx: Context) : View(ctx) {
    private val d = resources.displayMetrics.density
    private val fillPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val strokePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeWidth = 1f * d
        color = 0x59FFFFFF
    }
    private val gripPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        strokeWidth = 1f * d
        strokeCap = Paint.Cap.ROUND
        color = 0xB3FFFFFF.toInt()
    }
    private val rect = RectF()
    private var handleW = REST_W_DP * d
    private var anim: ValueAnimator? = null

    init {
        // setShadowLayer needs a software layer for non-text drawing on older APIs.
        setLayerType(LAYER_TYPE_SOFTWARE, null)
        fillPaint.setShadowLayer(GLOW_R_DP * d, 0f, 0f, GLOW_REST)
    }

    override fun setPressed(pressed: Boolean) {
        val was = isPressed
        super.setPressed(pressed)
        if (was == pressed) return
        val from = handleW
        val to = (if (pressed) PRESSED_W_DP else REST_W_DP) * d
        fillPaint.setShadowLayer(GLOW_R_DP * d, 0f, 0f, if (pressed) GLOW_PRESSED else GLOW_REST)
        anim?.cancel()
        anim = ValueAnimator.ofFloat(from, to).apply {
            duration = 120
            addUpdateListener { handleW = it.animatedValue as Float; invalidate() }
            start()
        }
    }

    override fun onLayout(changed: Boolean, left: Int, top: Int, right: Int, bottom: Int) {
        super.onLayout(changed, left, top, right, bottom)
        // Keep the system back gesture from claiming a drag that starts on the tab (API 29+).
        if (android.os.Build.VERSION.SDK_INT >= 29) {
            systemGestureExclusionRects = listOf(Rect(0, 0, right - left, bottom - top))
        }
    }

    override fun onDetachedFromWindow() {
        anim?.cancel()
        super.onDetachedFromWindow()
    }

    override fun onDraw(canvas: Canvas) {
        val h = HANDLE_H_DP * d
        val right = width - INSET_DP * d
        val left = right - handleW
        val top = (height - h) / 2f
        rect.set(left, top, right, top + h)
        fillPaint.shader = LinearGradient(0f, rect.top, 0f, rect.bottom, 0xFFFF5AA9.toInt(), 0xFFE0157A.toInt(), Shader.TileMode.CLAMP)
        val r = handleW / 2f
        canvas.drawRoundRect(rect, r, r, fillPaint)
        // outline drawn inside the pill
        val half = strokePaint.strokeWidth / 2f
        rect.inset(half, half)
        canvas.drawRoundRect(rect, r - half, r - half, strokePaint)
        // grip lines
        val cx = (left + right) / 2f
        val cy = top + h / 2f
        val len = GRIP_LEN_DP * d
        for (i in -1..1) {
            val y = cy + i * GRIP_GAP_DP * d
            canvas.drawLine(cx - len / 2f, y, cx + len / 2f, y, gripPaint)
        }
    }

    companion object {
        const val REST_W_DP = 6f
        const val PRESSED_W_DP = 8f
        const val HANDLE_H_DP = 64f
        const val INSET_DP = 3f
        const val GLOW_R_DP = 6f
        const val GRIP_LEN_DP = 2f
        const val GRIP_GAP_DP = 3f
        private const val GLOW_REST = 0x66FF2E93
        private const val GLOW_PRESSED = 0x99FF2E93.toInt()
    }
}
