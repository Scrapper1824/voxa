package app.voxa.dictation.core

object FocusRules {
    private const val OWN_PKG = "app.voxa.dictation"

    fun shouldShowTab(
        editable: Boolean,
        password: Boolean,
        imeVisible: Boolean,
        pkg: String?,
        ownTestField: Boolean,
    ): Boolean {
        if (!editable || password || !imeVisible) return false
        if (pkg == OWN_PKG && !ownTestField) return false
        return true
    }
}
