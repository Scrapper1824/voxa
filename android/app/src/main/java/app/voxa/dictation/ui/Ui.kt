package app.voxa.dictation.ui

import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.RippleDrawable
import android.graphics.drawable.StateListDrawable
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.widget.EditText
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView

/** Colours shared with the desktop app (index.html :root and .console). */
object Palette {
    val BG = Color.parseColor("#0b0a0b")
    val CARD = Color.parseColor("#181318")
    val PLANE = Color.parseColor("#151115")
    val LINE = Color.parseColor("#2e2230")
    val INK = Color.parseColor("#f7f2f5")
    val MUTE = Color.parseColor("#a899a2")
    val PINK = Color.parseColor("#ff2e93")
    val PINK_TINT = Color.parseColor("#2b1424")
    val CHIP_LINE = Color.parseColor("#5a3350")
    val HERO_TEXT = Color.parseColor("#e0cfd9")
    val HERO_LINE = Color.parseColor("#4a1d38")
    val HERO_STOPS = intArrayOf(Color.parseColor("#3d1029"), Color.parseColor("#170b13"), Color.parseColor("#0b0a0b"))
    const val RIPPLE = 0x33FF2E93
    const val RIPPLE_LIGHT = 0x33FFFFFF
}

/** Small builders for the platform-View settings screen. No androidx, no XML layouts. */
class Ui(private val c: Context) {
    private val density = c.resources.displayMetrics.density

    fun dp(v: Int): Int = (v * density + 0.5f).toInt()
    fun dpf(v: Float): Float = v * density

    val medium: Typeface = Typeface.create("sans-serif-medium", Typeface.NORMAL)
    val bold: Typeface = Typeface.DEFAULT_BOLD

    // ---- drawables ----
    fun rounded(fill: Int, radiusDp: Float, stroke: Int = 0, strokePx: Int = 0) = GradientDrawable().apply {
        shape = GradientDrawable.RECTANGLE
        cornerRadius = dpf(radiusDp)
        setColor(fill)
        if (strokePx > 0) setStroke(strokePx, stroke)
    }

    fun oval(fill: Int, stroke: Int = 0, strokePx: Int = 0) = GradientDrawable().apply {
        shape = GradientDrawable.OVAL
        setColor(fill)
        if (strokePx > 0) setStroke(strokePx, stroke)
    }

    /** Bounded ripple, clipped to [content]'s shape. */
    fun ripple(content: Drawable, color: Int = Palette.RIPPLE) =
        RippleDrawable(ColorStateList.valueOf(color), content, null)

    /** Unbounded circular ripple for icon buttons. */
    fun borderlessRipple(color: Int = Palette.RIPPLE_LIGHT) = RippleDrawable(ColorStateList.valueOf(color), null, null)

    fun heroBackground() = GradientDrawable().apply {
        shape = GradientDrawable.RECTANGLE
        gradientType = GradientDrawable.RADIAL_GRADIENT
        colors = Palette.HERO_STOPS
        setGradientCenter(0f, 0f)
        gradientRadius = dpf(420f)
        cornerRadius = dpf(20f)
        setStroke(dp(1), Palette.HERO_LINE)
    }

    /** Input outline: line border, pink when focused. */
    fun inputBackground(fill: Int = Palette.BG, radiusDp: Float = 10f) = StateListDrawable().apply {
        addState(intArrayOf(android.R.attr.state_focused), rounded(fill, radiusDp, Palette.PINK, maxOf(dp(1), (1.5f * density).toInt())))
        addState(intArrayOf(), rounded(fill, radiusDp, Palette.LINE, dp(1)))
    }

    // ---- views ----
    fun text(t: CharSequence, sizeSp: Float, color: Int, face: Typeface? = null) = TextView(c).apply {
        text = t
        textSize = sizeSp
        setTextColor(color)
        if (face != null) typeface = face
        setLineSpacing(0f, 1.15f)
    }

    fun card(): LinearLayout = LinearLayout(c).apply {
        orientation = LinearLayout.VERTICAL
        background = rounded(Palette.CARD, 16f, Palette.LINE, dp(1))
        setPadding(dp(16), dp(16), dp(16), dp(16))
    }

    fun sectionTitle(t: String) = text(t.uppercase(), 13f, Palette.MUTE, medium).apply {
        letterSpacing = 0.1f
    }

    fun helper(t: String) = text(t, 14f, Palette.MUTE).apply { setPadding(0, dp(4), 0, 0) }

