package app.voxa.dictation

import android.accessibilityservice.AccessibilityService
import android.graphics.PixelFormat
import android.util.Log
import android.view.Gravity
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
        try { relayoutTab() } catch (e: Exception) { Log.w("Voxa", "relayout failed", e) }
    }

    override fun onInterrupt() {}

    override fun onDestroy() {
        removeTab()
        super.onDestroy()
    }

    @Suppress("DEPRECATION")
    private fun evaluateFocus() {
        if (!::wm.isInitialized) return
        val node: AccessibilityNodeInfo? = findFocus(AccessibilityNodeInfo.FOCUS_INPUT)
        val ime = windows.any { it.type == AccessibilityWindowInfo.TYPE_INPUT_METHOD }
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
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            PixelFormat.TRANSLUCENT,
        ).apply {
            gravity = Gravity.END or Gravity.TOP
            x = 0
            y = tabPos.yPx(screenH, tabH)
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
        val y = tabPos.yPx(screenH, tabH)
        if (lp.y != y || lp.width != tabW || lp.height != tabH) {
            lp.y = y; lp.width = tabW; lp.height = tabH
            wm.updateViewLayout(v, lp)
        }
    }

    private fun removeTab() {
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
                    gesture = EdgeGesture(density, screenW).also { it.down(e.rawX, e.rawY) }
                    lastRawY = e.rawY
                    repositioned = false
                }
                MotionEvent.ACTION_MOVE -> {
                    when (gesture?.move(e.rawX, e.rawY)) {
                        GestureEvent.Reposition -> {
                            tabPos.moveBy(e.rawY - lastRawY, screenH)
                            lastRawY = e.rawY
                            repositioned = true
                            val lp = tabParams
                            val v = tab
                            if (lp != null && v != null) {
                                lp.y = tabPos.yPx(screenH, tabH)
                                wm.updateViewLayout(v, lp)
                            }
                        }
                        GestureEvent.StartRecording -> onGestureEvent(GestureEvent.StartRecording)
                        else -> {}
                    }
                }
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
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

    /** Task 5 replaces this body with the recording flow. */
    fun onGestureEvent(e: GestureEvent) {
        Log.d("Voxa", "gesture $e")
    }

    companion object {
        const val TAB_W_DP = 14f
        const val TAB_H_DP = 72f
    }
}
