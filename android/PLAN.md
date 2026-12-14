# Voxa for Android Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An Android app that shows a pink edge tab whenever a text field is focused. You
drag the tab out and hold to dictate, then let go to insert cleaned-up text at the cursor.

**Architecture:** One Gradle module `app` under `android/`, organized in three layers:
- **Pure-Kotlin core, unit-tested on the JVM:** the text pipeline, gesture classification,
  text insertion math, and the WAV and multipart encoders.
- **Android shell:** an `AccessibilityService` that owns two `TYPE_ACCESSIBILITY_OVERLAY`
  windows (tab and pill), an `AudioRecord` recorder, and a `GroqClient` built on
  `HttpURLConnection`.
- **Settings:** one plain-Views `SettingsActivity`.

**Tech Stack:** Kotlin 2.4.20 (AGP built-in Kotlin), AGP 9.5.3, Gradle 9.9.4 wrapper, JDK 25,
compileSdk/targetSdk 35, minSdk 26, build-tools 37.0.0, JUnit 4.13.2, `org.json:json`
(test only). No androidx.

**Spec:** `android/DESIGN.md`

## Global Constraints

- Package and applicationId: `app.voxa.dictation`. App label: `Voxa`.
- Only two permissions: `RECORD_AUDIO` plus the Accessibility service. Don't use
  `SYSTEM_ALERT_WINDOW`. Add `FOREGROUND_SERVICE_MICROPHONE` only if Task 5's fallback is
  needed.
- Colours: pink `#ff2e93`, pill background `#111110`, app background `#0b0a0b`, ink
  `#f7f2f5`, mute `#a899a2`.
- Groq endpoints:
  - Transcription: `https://api.groq.com/openai/v1/audio/transcriptions`, model
    `whisper-large-v3-turbo`, `response_format=text`, optional `language`, and `prompt` set
    to the dictionary "write as" terms (max 400 chars).
  - Chat: `https://api.groq.com/openai/v1/chat/completions`, `openai/gpt-oss-20b` (big:
    `openai/gpt-oss-120b`), `temperature 0.2`, `reasoning_effort "low"`,
    `max_completion_tokens 2000`.
- A Groq key is valid only if it matches `^[A-Za-z0-9_\-]{20,}$`.
- Audio: 16 kHz, mono, 16-bit PCM WAV. Discard recordings under 0.4 s. Hands-free lock stops
  automatically at 600 s.
- Gesture thresholds:
  - recording starts at an inward drag of **48 dp**
  - letting go within **24 dp** of the edge cancels
  - letting go past **60% of the screen width** locks hands-free
- Every port from `index.html` keeps the desktop's exact prompt strings and regexes. Copy
  them from `index.html` (`MODES`, `SMART`, `NEEDAI`, `FILL`, `voiceCmds`, `fixTokens`,
  `basic`, `applyDict`, `applySnips`, `finish`).

## Review Focus

1. **Password fields.** The tab must never appear on a password field. Tested in Task 4
   (`shouldShowTab`).
2. **Focus moves during transcription.** If you switch fields or apps while the text is
   processing, it still goes into the field that was focused when recording started. If
   that field is gone, the text is copied to the clipboard and the pill says "Copied —
   paste it". Text is never lost. Tested in Task 5 (`InsertPlan` fallback).
3. **No network, bad key, or Groq 429.** The pill shows a short error and nothing is
   inserted. If only the clean-up call fails, fall back to `basic()`, as the desktop does.
   Tested in Task 2 (`process` with a failing AI) and Task 3 (`GroqClient` error parsing).
4. **Cursor in the middle, a selection, or hint text.**
   - A selection is replaced and the cursor ends up after the inserted text.
   - Hint text counts as empty.
   - A space is added when inserting right after a non-space character, unless the text
     starts with punctuation.
   Tested in Task 5 (`insertAt`).
5. **Rotation and keyboard resize.** The tab position is stored as a fraction of screen
   height and clamped to `[0.1, 0.9]`, so it can never end up off screen. Tested in Task 4
   (`TabPosition`).

