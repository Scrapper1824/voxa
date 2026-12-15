package app.voxa.dictation

import android.Manifest
import android.app.Activity
import android.app.AlertDialog
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Rect
import android.net.Uri
import android.os.Bundle
import android.provider.Settings as AndroidSettings
import android.text.InputType
import android.text.SpannableString
import android.text.Spanned
import android.text.TextPaint
import android.text.method.HideReturnsTransformationMethod
import android.text.method.LinkMovementMethod
import android.text.method.PasswordTransformationMethod
import android.text.style.ClickableSpan
import android.text.style.ForegroundColorSpan
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.Switch
import android.widget.TextView
import app.voxa.dictation.core.DictEntry
import app.voxa.dictation.core.Snippet
import app.voxa.dictation.core.Style
import app.voxa.dictation.ui.Palette
import app.voxa.dictation.ui.Ui
import app.voxa.dictation.ui.Ui.Companion.MATCH
import app.voxa.dictation.ui.Ui.Companion.WRAP

class SettingsActivity : Activity() {
    private lateinit var s: Settings
    private lateinit var ui: Ui
    private lateinit var scroll: ScrollView
    private lateinit var root: LinearLayout
    private lateinit var keyField: EditText

    // hero
    private lateinit var heroDot: View
    private lateinit var heroStatus: TextView

