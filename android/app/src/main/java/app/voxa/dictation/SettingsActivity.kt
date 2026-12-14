package app.voxa.dictation

import android.Manifest
import android.app.Activity
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.net.Uri
import android.os.Bundle
import android.provider.Settings as AndroidSettings
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.AdapterView
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.RadioButton
import android.widget.RadioGroup
import android.widget.ScrollView
import android.widget.Spinner
import android.widget.Switch
import android.widget.TextView
import app.voxa.dictation.core.DictEntry
import app.voxa.dictation.core.Snippet
import app.voxa.dictation.core.Style

class SettingsActivity : Activity() {
    private lateinit var s: Settings
    private lateinit var scroll: ScrollView
    private lateinit var keyField: EditText
    private lateinit var micStatus: TextView
    private lateinit var micFix: Button
    private lateinit var a11yStatus: TextView
    private lateinit var a11yFix: Button
    private lateinit var keyStatus: TextView
    private lateinit var keyFix: Button
    private lateinit var dictBox: LinearLayout
    private lateinit var snipBox: LinearLayout

    private val pink = Color.parseColor("#ff2e93")
    private val ink = Color.parseColor("#f7f2f5")
    private val mute = Color.parseColor("#a899a2")
    private val bg = Color.parseColor("#0b0a0b")