---

### Task 1: Gradle project scaffold

**Files:**
- Create: `android/settings.gradle.kts`, `android/build.gradle.kts`, `android/gradle.properties`
- Create: `android/app/build.gradle.kts`
- Create: `android/app/src/main/AndroidManifest.xml` (application only, no components yet)
- Create: `android/gradlew`, `android/gradlew.bat`, `android/gradle/wrapper/*` (generated)
- Create: `android/.gitignore` (`.gradle/`, `build/`, `local.properties`, `*.apk` outside `release/`)
- Create: `android/local.properties` (gitignored) with `sdk.dir=C\:\\Users\\jacob\\AppData\\Local\\Android\\Sdk`

- [ ] **Step 1: Bootstrap the wrapper.** Download `gradle-9.9.4-bin.zip` into the scratchpad, unzip it, then in `android/` run `<unzipped>/bin/gradle wrapper --gradle-version 9.9.4`.
- [ ] **Step 2: Write the build files.**
  - Top-level `buildscript` classpath: `com.android.tools.build:gradle:9.5.3` and `org.jetbrains.kotlin:kotlin-gradle-plugin:2.4.20`. Repositories: `google()` and `mavenCentral()`.
  - App module: `namespace`/`applicationId` `app.voxa.dictation`, `compileSdk 35`, `buildToolsVersion "37.0.0"`, `minSdk 26`, `targetSdk 35`, `versionName "1.1.0"`, Java/Kotlin target 17.
  - Debug signing is the default.
  - Test dependencies: `junit:junit:4.13.2` and `org.json:json:20250517`.
- [ ] **Step 3: Verify.** Run `./gradlew :app:assembleDebug`. Expected: `BUILD SUCCESSFUL` and `app/build/outputs/apk/debug/app-debug.apk` exists. If AGP 9.5.3 rejects Gradle 9.9.4, or KGP rejects JDK 25, change only those versions and write down the working set in this file.
- [ ] **Step 4: Commit.** Run `git add android && git commit -m "android: gradle scaffold"`. Don't commit `local.properties`.

Working versions: AGP 9.5.3, Gradle 9.9.4, KGP 2.4.20, JDK 25, compileSdk 35, build-tools 37.0.0 (all as specified, no changes needed).

### Task 2: Text pipeline (port of the desktop `finish()`)

**Files:**
- Create: `android/app/src/main/java/app/voxa/dictation/core/TextPipeline.kt`
- Test: `android/app/src/test/java/app/voxa/dictation/core/TextPipelineTest.kt`

**Interfaces:**
- Produces:
  - `data class DictEntry(val from: String, val to: String)`
  - `data class Snippet(val trigger: String, val text: String)`
  - `enum class Style(val id: String, val label: String, val desc: String, val prompt: String)`: CLEAN, EMAIL, CHAT, PROMPT, NOTES, CUSTOM, RAW, with the desktop `MODES` copy verbatim. Add `Style.byId(id: String): Style`, which defaults to CLEAN.
  - `data class PipelineConfig(val style: Style, val aiClean: Boolean, val custom: String, val dict: List<DictEntry>, val snips: List<Snippet>)`
  - `data class PipelineResult(val text: String, val pressEnter: Boolean)`
  - `object TextPipeline` with:
    - `fun voiceCmds(s: String): Pair<String, Boolean>`
    - `fun applyDict(s: String, d: List<DictEntry>): String`
    - `fun applySnips(s: String, n: List<Snippet>): String`
    - `fun basic(s: String): String`
    - `fun fixTokens(s: String): String`
    - `fun needsAi(s: String): Boolean`
    - `fun buildCleanupPrompt(s: String, cfg: PipelineConfig): String`
    - `fun process(raw: String, cfg: PipelineConfig, ai: (prompt: String, big: Boolean) -> String?): PipelineResult`. `big` is true for EMAIL and CUSTOM. If `ai` returns null or throws, use `basic(s)`.

