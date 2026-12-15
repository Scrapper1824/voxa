# Voxa native: decisions and known small issues

## Decisions Claude made during the build (and what each costs if wrong)

- `Dictation.Toggle()` added (start hands-free if idle, stop if recording, ignored while busy), used by the hotkey and the settings talk button. If wrong: a rename.
- Groq chat replies parsed without date conversion, and non-string content treated as empty (fixed in the dictation task, not the Groq task). If wrong: a two-line change.
- The install task's helper only tested in temp folders; the real install and live checks were done with Jacob. If wrong: nothing; the live install worked.
- A Groq chat model that fails twice is skipped for 5 minutes (not the whole session) and a success resets the count, because the tray app runs for days. If wrong: a failing model is retried every 5 minutes.
- An empty AI reply (HTTP 200) means "nothing to insert" and does not count as a model failure; Command Mode then shows a message instead of pasting.

## Known small issues (left on purpose)

- Home console gradient shows faint dots in WebView2 on this PC (CSS unchanged; not seen in headless Edge).
- Store: `Data`/`Cfg` getters are public; "don't mutate directly" is a comment, not enforced. Corrupt-file backups use a 1 s timestamp (two in the same second overwrite).
- Program: small window between taking the single-instance mutex and creating the "show" event; a second launch in it is ignored.
- golden.js reads the working-tree root `index.html`, not a pinned commit. The `finish` composition lives in tests, which don't assert `enter`.
- Network errors show .NET's message rather than curl's wording.
- No runtime tests for Dictation's busy re-press, toggle-while-busy and error-to-idle paths (covered by review only).
- The mic opens on key-down on the UI thread; a slow Bluetooth mic may clip the first syllable.
- Picking a talk key: a narrow race in held-key detection; a held modifier must be released before the combo counts.
- Page strings are logged raw (length-capped op/type only); patch values have no length cap.
- Local engine: a child that cmd.exe starts before it joins the job object can survive a timeout kill.
- A token-limit empty reply shows the "select the text" message in Command Mode.
- Choosing "Open Voxa" during the 1 s settings-close flush shows the closing window.
- Clipboard managers that rewrite the clipboard can make Command Mode see no selection.
- install.ps1: the y/n question needs an interactive terminal; run it from a normal (not admin) terminal; an elevated Voxa's mutex gives a raw access-denied message; the NSIS temp-copy name filter (`Au_*`, `Un_A*`) is broad; the uninstaller-wait, unreadable-path and mutex-held paths were reviewed but not exercised.
- No hook health check (if Windows drops the keyboard hook, Voxa doesn't notice).
