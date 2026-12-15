package app.voxa.dictation

import android.accessibilityservice.AccessibilityService
import android.graphics.PixelFormat
import android.graphics.Rect
import android.os.Build
import android.util.Log
import android.view.Gravity
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.WindowManager
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityWindowInfo
import app.voxa.dictation.core.EdgeGesture
import app.voxa.dictation.core.FocusRules
import app.voxa.dictation.core.GestureEvent
import app.voxa.dictation.core.TabPosition

class VoxaAccessibilityService : AccessibilityService() {
    private lateinit var wm: WindowManager
    private lateinit var settings: Settings
    private lateinit var tabPos: TabPosition
    private var tab: TabView? = null
    private var tabParams: WindowManager.LayoutParams? = null
    private var tabShown = false
    private var pill: PillView? = null
    private var controller: DictationController? = null
    /** Screen y of the keyboard's top edge while an input-method window is visible. */
    private var imeTop: Int? = null

    private var gesture: EdgeGesture? = null
    private var lastRawY = 0f
    private var repositioned = false

    private val density get() = resources.displayMetrics.density
    private val tabW get() = (TAB_W_DP * density).toInt()
    private val tabH get() = (TAB_H_DP * density).toInt()
    private val screenH get() = resources.displayMetrics.heightPixels
    private val screenW get() = resources.displayMetrics.widthPixels

    override fun onServiceConnected() {
        super.onServiceConnected()
        wm = getSystemService(WINDOW_SERVICE) as WindowManager
        settings = Settings(this)
        tabPos = TabPosition(settings.tabY)
        val p = PillView(this) { imeTop }
        pill = p
        controller = DictationController(this, settings, p, Recorder(), Inserter(this), ::buzz)
        Log.d("Voxa", "accessibility service connected")
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        try {
            evaluateFocus()
        } catch (e: Exception) {
            Log.w("Voxa", "event handling failed", e)
        }
    }

    override fun onConfigurationChanged(newConfig: android.content.res.Configuration) {
        super.onConfigurationChanged(newConfig)
        try { relayoutTab(); pill?.relayout() } catch (e: Exception) { Log.w("Voxa", "relayout failed", e) }
    }

    override fun onInterrupt() {}

    override fun onDestroy() {
        controller?.shutdown()
        controller = null
        removeTab()
        super.onDestroy()
    }

    @Suppress("DEPRECATION")
    private fun evaluateFocus() {
        if (!::wm.isInitialized) return
        val node: AccessibilityNodeInfo? = findFocus(AccessibilityNodeInfo.FOCUS_INPUT)
        val imeWin = windows.firstOrNull { it.type == AccessibilityWindowInfo.TYPE_INPUT_METHOD }
        val ime = imeWin != null
        val newImeTop = imeWin?.let { w -> Rect().also { w.getBoundsInScreen(it) }.top }
        if (newImeTop != imeTop) {
            imeTop = newImeTop
            pill?.relayout()
        }
        val show = if (node == null) false else FocusRules.shouldShowTab(
            editable = node.isEditable,
            password = node.isPassword,
            imeVisible = ime,
            pkg = node.packageName?.toString(),
            ownTestField = node.viewIdResourceName == "app.voxa.dictation:id/try_field",
        )
        node?.recycle()
        // keep the tab alive while the user is mid-gesture
        if (show || gesture != null) showTab() else removeTab()
    }

    private fun showTab() {
        if (tabShown) { relayoutTab(); return }
        val v = TabView(this)
        val lp = WindowManager.LayoutParams(
            tabW, tabH,
            WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
            PixelFormat.TRANSLUCENT,
        ).apply {
            gravity = Gravity.END or Gravity.TOP
            x = 0
            y = tabY()
        }
        v.setOnTouchListener { _, e -> onTabTouch(e) }
        wm.addView(v, lp)
        tab = v
        tabParams = lp
        tabShown = true
    }

    private fun relayoutTab() {
        val lp = tabParams ?: return
        val v = tab ?: return
        val y = tabY()
        if (lp.y != y || lp.width != tabW || lp.height != tabH) {
            lp.y = y; lp.width = tabW; lp.height = tabH
            wm.updateViewLayout(v, lp)
        }
    }

    /** Displayed tab y: the stored fraction, clamped so the tab never covers the keyboard. */
    private fun tabY(): Int {
        val y = tabPos.yPx(screenH, tabH)
        val top = imeTop ?: return y
        return minOf(y, top - tabH).coerceAtLeast(0)
    }

    private fun removeTab() {
        // a removed window never delivers its UP/CANCEL, so end the gesture here
        val g = gesture
        gesture = null
        if (g?.recording == true) onGestureEvent(GestureEvent.Cancel)
        val v = tab ?: return
        try { wm.removeView(v) } catch (e: Exception) { Log.w("Voxa", "removeView failed", e) }
        tab = null
        tabParams = null
        tabShown = false
    }

    private fun onTabTouch(e: MotionEvent): Boolean {
        try {
            when (e.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    tab?.isPressed = true
                    gesture = EdgeGesture(density, screenW).also { it.down(e.rawX, e.rawY) }
                    lastRawY = e.rawY
                    repositioned = false
                }
                MotionEvent.ACTION_MOVE -> {
                    when (gesture?.move(e.rawX, e.rawY)) {
                        GestureEvent.Reposition -> {
                            tabPos.moveBy(e.rawY - lastRawY, screenH, tabH, imeTop)
                            lastRawY = e.rawY
                            repositioned = true
                            val lp = tabParams
                            val v = tab
                            if (lp != null && v != null) {
                                lp.y = tabY()
                                wm.updateViewLayout(v, lp)
                            }
                        }
                        GestureEvent.StartRecording -> onGestureEvent(GestureEvent.StartRecording)
                        else -> {}
                    }
                }
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                    tab?.isPressed = false
                    val ev = if (e.actionMasked == MotionEvent.ACTION_CANCEL) {
                        if (gesture?.recording == true) GestureEvent.Cancel else null
                    } else gesture?.up(e.rawX, e.rawY)
                    if (repositioned) settings.tabY = tabPos.fraction
                    gesture = null
                    if (ev != null) onGestureEvent(ev)
                    evaluateFocus()
                }
            }
        } catch (ex: Exception) {
            Log.w("Voxa", "touch handling failed", ex)
        }
        return true
    }

    fun onGestureEvent(e: GestureEvent) {
        try {
            controller?.onGesture(e)
        } catch (ex: Exception) {
            Log.w("Voxa", "gesture $e failed", ex)
        }
    }

    private fun buzz() {
        val c = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) HapticFeedbackConstants.CONFIRM
        else HapticFeedbackConstants.LONG_PRESS
        tab?.performHapticFeedback(c)
    }

    companion object {
        const val TAB_W_DP = 22f
        const val TAB_H_DP = 76f // 64 dp handle + 12 dp glow room
    }
}