- [ ] **Step 1: Write the failing tests** (in `TextPipelineTest`):
  - `basic("um so like send it tomorrow")` contains no "um" and ends with `"."`. Also `basic("hello")` is `"Hello."`.
  - `voiceCmds("sounds good new line thanks press enter")` is `("sounds good [[NL]] thanks", true)`.
  - `fixTokens("Hi [[NL]] there [[NP]] bye")` is `"Hi\nThere\n\nBye"`.
  - `applyDict("use claude code and n eight n", listOf(DictEntry("claude code","Claude Code"), DictEntry("n eight n","n8n")))` is `"use Claude Code and n8n"`.
  - `applySnips("here is my booking link.", listOf(Snippet("my booking link","https://cal.com/x")))` is `"here is https://cal.com/x"`.
  - `needsAi("coffee at 2, actually 3")` is true. `needsAi("one eggs two milk")` is true. `needsAi("hello there")` is false.
  - In `process`, a short Clean dictation with no AI words skips AI: the `ai` lambda isn't called, and the result is `basic`.
  - In `process`, the RAW style returns the dictionary/snippet-applied text without calling `ai`.
  - `process` with an `ai` that throws falls back to `basic` (Review Focus 3).
  - `process` passes `big=true` for EMAIL, and the prompt contains the EMAIL prompt text plus `"Spell these terms exactly: Claude Code"`.
  - `process("sounds good new line press enter", …)` returns `pressEnter=true`, and the text has no trailing newline problems. Trailing `[[NL]]` becomes a trailing `"\n"`, as on desktop.
- [ ] **Step 2: Confirm the tests fail.** Run `./gradlew :app:testDebugUnitTest --tests '*TextPipelineTest*'`. Expected: compile failure, or FAIL.
- [ ] **Step 3: Implement `TextPipeline.kt`** as a line-by-line port of `index.html` lines 651–686. JS `\b` regexes map directly to Kotlin `Regex`, and `gi` becomes `RegexOption.IGNORE_CASE`.
- [ ] **Step 4: Confirm the tests pass.** Same command. Expected: PASS.
- [ ] **Step 5: Commit.** Message: `android: port text pipeline`.

### Task 3: Settings store, WAV, and Groq client

**Files:**
- Create: `core/Wav.kt`, `core/Multipart.kt`, `core/GroqParse.kt` (pure)
- Create: `GroqClient.kt`, `Settings.kt` (Android)
- Test: `core/WavTest.kt`, `core/MultipartTest.kt`, `core/GroqParseTest.kt`

All paths are under `android/app/src/{main,test}/java/app/voxa/dictation/`.

**Interfaces:**
- Consumes: `DictEntry`, `Snippet`, `Style`, `PipelineConfig` (Task 2)
- Produces:
  - `object Wav { fun encode(pcm: ShortArray, sampleRate: Int = 16000): ByteArray }`, which writes a 44-byte header.
  - `class Multipart(boundary: String) { fun field(name: String, value: String); fun file(name: String, filename: String, type: String, bytes: ByteArray); fun bytes(): ByteArray; val contentType: String }`
  - `object GroqParse` with:
    - `fun chatText(body: String): String`, which returns `choices[0].message.content` trimmed, or throws `GroqException(message)`.
    - `fun errorMessage(code: Int, body: String): String`. It maps 401 to `"Groq key was rejected"` and 429 to `"Groq rate limit, try again shortly"`, and otherwise uses `error.message`, falling back to `"Groq error <code>"`.
  - `class GroqException(msg: String) : Exception(msg)`
  - `class GroqClient(key: String)` with:
    - `fun transcribe(wav: ByteArray, lang: String, hint: String): String`
    - `fun chat(prompt: String, big: Boolean): String`
    - Both are blocking and throw `GroqException`, with timeouts of 60 s and 25 s respectively.
  - `class Settings(ctx: Context)`:
    - Fields: `groqKey`, `lang` (default `"en"`), `style: Style`, `custom`, `aiClean` (default true), `dict: List<DictEntry>`, `snips: List<Snippet>`, `tabY: Float` (default 0.45).
    - Methods: `fun keyValid(): Boolean` and `fun pipelineConfig(): PipelineConfig`.
    - Storage is SharedPreferences `"voxa"`, with lists stored as JSON strings.
    - The default dictionary and snippets match the desktop defaults (`index.html` line 264).