    fun input(hint: String, value: String, multi: Boolean = false) = EditText(c).apply {
        setText(value)
        this.hint = hint
        setTextColor(Palette.INK)
        setHintTextColor(Palette.MUTE)
        textSize = 16f
        background = inputBackground()
        setPadding(dp(14), dp(12), dp(14), dp(12))
        minHeight = dp(48)
        if (multi) {
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
            minLines = 3
            gravity = Gravity.TOP or Gravity.START
        } else {
            inputType = InputType.TYPE_CLASS_TEXT
            setSingleLine()
            gravity = Gravity.CENTER_VERTICAL or Gravity.START
        }
    }

    /** Borderless field used inside a row card; shows an outline only while focused. */
    fun inlineInput(hint: String, value: String, multi: Boolean = false) = EditText(c).apply {
        setText(value)
        this.hint = hint
        setTextColor(Palette.INK)
        setHintTextColor(Palette.MUTE)
        textSize = 15f
        background = StateListDrawable().apply {
            addState(intArrayOf(android.R.attr.state_focused), rounded(Palette.BG, 8f, Palette.PINK, dp(1)))
            addState(intArrayOf(), rounded(Color.TRANSPARENT, 8f))
        }
        setPadding(dp(10), dp(8), dp(10), dp(8))
        minHeight = dp(40)
        if (multi) {
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
            setSingleLine(false)
            maxLines = 3
        } else {
            inputType = InputType.TYPE_CLASS_TEXT
            setSingleLine()
        }
        gravity = Gravity.CENTER_VERTICAL or Gravity.START
    }

    /** Pink, fully rounded, 36 dp tall action button. */
    fun pillButton(t: String, onClick: () -> Unit) = TextView(c).apply {
        text = t
        textSize = 14f
        typeface = medium
        setTextColor(Color.WHITE)
        gravity = Gravity.CENTER
        minHeight = dp(36)
        minimumHeight = dp(36)
        setPadding(dp(16), 0, dp(16), 0)
        background = ripple(rounded(Palette.PINK, 18f), Palette.RIPPLE_LIGHT)
        isClickable = true
        isFocusable = true
        setOnClickListener { onClick() }
    }

    /** Pink text link with a soft ripple. */
    fun textButton(t: String, onClick: () -> Unit) = TextView(c).apply {
        text = t
        textSize = 14f
        typeface = medium
        setTextColor(Palette.PINK)
        setPadding(dp(4), dp(8), dp(4), dp(8))
        background = ripple(rounded(Color.TRANSPARENT, 8f))
        isClickable = true
        isFocusable = true
        setOnClickListener { onClick() }
    }

    fun icon(res: Int, tint: Int, sizeDp: Int, padDp: Int = 0) = ImageView(c).apply {
        setImageResource(res)
        imageTintList = ColorStateList.valueOf(tint)
        scaleType = ImageView.ScaleType.FIT_CENTER
        setPadding(dp(padDp), dp(padDp), dp(padDp), dp(padDp))
        layoutParams = LinearLayout.LayoutParams(dp(sizeDp), dp(sizeDp))
    }

    /** Round icon-only button with an unbounded ripple. */
    fun iconButton(res: Int, tint: Int, sizeDp: Int, padDp: Int, label: String, onClick: () -> Unit) =
        icon(res, tint, sizeDp, padDp).apply {
            background = borderlessRipple()
            contentDescription = label
            isClickable = true
            isFocusable = true
            setOnClickListener { onClick() }
        }

    fun row(): LinearLayout = LinearLayout(c).apply {
        orientation = LinearLayout.HORIZONTAL
        gravity = Gravity.CENTER_VERTICAL
    }

    fun column(): LinearLayout = LinearLayout(c).apply { orientation = LinearLayout.VERTICAL }

    fun lp(w: Int, h: Int, weight: Float = 0f, l: Int = 0, t: Int = 0, r: Int = 0, b: Int = 0) =
        LinearLayout.LayoutParams(w, h, weight).apply { setMargins(dp(l), dp(t), dp(r), dp(b)) }

    fun onChange(e: EditText, f: () -> Unit) {
        e.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(a: CharSequence?, b: Int, c: Int, d: Int) {}
            override fun onTextChanged(a: CharSequence?, b: Int, c: Int, d: Int) {}
            override fun afterTextChanged(x: Editable?) = f()
        })
    }

    companion object {
        const val MATCH = LinearLayout.LayoutParams.MATCH_PARENT
        const val WRAP = LinearLayout.LayoutParams.WRAP_CONTENT
    }
}
