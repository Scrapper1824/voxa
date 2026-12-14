package app.voxa.dictation

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.PixelFormat
import android.graphics.RectF
import android.util.Log
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import kotlin.math.sin

enum class PillState { RECORDING, LOCKED, WORKING, ERROR }

/**
 * The waveform pill, its own TYPE_ACCESSIBILITY_OVERLAY window. Mirrors the desktop overlay:
 * 152×42, #111110, pink mic dot, 9 level bars scrolling left every 33 ms.
 * All methods must be called on the main thread.
 *
 * @param imeTop screen y of the keyboard's top edge, or null if unknown.
 */
class PillView(ctx: Context, private val imeTop: () -> Int?) : View(ctx) {
    var onStopTap: (() -> Unit)? = null

    private val wm = ctx.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private val d = resources.displayMetrics.density
    private var lp: WindowManager.LayoutParams? = null
    private var state = PillState.RECORDING
    private var message: String? = null
    private val lv = FloatArray(BARS)
    @Volatile private var latest = 0f
    private var t = 0

    private val bg = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = BG }
    private val dot = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = PINK }
    private val dotLine = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = BG; strokeWidth = 2.6f * d; strokeCap = Paint.Cap.ROUND
    }
    private val stopSq = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = INK }
    private val bar = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeWidth = 5f * d; strokeCap = Paint.Cap.ROUND }
    private val text = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = INK; textSize = 13f * d }
    private val rect = RectF()

    private val tick = object : Runnable {
        override fun run() {
            if (lp == null) return
            t++
            val v = when (state) {
                PillState.RECORDING, PillState.LOCKED -> latest
                PillState.WORKING -> 0.12f + 0.1f * sin(t * 0.3f)
                PillState.ERROR -> 0f
            }
            for (i in 0 until BARS - 1) lv[i] = lv[i + 1]
            lv[BARS - 1] = v
            if (alpha < 1f) alpha = minOf(1f, alpha + 0.34f)
            invalidate()
            if (state != PillState.ERROR) postDelayed(this, FRAME_MS)
        }
    }
    private val autoHide = Runnable { hide() }

    fun show(state: PillState, message: String? = null) {
        removeCallbacks(autoHide)
        val wasShown = lp != null
        if (!wasShown) { lv.fill(0f); latest = 0f; alpha = 0f }
        this.state = state
        this.message = if (state == PillState.ERROR) message else null
        try {
            val p = lp ?: WindowManager.LayoutParams(
                0, 0,
                WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
                0,
                PixelFormat.TRANSLUCENT,
            ).apply { gravity = Gravity.TOP or Gravity.CENTER_HORIZONTAL }
            layout(p)
            if (wasShown) wm.updateViewLayout(this, p) else wm.addView(this, p)
            lp = p
        } catch (e: Exception) {
            Log.w("Voxa", "pill show failed", e)
            detach()
            return
        }
        removeCallbacks(tick)
        if (state == PillState.ERROR) {
            alpha = 1f
            invalidate()
            postDelayed(autoHide, ERROR_MS)
        } else {
            post(tick)
        }
    }

    /** Thread-safe: the recorder calls this from its own thread. */
    fun level(v: Float) { latest = v.coerceIn(0f, 1f) }

    fun hide() {
        removeCallbacks(tick)
        removeCallbacks(autoHide)
        if (lp == null && !isAttachedToWindow) return
        detach()
    }

    /** Removes the window if it is attached (even half-set-up), then forgets the params. */
    private fun detach() {
        if (lp != null || isAttachedToWindow) {
            try { wm.removeView(this) } catch (e: Exception) { Log.w("Voxa", "pill removeView failed", e) }
        }
        lp = null
    }

    /** Re-place the pill, e.g. after the keyboard moved or the screen rotated. */
    fun relayout() {
        val p = lp ?: return
        layout(p)
        try {
            wm.updateViewLayout(this, p)
        } catch (e: Exception) {
            Log.w("Voxa", "pill relayout failed", e)
            removeCallbacks(tick); removeCallbacks(autoHide)
            detach()
        }
    }

    private fun layout(p: WindowManager.LayoutParams) {
        val dm = resources.displayMetrics
        val h = (H_DP * d).toInt()
        var w = (W_DP * d).toInt()
        val msg = message
        if (msg != null) {
            val need = (TEXT_X_DP * d + text.measureText(msg) + 18f * d).toInt()
            w = maxOf(w, need).coerceAtMost(dm.widthPixels - (16f * d).toInt())
        }
        val anchor = imeTop() ?: (dm.heightPixels - (300f * d).toInt())
        p.width = w
        p.height = h
        p.x = 0
        p.y = (anchor - (28f * d).toInt() - h).coerceAtLeast(0)
        var f = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
            WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
            WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS
        if (state != PillState.LOCKED) f = f or WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE
        p.flags = f
    }

    override fun onTouchEvent(e: MotionEvent): Boolean {
        if (state != PillState.LOCKED) return false
        if (e.actionMasked == MotionEvent.ACTION_UP) {
            performClick()
            onStopTap?.invoke()
        }
        return true
    }

    override fun performClick(): Boolean = super.performClick()

    override fun onDraw(c: Canvas) {
        val w = width.toFloat()
        val h = height.toFloat()
        rect.set(0f, 0f, w, h)
        c.drawRoundRect(rect, h / 2, h / 2, bg)
        val cy = h / 2
        // mic dot: 26 dp circle at x=12 dp
        val cx = 25f * d
        dot.color = if (state == PillState.ERROR) MUTE else PINK
        c.drawCircle(cx, cy, 13f * d, dot)
        if (state == PillState.LOCKED) {
            val s = 4.5f * d
            c.drawRoundRect(cx - s, cy - s, cx + s, cy + s, 1.5f * d, 1.5f * d, stopSq)
        } else {
            for (i in 0 until 5) {
                val x = (18f + i * 3.5f) * d
                val hh = DOT_HS[i] * d
                c.drawLine(x, cy - hh, x, cy + hh, dotLine)
            }
        }
        val msg = message
        if (state == PillState.ERROR && msg != null) {
            val fm = text.fontMetrics
            val avail = w - TEXT_X_DP * d - 14f * d
            val n = text.breakText(msg, true, avail, null)
            val shown = if (n < msg.length) msg.substring(0, maxOf(0, n - 1)) + "…" else msg
            c.drawText(shown, TEXT_X_DP * d, cy - (fm.ascent + fm.descent) / 2, text)
            return
        }
        bar.color = if (state == PillState.WORKING) GREY else PINK
        for (i in 0 until BARS) {
            // desktop: half-height 2 + lv*22, clipped by the pill; keep the round caps inside
            val bh = minOf((2f + lv[i] * 22f) * d, cy - 5f * d)
            val x = (58f + i * 10f) * d
            c.drawLine(x, cy - bh, x, cy + bh, bar)
        }
    }

    companion object {
        const val W_DP = 152f
        const val H_DP = 42f
        private const val TEXT_X_DP = 48f
        private const val BARS = 9
        private const val FRAME_MS = 33L
        private const val ERROR_MS = 2500L
        private val DOT_HS = floatArrayOf(4f, 8f, 11f, 7f, 3f)
        private const val PINK = 0xFFFF2E93.toInt()
        private const val BG = 0xFF111110.toInt()
        private const val INK = 0xFFF7F2F5.toInt()
        private const val MUTE = 0xFFA899A2.toInt()
        private const val GREY = 0xFF969691.toInt()
    }
}