- [ ] **Step 1: Write the failing tests.**
  - `Wav.encode(ShortArray(16000))` has size `44 + 32000`, starts with `"RIFF"`, has `"WAVE"` at bytes 8–11, and has a little-endian sample rate of 16000 at offset 24.
  - `Multipart("b")` with one field plus one file gives a body containing `--b\r\nContent-Disposition: form-data; name="model"\r\n\r\nwhisper-large-v3-turbo\r\n`, ending with `--b--\r\n`, and a `contentType` of `multipart/form-data; boundary=b`.
  - `GroqParse.chatText("""{"choices":[{"message":{"content":" hi "}}]}""")` is `"hi"`. `chatText("""{"error":{"message":"bad"}}""")` throws a `GroqException` with message `"bad"`.
  - `GroqParse.errorMessage(401, "")` and `errorMessage(429, "")` give the strings above.
- [ ] **Step 2: Confirm the tests fail.** Run `./gradlew :app:testDebugUnitTest`. Expected: FAIL.
- [ ] **Step 3: Implement the four pure files, `GroqClient`, and `Settings`.** `GroqClient` builds requests with `Multipart` and sends them over `HttpURLConnection`. On a code ≥ 400 it throws `GroqException(GroqParse.errorMessage(...))`. Network `IOException`s become `GroqException("No connection to Groq")`.
- [ ] **Step 4: Confirm the tests pass.** Expected: all pass, and `assembleDebug` still succeeds.
- [ ] **Step 5: Commit.** Message: `android: groq client, wav, settings`.

### Task 4: Accessibility service, edge tab and gesture

**Files:**
- Create: `core/EdgeGesture.kt`, `core/TabPosition.kt`, `core/FocusRules.kt` (pure)
- Create: `VoxaAccessibilityService.kt`, `TabView.kt`
- Create: `res/xml/accessibility_service_config.xml`
- Modify: `AndroidManifest.xml`. Register the service with `BIND_ACCESSIBILITY_SERVICE`, add the config meta-data, and add `RECORD_AUDIO`.
- Create: `res/values/strings.xml`. Include the accessibility description: "Voxa shows a small tab when you tap a text field, so you can drag it out and dictate. It types your words into that field. Voxa does not read or store what's on your screen."
- Test: `core/EdgeGestureTest.kt`, `core/TabPositionTest.kt`, `core/FocusRulesTest.kt`

**Interfaces:**
- Produces:
  - `object FocusRules { fun shouldShowTab(editable: Boolean, password: Boolean, imeVisible: Boolean, pkg: String?, ownTestField: Boolean): Boolean }`. It returns false when `pkg == "app.voxa.dictation"`, unless `ownTestField` is true.
  - `class TabPosition(var fraction: Float)` with `fun moveBy(dyPx: Float, screenH: Int)`, `fun yPx(screenH: Int, tabH: Int): Int`, and a fraction clamped to `[0.1f, 0.9f]`.
  - `sealed class GestureEvent { object Reposition; object StartRecording; object Cancel; object Stop; object Lock }` (use `data object`).
  - `class EdgeGesture(val density: Float, val screenW: Int)` with:
    - `fun down(x: Float, y: Float)`
    - `fun move(x: Float, y: Float): GestureEvent?` emits `Reposition` while the drag is mostly vertical with an inward distance under 48 dp. It emits `StartRecording` once, the first time the inward distance reaches 48 dp. The inward distance is `screenW - x`, because the tab sits on the right edge.
    - `fun up(x: Float, y: Float): GestureEvent?` returns null if recording never started. If it did, it returns `Cancel` when `screenW - x < 24dp`, `Lock` when `x < screenW * 0.4`, and `Stop` otherwise.
    - `val recording: Boolean`