    // setup card
    private class SetupRow(val icon: ImageView, val fix: View)
    private lateinit var setupTitle: TextView
    private lateinit var setupSummary: View
    private lateinit var setupChevron: ImageView
    private lateinit var setupRows: LinearLayout
    private lateinit var micRow: SetupRow
    private lateinit var a11yRow: SetupRow
    private lateinit var keyRow: SetupRow
    private lateinit var restrictedNote: TextView
    private var setupOpen = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        s = Settings(this)
        ui = Ui(this)
        scroll = ScrollView(this).apply { setBackgroundColor(Palette.BG); isFillViewport = true }
        root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(ui.dp(16), ui.dp(16), ui.dp(16), ui.dp(32))
            // Hold initial focus here so no field (and no keyboard) is active on launch.
            isFocusable = true
            isFocusableInTouchMode = true
        }
        scroll.addView(root, ViewGroup.LayoutParams(MATCH, WRAP))
        // Insets go on an outer container, not on the ScrollView: padding the ScrollView and then
        // calling root.requestFocus() made it scroll by exactly the padding, cancelling the inset.
        val container = FrameLayout(this).apply { setBackgroundColor(Palette.BG) }
        container.addView(scroll, FrameLayout.LayoutParams(MATCH, MATCH))
        setContentView(container)
        // Edge-to-edge (forced on API 35): pad for system bars + IME so content clears the bars and
        // the ScrollView shrinks above the keyboard (it then scrolls the focused field into view).
        container.setOnApplyWindowInsetsListener { v, w ->
            if (android.os.Build.VERSION.SDK_INT >= 30) {
                val i = w.getInsets(android.view.WindowInsets.Type.systemBars() or android.view.WindowInsets.Type.ime())
                v.setPadding(i.left, i.top, i.right, i.bottom)
            } else {
                @Suppress("DEPRECATION")
                v.setPadding(w.systemWindowInsetLeft, w.systemWindowInsetTop, w.systemWindowInsetRight, w.systemWindowInsetBottom)
            }
            w
        }

        add(buildHero(), first = true)
        add(buildSetup())
        add(buildKey())
        add(buildLanguage())
        add(buildStyle())
        add(buildPairs("Dictionary", "Names and terms Voxa should always spell your way.", "heard as", "write as", false,
            s.dict.map { it.from to it.to }) { l -> s.dict = l.map { DictEntry(it.first, it.second) } })
        add(buildPairs("Snippets", "Say the trigger, get the full text.", "trigger", "text", true,
            s.snips.map { it.trigger to it.text }) { l -> s.snips = l.map { Snippet(it.first, it.second) } })
        add(buildTry())
        root.requestFocus()
        refreshChecklist()
    }

    override fun onResume() {
        super.onResume()
        refreshChecklist()
    }

    override fun onRequestPermissionsResult(code: Int, perms: Array<out String>, res: IntArray) {
        super.onRequestPermissionsResult(code, perms, res)
        refreshChecklist()
    }

    private fun add(v: View, first: Boolean = false) {
        root.addView(v, ui.lp(MATCH, WRAP, t = if (first) 0 else 12))
    }

    private fun openAppInfo() {
        startActivity(Intent(AndroidSettings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
    }

    // ---- hero ----
    private fun buildHero(): View {
        val hero = ui.column().apply {
            background = ui.heroBackground()
            setPadding(ui.dp(20), ui.dp(20), ui.dp(20), ui.dp(20))
        }
        val top = ui.row()
        top.addView(ImageView(this).apply {
            setImageResource(R.drawable.ic_voxa_mark)
            contentDescription = null
        }, ui.lp(ui.dp(40), ui.dp(40), r = 12))
        top.addView(ui.text("Voxa", 26f, Palette.INK, ui.bold))
        hero.addView(top)
        hero.addView(ui.text("Drag the pink tab out, hold, and talk.", 14f, Palette.HERO_TEXT), ui.lp(WRAP, WRAP, t = 12))

        val pill = ui.row().apply {
            background = ui.rounded(0x660B0A0B, 99f, Palette.CHIP_LINE, ui.dp(1))
            setPadding(ui.dp(12), ui.dp(6), ui.dp(14), ui.dp(6))
        }
        heroDot = View(this)
        pill.addView(heroDot, ui.lp(ui.dp(8), ui.dp(8), r = 8))
        heroStatus = ui.text("", 13f, Palette.INK, ui.medium)
        pill.addView(heroStatus)
        hero.addView(pill, ui.lp(WRAP, WRAP, t = 16))
        return hero
    }

    // ---- setup ----
    private fun buildSetup(): View {
        val card = ui.card()
        setupTitle = ui.sectionTitle("Setup")
        card.addView(setupTitle)

        setupChevron = ui.icon(R.drawable.ic_voxa_chevron, Palette.MUTE, 24)
        val summaryText = SpannableString("Setup complete ✓").apply {
            setSpan(ForegroundColorSpan(Palette.PINK), length - 1, length, Spanned.SPAN_EXCLUSIVE_EXCLUSIVE)
        }
        setupSummary = ui.row().apply {
            addView(ui.text(summaryText, 16f, Palette.INK, ui.medium), ui.lp(0, WRAP, 1f))
            addView(setupChevron)
            minimumHeight = ui.dp(32)
            background = ui.ripple(ui.rounded(Color.TRANSPARENT, 10f))
            isClickable = true
            setOnClickListener { setupOpen = !setupOpen; refreshChecklist() }
        }
        card.addView(setupSummary)

        setupRows = ui.column()
        card.addView(setupRows)
        micRow = setupRow("Microphone", "So Voxa can hear you.") {
            val prefs = getSharedPreferences("voxa_ui", MODE_PRIVATE)
            if (prefs.getBoolean("micAsked", false) && !shouldShowRequestPermissionRationale(Manifest.permission.RECORD_AUDIO)) {
                openAppInfo()
            } else {
                prefs.edit().putBoolean("micAsked", true).apply()
                requestPermissions(arrayOf(Manifest.permission.RECORD_AUDIO), 1)
            }
        }
        a11yRow = setupRow("Accessibility", "Shows the tab and types into the field.") {
            startActivity(Intent(AndroidSettings.ACTION_ACCESSIBILITY_SETTINGS))
        }
        restrictedNote = ui.text(restrictedText(), 13f, Palette.MUTE).apply {
            movementMethod = LinkMovementMethod.getInstance()
            highlightColor = Color.TRANSPARENT
        }
        setupRows.addView(restrictedNote, ui.lp(MATCH, WRAP, l = 36, t = 2, b = 4))
        keyRow = setupRow("Groq key", "Free, takes a minute.") { focusKey() }
        return card
    }

    private fun restrictedText(): SpannableString {
        val link = "App info"
        val t = SpannableString("Greyed out? Open $link → ⋮ → Allow restricted settings, then try again.")
        val at = t.indexOf(link)
        t.setSpan(object : ClickableSpan() {
            override fun onClick(widget: View) = openAppInfo()
            override fun updateDrawState(ds: TextPaint) {
                ds.color = Palette.PINK
                ds.isUnderlineText = false
                ds.isFakeBoldText = true
            }
        }, at, at + link.length, Spanned.SPAN_EXCLUSIVE_EXCLUSIVE)
        return t
    }

    private fun setupRow(label: String, hint: String, fix: () -> Unit): SetupRow {
        val row = ui.row().apply { minimumHeight = ui.dp(56) }
        val icon = ImageView(this).apply { scaleType = ImageView.ScaleType.CENTER_INSIDE }
        row.addView(icon, ui.lp(ui.dp(24), ui.dp(24), r = 12))
        val texts = ui.column()
        texts.addView(ui.text(label, 16f, Palette.INK, ui.medium))
        texts.addView(ui.text(hint, 13f, Palette.MUTE).apply { maxLines = 1; ellipsize = android.text.TextUtils.TruncateAt.END })
        row.addView(texts, ui.lp(0, WRAP, 1f))
        val b = ui.pillButton("Fix", fix)
        row.addView(b, ui.lp(WRAP, ui.dp(36), l = 8))
        setupRows.addView(row, ui.lp(MATCH, WRAP, t = 4))
        return SetupRow(icon, b)
    }

    private fun focusKey() {
        keyField.requestFocus()
        scroll.post {
            val r = Rect()
            keyField.getDrawingRect(r)
            root.offsetDescendantRectToMyCoords(keyField, r)
            scroll.smoothScrollTo(0, (r.top - ui.dp(120)).coerceAtLeast(0))
        }
        getSystemService(InputMethodManager::class.java)?.showSoftInput(keyField, InputMethodManager.SHOW_IMPLICIT)
    }

    private fun accessibilityEnabled(): Boolean {
        val enabled = AndroidSettings.Secure.getString(contentResolver, AndroidSettings.Secure.ENABLED_ACCESSIBILITY_SERVICES)
            ?: return false
        val cn = ComponentName(this, VoxaAccessibilityService::class.java)
        val full = cn.flattenToString()
        val short = cn.flattenToShortString()
        return enabled.split(':').any { it.equals(full, true) || it.equals(short, true) }
    }

    private fun refreshChecklist() {
        fun set(r: SetupRow, ok: Boolean) {
            if (ok) {
                r.icon.background = ui.oval(Palette.PINK)
                r.icon.setImageResource(R.drawable.ic_voxa_check)
                r.icon.imageTintList = android.content.res.ColorStateList.valueOf(Color.WHITE)
                r.icon.setPadding(ui.dp(4), ui.dp(4), ui.dp(4), ui.dp(4))
            } else {
                r.icon.background = ui.oval(Color.TRANSPARENT, Palette.MUTE, ui.dp(2))
                r.icon.setImageDrawable(null)
            }
            r.fix.visibility = if (ok) View.GONE else View.VISIBLE
        }
        val mic = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        val a11y = accessibilityEnabled()
        val key = s.keyValid()
        set(micRow, mic)
        set(a11yRow, a11y)
        set(keyRow, key)
        restrictedNote.visibility = if (a11y) View.GONE else View.VISIBLE

        val done = listOf(mic, a11y, key).count { it }
        val all = done == 3
        setupTitle.visibility = if (all) View.GONE else View.VISIBLE
        setupSummary.visibility = if (all) View.VISIBLE else View.GONE
        setupRows.visibility = if (!all || setupOpen) View.VISIBLE else View.GONE
        setupChevron.rotation = if (setupOpen) 180f else 0f

        heroDot.background = ui.oval(if (all) Palette.PINK else Palette.MUTE)
        heroStatus.text = if (all) "Ready" else "Finish setup ($done of 3)"
    }

    // ---- Groq key ----
    private fun buildKey(): View {
        val card = ui.card()
        card.addView(ui.sectionTitle("Groq key"))
        card.addView(ui.helper("Voxa transcribes with Groq's free Whisper API. The key stays on this phone."))

        keyField = ui.input("gsk_…", s.groqKey).apply {
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
            maxLines = 1
            setPadding(ui.dp(14), ui.dp(12), ui.dp(52), ui.dp(12))
            // Must be the last thing set: setSingleLine()/inputType changes can reset it.
            transformationMethod = PasswordTransformationMethod.getInstance()
        }
        ui.onChange(keyField) { s.groqKey = keyField.text.toString().trim(); refreshChecklist() }

        var shown = false
        lateinit var eye: ImageView
        eye = ui.iconButton(R.drawable.ic_voxa_eye, Palette.MUTE, 48, 13, "Show key") {
            shown = !shown
            val sel = keyField.selectionEnd
            keyField.transformationMethod =
                if (shown) HideReturnsTransformationMethod.getInstance() else PasswordTransformationMethod.getInstance()
            keyField.setSelection(sel.coerceIn(0, keyField.length()))
            eye.setImageResource(if (shown) R.drawable.ic_voxa_eye_off else R.drawable.ic_voxa_eye)
            eye.contentDescription = if (shown) "Hide key" else "Show key"
        }
        val box = FrameLayout(this)
        box.addView(keyField, FrameLayout.LayoutParams(MATCH, WRAP))
        box.addView(eye, FrameLayout.LayoutParams(ui.dp(48), ui.dp(48), Gravity.END or Gravity.CENTER_VERTICAL))
        card.addView(box, ui.lp(MATCH, WRAP, t = 12))

        card.addView(ui.textButton("Get a free key →") {
            startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://console.groq.com/keys")))
        }, ui.lp(WRAP, WRAP, l = -4, t = 6, b = -6))
        return card
    }

    // ---- language ----
    private val langs = listOf(
        "en" to "English", "es" to "Spanish", "fr" to "French", "de" to "German", "pt" to "Portuguese",
        "ko" to "Korean", "ja" to "Japanese", "zh" to "Chinese", "auto" to "Auto-detect",
    )

    private fun buildLanguage(): View {
        val card = ui.card()
        card.addView(ui.sectionTitle("Language"))
        card.addView(ui.helper("The language you'll mostly speak."))
        fun name() = (langs.firstOrNull { it.first == s.lang } ?: langs[0]).second
        val field = ui.text(name(), 16f, Palette.INK).apply {
            background = ui.ripple(ui.inputBackground())
            gravity = Gravity.CENTER_VERTICAL
            minHeight = ui.dp(48)
            setPadding(ui.dp(14), ui.dp(12), ui.dp(12), ui.dp(12))
            val chev = getDrawable(R.drawable.ic_voxa_chevron)!!.mutate().apply { setTint(Palette.MUTE) }
            setCompoundDrawablesRelativeWithIntrinsicBounds(null, null, chev, null)
            isClickable = true
            isFocusable = true
        }
        field.setOnClickListener {
            val cur = langs.indexOfFirst { it.first == s.lang }.coerceAtLeast(0)
            val d = AlertDialog.Builder(this)
                .setTitle("Language")
                .setSingleChoiceItems(langs.map { it.second }.toTypedArray(), cur) { dlg, which ->
                    s.lang = langs[which].first
                    field.text = langs[which].second
                    dlg.dismiss()
                }
                .setNegativeButton("Cancel", null)
                .create()
            d.window?.setBackgroundDrawable(ui.rounded(Palette.CARD, 16f, Palette.LINE, ui.dp(1)))
            d.show()
        }
        card.addView(field, ui.lp(MATCH, WRAP, t = 12))
        return card
    }

    // ---- style ----
    private fun buildStyle(): View {
        val card = ui.card()
        card.addView(ui.sectionTitle("Style"))
        card.addView(ui.helper("How Voxa tidies up what you said."))

        val customBox = ui.column()
        val tiles = mutableListOf<Pair<Style, View>>()
        fun paint() {
            tiles.forEach { (st, v) -> v.isSelected = st == s.style }
            customBox.visibility = if (s.style == Style.CUSTOM) View.VISIBLE else View.GONE
        }

        val grid = ui.column()
        Style.entries.chunked(2).forEachIndexed { i, pair ->
            val line = ui.row().apply { gravity = Gravity.TOP }
            pair.forEachIndexed { j, st ->
                val tile = ui.column().apply {
                    setPadding(ui.dp(14), ui.dp(12), ui.dp(14), ui.dp(14))
                    minimumHeight = ui.dp(96)
                    background = ui.ripple(android.graphics.drawable.StateListDrawable().apply {
                        addState(intArrayOf(android.R.attr.state_selected), ui.rounded(Palette.PINK_TINT, 14f, Palette.PINK, ui.dp(2)))
                        addState(intArrayOf(), ui.rounded(Palette.PLANE, 14f, Palette.LINE, ui.dp(1)))
                    })
                    isClickable = true
                    isFocusable = true
                    addView(ui.text(st.label, 16f, Palette.INK, ui.bold))
                    addView(ui.text(st.desc, 13f, Palette.MUTE), ui.lp(MATCH, WRAP, t = 4))
                    setOnClickListener { s.style = st; paint() }
                }
                tiles += st to tile
                line.addView(tile, ui.lp(0, MATCH, 1f, l = if (j == 0) 0 else 5, r = if (j == 0) 5 else 0))
            }
            // Odd count: keep the last tile half-width.
            if (pair.size == 1) line.addView(View(this), ui.lp(0, 0, 1f, l = 5))
            grid.addView(line, ui.lp(MATCH, WRAP, t = if (i == 0) 0 else 10))
        }
        card.addView(grid, ui.lp(MATCH, WRAP, t = 14))

        customBox.addView(ui.text("Your instructions", 14f, Palette.MUTE, ui.medium))
        val custom = ui.input("Describe how to write", s.custom, multi = true)
        ui.onChange(custom) { s.custom = custom.text.toString() }
        customBox.addView(custom, ui.lp(MATCH, WRAP, t = 6))
        card.addView(customBox, ui.lp(MATCH, WRAP, t = 14))
        paint()

        card.addView(View(this).apply { setBackgroundColor(Palette.LINE) }, ui.lp(MATCH, ui.dp(1), t = 16, b = 4))
        val sw = Switch(this).apply {
            isChecked = s.aiClean
            val states = arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf())
            thumbTintList = android.content.res.ColorStateList(states, intArrayOf(Palette.PINK, Palette.MUTE))
            trackTintList = android.content.res.ColorStateList(states, intArrayOf(0x80FF2E93.toInt(), Palette.LINE))
            setOnCheckedChangeListener { _, on -> s.aiClean = on }
        }
        val swRow = ui.row().apply {
            setPadding(0, ui.dp(8), 0, 0)
            val t = ui.column()
            t.addView(ui.text("AI clean-up", 16f, Palette.INK, ui.medium))
            t.addView(ui.text("Fix punctuation and mis-hearings with AI.", 13f, Palette.MUTE))
            addView(t, ui.lp(0, WRAP, 1f))
            addView(sw, ui.lp(WRAP, WRAP, l = 12))
            setOnClickListener { sw.toggle() }
        }
        card.addView(swRow, ui.lp(MATCH, WRAP))
        return card
    }

    // ---- dictionary / snippets ----
    private fun buildPairs(
        title: String, helper: String, h1: String, h2: String, multi: Boolean,
        initial: List<Pair<String, String>>, save: (List<Pair<String, String>>) -> Unit,
    ): View {
        val card = ui.card()
        card.addView(ui.sectionTitle(title))
        card.addView(ui.helper(helper))

        val box = ui.column()
        val rows = mutableListOf<Triple<View, EditText, EditText>>()
        fun collect() = rows.map { it.second.text.toString() to it.third.text.toString() }.filter { it.first.isNotBlank() }
        fun addRow(a: String, b: String) {
            val row = ui.row().apply {
                background = ui.rounded(Palette.PLANE, 12f, Palette.LINE, ui.dp(1))
                setPadding(ui.dp(4), ui.dp(4), 0, ui.dp(4))
            }
            val e1 = ui.inlineInput(h1, a)
            val e2 = ui.inlineInput(h2, b, multi)
            ui.onChange(e1) { save(collect()) }
            ui.onChange(e2) { save(collect()) }
            row.addView(e1, ui.lp(0, WRAP, 1f))
            row.addView(ui.icon(R.drawable.ic_voxa_arrow, Palette.MUTE, 16), ui.lp(ui.dp(16), ui.dp(16), l = 2, r = 2))
            row.addView(e2, ui.lp(0, WRAP, 1.4f))
            lateinit var entry: Triple<View, EditText, EditText>
            row.addView(ui.iconButton(R.drawable.ic_voxa_close, Palette.MUTE, 40, 12, "Remove") {
                box.removeView(row)
                rows.remove(entry)
                save(collect())
            })
            entry = Triple(row, e1, e2)
            rows += entry
            box.addView(row, ui.lp(MATCH, WRAP, t = 8))
        }
        initial.forEach { addRow(it.first, it.second) }
        card.addView(box, ui.lp(MATCH, WRAP, t = 4))

        val addRowView = ui.row()
        val n1 = ui.input(h1, "")
        val n2 = ui.input(h2, "", multi).apply { if (multi) { minLines = 1; maxLines = 3; gravity = Gravity.CENTER_VERTICAL or Gravity.START } }
        addRowView.addView(n1, ui.lp(0, WRAP, 1f))
        addRowView.addView(n2, ui.lp(0, WRAP, 1.4f, l = 8))
        addRowView.addView(ui.pillButton("Add") {
            if (n1.text.isNotBlank()) {
                addRow(n1.text.toString(), n2.text.toString())
                n1.setText(""); n2.setText("")
                save(collect())
            }
        }, ui.lp(WRAP, ui.dp(36), l = 8))
        card.addView(addRowView, ui.lp(MATCH, WRAP, t = 12))
        return card
    }

    // ---- try it ----
    private fun buildTry(): View {
        val card = ui.card()
        card.addView(ui.sectionTitle("Try it here"))
        val t = ui.input("Tap here, then drag the pink tab out", "", multi = true).apply {
            id = R.id.try_field
            minLines = 4
        }
        card.addView(t, ui.lp(MATCH, WRAP, t = 12))
        return card
    }
}
