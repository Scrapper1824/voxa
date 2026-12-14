package app.voxa.dictation

import android.accessibilityservice.AccessibilityService
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.util.Log
import android.view.accessibility.AccessibilityNodeInfo
import app.voxa.dictation.core.AfterSet
import app.voxa.dictation.core.Insert

/** Inserts text into the field that was focused when recording started. Main thread only. */
class Inserter(private val service: AccessibilityService) {
    private var node: AccessibilityNodeInfo? = null
    /** The delayed SET_TEXT recheck, if one is waiting. */
    private var pending: Runnable? = null
    /** Ends the waiting insert (finish(false)) when [release] cancels its recheck. */
    private var abortPending: (() -> Unit)? = null
    private val main = Handler(Looper.getMainLooper())
    private val clipboard get() = service.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager

    /** Remembers the input-focused node. */
    fun capture(): Boolean {
        release()
        node = try { service.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) } catch (e: Exception) { null }
        return node != null
    }

    /**
     * Inserts [text] and reports on the main thread through [done]: true if it went into the field,
     * false if it was only copied to the clipboard. May finish asynchronously (~150 ms) when a field
     * accepts SET_TEXT but applies it later (Chrome, WebView).
     */
    fun insert(text: String, pressEnter: Boolean, done: (Boolean) -> Unit) {
        val n = node
        node = null
        var finished = false
        fun finish(ok: Boolean) {
            if (finished) return
            finished = true
            pending = null
            abortPending = null
            try {
                if (ok) {
                    if (pressEnter && Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                        n?.performAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.id)
                    }
                } else copy(text)
            } catch (e: Exception) {
                Log.w("Voxa", "insert finish failed", e)
            } finally {
                recycle(n)
                // always exactly once, or the controller would stay WORKING
                try { done(ok) } catch (e: Exception) { Log.w("Voxa", "insert callback failed", e) }
            }
        }
        try {
            if (n == null || !n.refresh()) { finish(false); return }
            if (text.isEmpty()) { finish(true); return }
            val original = n.text?.toString()
            val hint = n.isShowingHintText
            val selStart = n.textSelectionStart
            val selEnd = n.textSelectionEnd
            val plan = Insert.insertAt(original, selStart, selEnd, text, hint)
            val setOk = n.performAction(
                AccessibilityNodeInfo.ACTION_SET_TEXT,
                Bundle().apply {
                    putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, plan.newText)
                },
            )
            if (setOk) setCursor(n, plan.cursor)
            fun readNow(): String? { n.refresh(); return n.text?.toString() }
            fun pasteOrCopy() = finish(paste(n, text, original, selStart, selEnd, hint))
            when (Insert.afterSetText(setOk, original, readNow(), plan.newText, recheck = false)) {
                AfterSet.DONE -> finish(true)
                AfterSet.PASTE -> pasteOrCopy()
                AfterSet.RECHECK -> main.postDelayed(Runnable {
                    try {
                        when (Insert.afterSetText(setOk, original, readNow(), plan.newText, recheck = true)) {
                            AfterSet.PASTE -> pasteOrCopy()
                            else -> { setCursor(n, plan.cursor); finish(true) } // applied late: place cursor again
                        }
                    } catch (e: Exception) {
                        Log.w("Voxa", "insert recheck failed", e)
                        finish(false)
                    }
                }.also { pending = it; abortPending = { finish(false) } }, RECHECK_MS)
            }
        } catch (e: Exception) {
            Log.w("Voxa", "insert failed", e)
            finish(false)
        }
    }

    private fun setCursor(n: AccessibilityNodeInfo, at: Int) {
        n.performAction(
            AccessibilityNodeInfo.ACTION_SET_SELECTION,
            Bundle().apply {
                putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, at)
                putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, at)
            },
        )
    }

    /** Clipboard + ACTION_PASTE at the original selection, restoring the old clip after 600 ms. */
    private fun paste(n: AccessibilityNodeInfo, text: String, original: String?, selStart: Int, selEnd: Int, hint: Boolean): Boolean {
        val cur = if (hint || original == null) "" else original
        val before = if (selStart < 0) cur else cur.substring(0, selStart.coerceIn(0, cur.length))
        // Same leading-space rule as insertAt, applied to the pasted segment.
        val seg = Insert.insertAt(before, -1, -1, text, false).newText.substring(before.length)
        val cm = clipboard
        val prev = try { cm.primaryClip } catch (e: Exception) { null } // often null for background apps on 10+
        cm.setPrimaryClip(ClipData.newPlainText("Voxa", seg))
        if (selStart >= 0) {
            n.performAction(
                AccessibilityNodeInfo.ACTION_SET_SELECTION,
                Bundle().apply {
                    putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, selStart)
                    putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, selEnd)
                },
            )
        }
        val ok = n.performAction(AccessibilityNodeInfo.ACTION_PASTE)
        if (ok && prev != null) {
            main.postDelayed({
                try { cm.setPrimaryClip(prev) } catch (e: Exception) { Log.w("Voxa", "clip restore failed", e) }
            }, 600)
        }
        return ok
    }

    private fun copy(text: String) {
        try { clipboard.setPrimaryClip(ClipData.newPlainText("Voxa", text)) } catch (e: Exception) { Log.w("Voxa", "copy failed", e) }
    }

    fun release() {
        pending?.let { main.removeCallbacks(it) }
        // a cancelled recheck must still finish: copy the text, recycle the node, call done once
        abortPending?.invoke()
        pending = null
        abortPending = null
        recycle(node)
        node = null
    }

    @Suppress("DEPRECATION")
    private fun recycle(n: AccessibilityNodeInfo?) {
        if (n != null && Build.VERSION.SDK_INT < 33) try { n.recycle() } catch (_: Exception) {}
    }

    companion object {
        private const val RECHECK_MS = 150L
    }
}