- [ ] **Step 1: Write the failing tests.** Use `density = 3f` and `screenW = 1080`.
  - `FocusRulesTest`: true for an editable non-password field with the keyboard up in pkg `"com.google.android.apps.messaging"`. False for `password=true` (Review Focus 1). False when `imeVisible=false`. False for pkg `"app.voxa.dictation"` unless `ownTestField`.
  - `TabPositionTest`: `moveBy(-10_000f, 2000)` clamps to 0.1, `moveBy(+10_000f, 2000)` clamps to 0.9, and `yPx` stays in `[0, screenH - tabH]` (Review Focus 5).
  - `EdgeGestureTest`:
    - down at x=1075, then a move to (1075, y+200) gives `Reposition`.
    - A move to x=1075-150 (50 dp) gives `StartRecording`, and a further move gives null.
    - Then `up` at x=1070 gives `Cancel`, `up` at x=300 gives `Lock`, and `up` at x=800 gives `Stop`.
    - `up` without having started recording gives null.
- [ ] **Step 2: Confirm the tests fail.** Expected: FAIL.
- [ ] **Step 3: Implement the pure files.**
- [ ] **Step 4: Confirm the tests pass.** Expected: PASS.
- [ ] **Step 5: Implement the service and the tab overlay.**
  - Config: `accessibilityEventTypes="typeViewFocused|typeViewClicked|typeWindowStateChanged|typeWindowsChanged|typeViewTextSelectionChanged"`, `canRetrieveWindowContent="true"`, `accessibilityFlags="flagRetrieveInteractiveWindows|flagReportViewIds"`, `notificationTimeout="100"`.
  - On each event, read `findFocus(FOCUS_INPUT)` and `windows.any { it.type == TYPE_INPUT_METHOD }`, then apply `FocusRules.shouldShowTab`.
  - `TabView` is a 14×72 dp pink rounded rect added with `TYPE_ACCESSIBILITY_OVERLAY` and `FLAG_NOT_FOCUSABLE | FLAG_LAYOUT_NO_LIMITS`, gravity `END|TOP`.
  - Touch events feed `EdgeGesture`. `Reposition` updates the y position through `TabPosition` and saves it to `Settings.tabY` on up. Task 5 handles `StartRecording`, `Stop`, `Cancel` and `Lock`; leave TODO-free stubs for them that log.
- [ ] **Step 6: Verify the build.** Run `./gradlew :app:assembleDebug testDebugUnitTest`. Expected: `BUILD SUCCESSFUL`.
- [ ] **Step 7: Commit.** Message: `android: accessibility service and edge tab`.

### Task 5: Recording, pill, insertion and end-to-end wiring

**Files:**
- Create: `core/Insert.kt` (pure), `Recorder.kt`, `PillView.kt`, `Inserter.kt`, `DictationController.kt`
- Modify: `VoxaAccessibilityService.kt`
- Test: `core/InsertTest.kt`

**Interfaces:**
- Consumes: `EdgeGesture` and its events (Task 4), `GroqClient` and `Settings` (Task 3), `TextPipeline.process` (Task 2)
- Produces:
  - `data class InsertPlan(val newText: String, val cursor: Int)`
  - `object Insert { fun insertAt(text: String?, selStart: Int, selEnd: Int, out: String, isHint: Boolean): InsertPlan }`. A negative `selStart` means "append at end". A selection is replaced.
  - `class Recorder { fun start(onLevel: (Float) -> Unit); fun stop(): ByteArray? /* WAV, or null if < 0.4 s */; fun cancel() }`. It uses `AudioRecord(MIC, 16000, MONO, PCM_16BIT)` on a background thread.
  - `class PillView(ctx)` with `fun show(state: PillState)`, `fun level(v: Float)`, `fun hide()`, where `enum class PillState { RECORDING, LOCKED, WORKING, ERROR }` and there's a `message: String?` for errors. While RECORDING it has `FLAG_NOT_TOUCHABLE`. While LOCKED it's touchable, and a tap calls `onStopTap`.
  - `class Inserter(service: AccessibilityService) { fun capture(): Boolean /* remembers focused node */; fun insert(text: String, pressEnter: Boolean): Boolean /* false → copied to clipboard */ }`
  - `class DictationController(service, settings, pill, recorder, inserter)` with `fun onGesture(e: GestureEvent)`. It runs Groq work on a single background executor and posts UI updates to the main looper.