    private fun dp(v: Int) = (v * resources.displayMetrics.density + 0.5f).toInt()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        s = Settings(this)
        scroll = ScrollView(this).apply { setBackgroundColor(bg); isFillViewport = true }
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(20), dp(24), dp(20), dp(48))
        }
        scroll.addView(root, ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        setContentView(scroll)
        scroll.clipToPadding = false
        scroll.setOnApplyWindowInsetsListener { v, w ->
            if (android.os.Build.VERSION.SDK_INT >= 30) {
                val i = w.getInsets(android.view.WindowInsets.Type.systemBars() or android.view.WindowInsets.Type.ime())
                v.setPadding(i.left, i.top, i.right, i.bottom)
            } else {
                @Suppress("DEPRECATION")
                v.setPadding(w.systemWindowInsetLeft, w.systemWindowInsetTop, w.systemWindowInsetRight, w.systemWindowInsetBottom)
            }
            w
        }

        root.addView(text("Voxa", 28f, ink, bold = true))
        root.addView(text("Drag the pink tab out and hold to dictate.", 14f, mute))

        buildChecklist(root)
        buildKey(root)
        buildLanguage(root)
        buildStyle(root)
        buildDict(root)
        buildSnips(root)
        buildTry(root)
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

    // ---- helpers ----
    private fun text(t: String, size: Float, color: Int, bold: Boolean = false) = TextView(this).apply {
        text = t; textSize = size; setTextColor(color)
        if (bold) setTypeface(typeface, android.graphics.Typeface.BOLD)
        setPadding(0, dp(2), 0, dp(2))
    }

    private fun heading(root: LinearLayout, t: String) {
        root.addView(text(t, 18f, pink, bold = true).apply { setPadding(0, dp(28), 0, dp(8)) })
    }

    private fun button(t: String, onClick: () -> Unit) = Button(this).apply {
        text = t; isAllCaps = false; setTextColor(ink)
        setBackgroundColor(Color.parseColor("#2a232a"))
        minWidth = 0; minimumWidth = 0
        setOnClickListener { onClick() }
    }

    private fun edit(hint: String, value: String, multi: Boolean = false) = EditText(this).apply {
        setText(value); this.hint = hint
        setTextColor(ink); setHintTextColor(mute)
        setBackgroundColor(Color.parseColor("#1a161a"))
        setPadding(dp(10), dp(8), dp(10), dp(8))
        textSize = 15f
        if (multi) {
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
            minLines = 3; gravity = Gravity.TOP
        } else {
            inputType = InputType.TYPE_CLASS_TEXT
            setSingleLine()
        }
    }

    private fun onChange(e: EditText, f: () -> Unit) {
        e.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(a: CharSequence?, b: Int, c: Int, d: Int) {}
            override fun onTextChanged(a: CharSequence?, b: Int, c: Int, d: Int) {}
            override fun afterTextChanged(x: Editable?) = f()
        })
    }

    private fun lp(w: Int, h: Int, weight: Float = 0f) = LinearLayout.LayoutParams(w, h, weight)

    // ---- 1. checklist ----
    private fun checkRow(root: LinearLayout, label: String, fix: () -> Unit): Pair<TextView, Button> {
        val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val st = text("", 18f, pink, bold = true)
        row.addView(st, lp(dp(32), -2))
        row.addView(text(label, 16f, ink), lp(0, -2, 1f))
        val b = button("Fix", fix)
        row.addView(b, lp(-2, dp(44)))
        root.addView(row)
        return st to b
    }

    private fun buildChecklist(root: LinearLayout) {
        heading(root, "Setup")
        micStatus = checkRow(root, "Microphone") {
            val ui = getSharedPreferences("voxa_ui", MODE_PRIVATE)
            if (ui.getBoolean("micAsked", false) && !shouldShowRequestPermissionRationale(Manifest.permission.RECORD_AUDIO)) {
                startActivity(Intent(AndroidSettings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
            } else {
                ui.edit().putBoolean("micAsked", true).apply()
                requestPermissions(arrayOf(Manifest.permission.RECORD_AUDIO), 1)
            }
        }.also { micFix = it.second }.first
        a11yStatus = checkRow(root, "Accessibility") {
            startActivity(Intent(AndroidSettings.ACTION_ACCESSIBILITY_SETTINGS))
        }.also { a11yFix = it.second }.first
        root.addView(text("Greyed out? Open App info \u2192 \u22EE \u2192 Allow restricted settings, then try again.", 13f, mute))
        root.addView(button("App info") {
            startActivity(
                Intent(AndroidSettings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")),
            )
        })
        keyStatus = checkRow(root, "Groq key") {
            keyField.requestFocus()
            scroll.post { scroll.smoothScrollTo(0, keyField.top) }
        }.also { keyFix = it.second }.first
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
        fun set(st: TextView, b: Button, ok: Boolean) {
            st.text = if (ok) "\u2713" else "\u2022"
            st.setTextColor(if (ok) pink else mute)
            b.visibility = if (ok) View.GONE else View.VISIBLE
        }
        set(micStatus, micFix, checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED)
        set(a11yStatus, a11yFix, accessibilityEnabled())
        set(keyStatus, keyFix, s.keyValid())
    }

    // ---- 2. key ----
    private fun buildKey(root: LinearLayout) {
        heading(root, "Groq key")
        keyField = edit("gsk_\u2026", s.groqKey).apply {
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
            maxLines = 1
            transformationMethod = android.text.method.PasswordTransformationMethod.getInstance()
        }
        onChange(keyField) { s.groqKey = keyField.text.toString().trim(); refreshChecklist() }
        root.addView(keyField, lp(-1, -2))
        root.addView(button("Get a free key") {
            startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://console.groq.com/keys")))
        })
    }

    // ---- 3. language ----
    private fun buildLanguage(root: LinearLayout) {
        heading(root, "Language")
        val langs = listOf(
            "en" to "English", "es" to "Spanish", "fr" to "French", "de" to "German", "pt" to "Portuguese",
            "ko" to "Korean", "ja" to "Japanese", "zh" to "Chinese", "auto" to "Auto-detect",
        )
        val adapter = object : ArrayAdapter<String>(this, android.R.layout.simple_spinner_item, langs.map { it.second }) {
            override fun getView(pos: Int, v: View?, p: ViewGroup): View =
                (super.getView(pos, v, p) as TextView).apply { setTextColor(ink) }
            override fun getDropDownView(pos: Int, v: View?, p: ViewGroup): View =
                (super.getDropDownView(pos, v, p) as TextView).apply {
                    setTextColor(ink); setBackgroundColor(Color.parseColor("#1a161a")); setPadding(dp(16), dp(12), dp(16), dp(12))
                }
        }
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item)
        val sp = Spinner(this).apply {
            this.adapter = adapter
            setSelection(langs.indexOfFirst { it.first == s.lang }.coerceAtLeast(0))
            onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
                override fun onItemSelected(p: AdapterView<*>?, v: View?, pos: Int, id: Long) {
                    s.lang = langs[pos].first
                }
                override fun onNothingSelected(p: AdapterView<*>?) {}
            }
        }
        root.addView(sp, lp(-1, -2))
    }

    // ---- 4. style ----
    private fun buildStyle(root: LinearLayout) {
        heading(root, "Style")
        val group = RadioGroup(this)
        Style.entries.forEach { st ->
            val rb = RadioButton(this).apply {
                id = View.generateViewId()
                text = "${st.label}\n${st.desc}"
                setTextColor(ink); textSize = 15f
                buttonTintList = android.content.res.ColorStateList.valueOf(pink)
                setPadding(dp(8), dp(8), 0, dp(8))
                isChecked = st == s.style
                setOnClickListener { s.style = st }
            }
            group.addView(rb, lp(-1, -2))
        }
        root.addView(group)
        root.addView(text("Custom style", 14f, mute))
        val custom = edit("Describe how to write", s.custom, multi = true)
        onChange(custom) { s.custom = custom.text.toString() }
        root.addView(custom, lp(-1, -2))
        val sw = Switch(this).apply {
            text = "AI clean-up"; setTextColor(ink); isChecked = s.aiClean
            setPadding(0, dp(12), 0, dp(4))
            setOnCheckedChangeListener { _, on -> s.aiClean = on }
        }
        root.addView(sw, lp(-1, -2))
    }

    // ---- 5. dictionary ----
    private fun pairRows(
        root: LinearLayout, title: String, h1: String, h2: String,
        initial: List<Pair<String, String>>, save: (List<Pair<String, String>>) -> Unit,
    ): LinearLayout {
        heading(root, title)
        val box = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        fun collect() = (0 until box.childCount).map {
            val r = box.getChildAt(it) as LinearLayout
            (r.getChildAt(0) as EditText).text.toString() to (r.getChildAt(1) as EditText).text.toString()
        }.filter { it.first.isNotBlank() }
        fun addRow(a: String, b: String) {
            val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
            val e1 = edit(h1, a); val e2 = edit(h2, b)
            if (title == "Snippets") e2.apply { setSingleLine(false); maxLines = 3 }
            onChange(e1) { save(collect()) }
            onChange(e2) { save(collect()) }
            row.addView(e1, lp(0, -2, 1f))
            row.addView(e2, lp(0, -2, 1.4f))
            row.addView(button("Remove") { box.removeView(row); save(collect()) })
            box.addView(row)
        }
        initial.forEach { addRow(it.first, it.second) }
        root.addView(box)
        val add = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val n1 = edit(h1, ""); val n2 = edit(h2, "")
        add.addView(n1, lp(0, -2, 1f))
        add.addView(n2, lp(0, -2, 1.4f))
        add.addView(button("Add") {
            if (n1.text.isNotBlank()) {
                addRow(n1.text.toString(), n2.text.toString())
                n1.setText(""); n2.setText("")
                save(collect())
            }
        })
        root.addView(add)
        return box
    }

    private fun buildDict(root: LinearLayout) {
        dictBox = pairRows(root, "Dictionary", "heard as", "write as", s.dict.map { it.from to it.to }) { l ->
            s.dict = l.map { DictEntry(it.first, it.second) }
        }
    }

    // ---- 6. snippets ----
    private fun buildSnips(root: LinearLayout) {
        snipBox = pairRows(root, "Snippets", "trigger", "text", s.snips.map { it.trigger to it.text }) { l ->
            s.snips = l.map { Snippet(it.first, it.second) }
        }
    }

    // ---- 7. try it ----
    private fun buildTry(root: LinearLayout) {
        heading(root, "Try it here")
        val t = edit("Tap here, then drag the pink tab out and talk", "", multi = true).apply {
            id = R.id.try_field
            minLines = 4
        }
        root.addView(t, lp(-1, -2))
    }
}
