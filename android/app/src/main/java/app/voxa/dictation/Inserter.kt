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
import app.voxa.dictation.core.Insert

/** Inserts text into the field that was focused when recording started. Main thread only. */
class Inserter(private val service: AccessibilityService) {
    private var node: AccessibilityNodeInfo? = null
    private val main = Handler(Looper.getMainLooper())
    private val clipboard get() = service.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager

    /** Remembers the input-focused node. */
    fun capture(): Boolean {
        release()
        node = try { service.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) } catch (e: Exception) { null }
        return node != null
    }

    /** @return true if the text went into the field; false if it was only copied to the clipboard. */
    fun insert(text: String, pressEnter: Boolean): Boolean {
        val n = node
        node = null
        try {
            if (n == null || !n.refresh()) {
                copy(text)
                return false
            }
            if (text.isNotEmpty()) {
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
                if (setOk) {
                    n.performAction(
                        AccessibilityNodeInfo.ACTION_SET_SELECTION,
                        Bundle().apply {
                            putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, plan.cursor)
                            putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, plan.cursor)
                        },
                    )
                }
                n.refresh()
                val now = n.text?.toString()
                // Paste only if SET_TEXT failed or the field still holds its old text, so a field that
                // reformats what it was given (e.g. a length filter) doesn't get the text twice.
                if (now != plan.newText && (!setOk || now == original)) {
                    if (!paste(n, text, original, selStart, selEnd, hint)) {
                        copy(text)
                        return false
                    }
                }
            }
            if (pressEnter && Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                n.performAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.id)
            }
            return true
        } catch (e: Exception) {
            Log.w("Voxa", "insert failed", e)
            copy(text)
            return false
        } finally {
            recycle(n)
        }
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
        recycle(node)
        node = null
    }

    @Suppress("DEPRECATION")
    private fun recycle(n: AccessibilityNodeInfo?) {
        if (n != null && Build.VERSION.SDK_INT < 33) try { n.recycle() } catch (_: Exception) {}
    }
}