- [ ] **Step 1: Write the failing tests** (`InsertTest`, Review Focus 4):
  - `insertAt("Hello world", 5, 5, "there", false)` is `InsertPlan("Hello there world", 11)`. The space is added before "there" because the character before the cursor is non-space, and there's no double space after it because the next character is already a space.
  - `insertAt("Hello", 0, 5, "Bye.", false)` is `InsertPlan("Bye.", 4)`.
  - `insertAt("Type a message", -1, -1, "Hi.", true)` is `InsertPlan("Hi.", 3)`, because hint text counts as empty.
  - `insertAt("Hi", 2, 2, ", ok", false)` is `InsertPlan("Hi, ok", 6)`. No space is added before punctuation.
  - `insertAt(null, -1, -1, "x", false)` is `InsertPlan("x", 1)`.
- [ ] **Step 2: Confirm the tests fail, then implement `Insert.kt`, then confirm they pass.** Command: `./gradlew :app:testDebugUnitTest --tests '*InsertTest*'`.
- [ ] **Step 3: Implement `Recorder`, `PillView`, `Inserter` and `DictationController`.** The rules that matter:
  - **`StartRecording`:**
    1. If `!settings.keyValid()`, show the ERROR pill "Add your Groq key in Voxa" and stop.
    2. Otherwise run `inserter.capture()`, then `recorder.start`, show the RECORDING pill, and play a `HapticFeedbackConstants.CONFIRM` buzz (`LONG_PRESS` below API 30).
  - **`Cancel`:** run `recorder.cancel()` and hide the pill.
  - **`Lock`:** show the LOCKED pill; a tap does the same as `Stop`. Auto-stop at 600 s.
  - **`Stop`:**
    1. `recorder.stop()`. If it returns null, hide the pill.
    2. Show the WORKING pill. Run `transcribe` on the executor, with `hint = dict.map{it.to}.joinToString(", ")` filtered to `[\w ,.\-]` and capped at 400 chars.
    3. If the transcript is empty, show ERROR "Heard nothing".
    4. Otherwise run `TextPipeline.process(raw, cfg) { p, big -> client.chat(p, big) }`, then `inserter.insert(...)`.
    5. If `insert` returns false, show ERROR "Copied — paste it" (Review Focus 2).
    6. Any `GroqException` shows ERROR with its message (Review Focus 3). Errors auto-hide after 2.5 s.
  - **`Inserter.insert`:**
    1. Refresh the captured node. If the refresh fails, copy to the clipboard and return false.
    2. Apply `Insert.insertAt` through `ACTION_SET_TEXT`, then `ACTION_SET_SELECTION` with `cursor`.
    3. Re-read the node. If its text doesn't equal `newText`, fall back: save the clipboard, set the text, run `ACTION_PASTE`, and restore the clipboard after 600 ms.
    4. If `pressEnter` is true and API ≥ 30, run `ACTION_IME_ENTER`.
  - **Pill:** a 152×42 dp rounded pill, `#111110`, with a pink mic dot and 9 level bars that scroll left, matching the desktop overlay. Centre it horizontally, 28 dp above the keyboard top (use the IME window bounds, or the bottom of the screen minus 300 dp if that's unknown).
- [ ] **Step 4: Verify the build.** Run `./gradlew :app:assembleDebug testDebugUnitTest`. Expected: `BUILD SUCCESSFUL`.
- [ ] **Step 5: Commit.** Message: `android: recording, pill, insertion`.

### Task 6: Settings screen and setup checklist

**Files:**
- Create: `SettingsActivity.kt`, `res/drawable/ic_launcher.xml` (vector: pink circle with five dark bars, as in `index.html` `icon()`), `res/values/themes.xml`
- Modify: `AndroidManifest.xml`. Add a launcher activity and `android:icon`.

**Interfaces:**
- Consumes: `Settings`, `Style` (Tasks 2–3)

- [ ] **Step 1: Implement `SettingsActivity`** as plain Views in a `ScrollView`, dark theme, in this order:
  1. **Setup checklist** with three rows, each showing ✓ or a "Fix" button:
     - Microphone → `requestPermissions(RECORD_AUDIO)`
     - Accessibility → opens `Settings.ACTION_ACCESSIBILITY_SETTINGS`, with the note: "Greyed out? Open App info → ⋮ → Allow restricted settings, then try again." plus an "App info" button that opens `ACTION_APPLICATION_DETAILS_SETTINGS`
     - Groq key → focuses the key field
     The checklist refreshes in `onResume`.
  2. **Groq key** (password input), with a "Get a free key" link to `https://console.groq.com/keys`.
  3. **Language** spinner, with the same 9 options as desktop.
  4. **Style** radio list (7 options, label plus description), the Custom style text, and the "AI clean-up" switch.
  5. **Dictionary** rows (heard as / write as / Remove) and an add row.
  6. **Snippets** rows and an add row.
  7. **"Try it here"** multi-line `EditText`. The service shows the tab over it via `ownTestField`. Tag this view and check `viewIdResourceName == "app.voxa.dictation:id/try_field"`.

  Every change saves immediately to `Settings`.
- [ ] **Step 2: Verify.** Run `./gradlew :app:assembleDebug testDebugUnitTest`. Expected: `BUILD SUCCESSFUL`.
- [ ] **Step 3: Commit.** Message: `android: settings screen`.

### Task 7: Install on the S23, manual pass, docs

**Files:**
- Modify: `README.md` (add an "Android" section: install the APK, allow restricted settings, turn on Accessibility, add your key, then drag the tab)
- Modify: `android/PLAN.md` (record any version changes and manual-test results)

- [ ] **Step 1: Install.** Use `adb install -r app-debug.apk` if `adb devices` lists the phone. Otherwise serve the APK from the PC over the local network and open it on the phone with the Android remote connector (`android_download_from_url`, then open it). The user taps through the installer.
- [x] **Step 2: Manual pass.** Run on the emulator (`voxa_phone`, API 35) and on the S23 (Android 17, sideloaded). Results:
  - [x] Setup checklist completes on the S23 (Microphone, Accessibility after "Allow restricted settings", Groq key). No "Display over other apps" permission is needed.
  - [x] Tab appears on focus: the emulator shows it when a field is focused and the keyboard is up; the S23 shows it on focus in the Samsung search field and the Claude app.
  - [x] Hold to talk inserts text: confirmed on the S23 in the Samsung search field and the Claude app.
  - [x] Silent hold shows "Heard nothing", inserts nothing and makes no network call (emulator).
  - [x] Settings screen respects the status bar and keyboard; new settings design and thinner tab checked visually (emulator).
  - [ ] Open: tab in Messages, Chrome and a WebView app.
  - [ ] Open: tab hidden on password fields.
  - [ ] Open: vertical drag, and position surviving rotation.
  - [ ] Open: insert mid-text.
  - [ ] Open: drag back cancels (not re-checked on device).
  - [ ] Open: lock hands-free with a far drag, tap to stop and insert.
  - [ ] Open: "press enter" sends in Messages.
  - [ ] Open: airplane mode shows an error and inserts nothing.
  - [ ] Open: microphone while another app is in front (foreground-service fallback not added; no failure seen so far).
  - Fixed during the pass:
    - S23: silence produced Whisper hallucinations and an echoed dictionary hint. Fixed with a silence gate, silence trimming and a hallucination/echo filter.
    - Emulator: dragging the tab triggered the system back gesture. Fixed with gesture exclusion.
    - Emulator: the settings screen ignored the status bar and keyboard. Fixed.
- [ ] **Step 3: Commit.** Message: `android: readme and test results`.
