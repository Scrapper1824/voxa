# Voxa for Android: design

Date: 2026-12-12 · Status: approved in conversation (option A, hold to talk)

## Intent

Use Voxa on an Android phone the same way as on Windows: speak into any text field in any app
and get the same cleaned-up text. Typing must stay completely unaffected. If you only want to
type, Voxa should be easy to ignore.

## What the user sees

- **Edge tab.** A thin pink tab sits on the right edge of the screen, but only while a text
  field in any app has focus and the keyboard is up. Otherwise nothing is shown.
- **Move it.** Drag the tab up or down along the edge to move it. Its position is remembered.
- **Talk (hold to talk).** Drag the tab inward. Once it is about 48 dp from the edge it
  turns into the waveform pill, with a short haptic buzz, and recording starts. Keep your
  finger down while you speak.
  - **Let go** to stop recording. The audio is transcribed, cleaned up, and the text is
    inserted at the cursor of the focused field.
  - **Drag back to the edge** (within about 24 dp) and let go to cancel. Nothing is inserted.
  - **Drag past about 60% of the screen width** and let go to lock hands-free mode. The pill
    stays and keeps recording until you tap it once, then inserts the text.
- **While it works.** The pill shows the "working" animation until the text lands, then the
  tab returns.
- **The app itself.** One settings screen in the same pink and black look:
  - a setup checklist: microphone, Accessibility, Groq key, each with a "Fix" button
  - Groq key, language, style picker (Clean, Email, Chat, AI prompt, Notes, Custom, Raw),
    custom-style text, and an AI clean-up toggle
  - dictionary and snippets lists, with add and remove
  - a test text field for trying it out inside the app

## Goals

- Work in any app's text fields: Messages, Chrome, Gmail, Discord, ChatGPT and so on.
- Produce the same text the desktop app would produce. Port the desktop's text pipeline
  exactly: voice commands, dictionary, snippets, the style prompts, the basic clean-up
  fallback, and the "smart" backtrack and list rules.
- Use the same Groq endpoints and models as the desktop app: `whisper-large-v3-turbo` for
  transcription, and `openai/gpt-oss-20b` for clean-up (`openai/gpt-oss-120b` for the Email
  and Custom styles).

## Non-goals (v1)

These are deferred, not rejected: Command Mode ("Hey Voxa…"), history, usage stats, Local
Whisper, a microphone picker, Play Store release, and syncing settings with the desktop app.

## Anti-goals

- Anything that gets in the way of typing. The keyboard keeps focus. The tab never covers
  the keyboard or steals taps outside its own few pixels.
- Replacing the user's keyboard. Voxa is not an IME.
- Sending audio or text anywhere except Groq, using the user's own key.

## Constraints

- Showing a tab over other apps and typing into their fields requires an
  **AccessibilityService**. Its overlay uses `TYPE_ACCESSIBILITY_OVERLAY`, so the separate
  "Display over other apps" permission is **not** needed. The only permissions are
  Microphone and Accessibility.
- If the app is sideloaded, Android 13+ makes the user tap App info → ⋮ → "Allow restricted
  settings" before Accessibility can be turned on. The setup checklist explains this step.
- The test device is a Galaxy S23 (Android 14 or later). Use minSdk 26 and target the
  installed SDK, android-35.
- The build machine has JDK 25 and the Android SDK (platform 35, build-tools 37), but no
  Gradle or Android Studio. The Gradle wrapper and Android Gradle Plugin versions must
  support running on JDK 25.

## Approaches considered

1. **Native Kotlin accessibility service plus edge overlay (chosen).** This is the only way
   to get a floating tab that shows up when a field is focused, while leaving the user's
   keyboard alone.
2. **A custom keyboard (IME) with a mic key.** Ruled out: it replaces the user's keyboard,
   which is exactly the "in the way" the user wants to avoid.
3. **Wrapping the existing `index.html` in a WebView or Capacitor.** Ruled out: everything
   that makes the desktop app work (the key hook, recording, paste) is Windows PowerShell.
   Only the text logic carries over, and it's small enough to port to Kotlin.

Gesture: option **A, hold to talk** (chosen by the user), over B, drag out to open a panel
and tap Done.

## How it works (builder's guide)

- **Project:** `android/` in this repo. Gradle Kotlin DSL, a single `app` module, package
  `app.voxa.dictation`. Keep dependencies minimal: Kotlin stdlib and androidx.core. Plain
  Views, no Compose. Networking uses `HttpURLConnection` with multipart for Whisper and
  JSON for chat.
- **Text pipeline (`TextPipeline.kt`):** pure Kotlin with no Android imports, so it can be
  unit-tested on the JVM. A 1:1 port of `voiceCmds`, `applyDict`, `applySnips`, `basic`,
  `fixTokens`, the `NEEDAI` rule, the `MODES` prompts, `SMART`, and the
  "short Clean dictation skips AI" rule from `index.html`.
- **Focus detection (`VoxaAccessibilityService`):** listen for view-focused, view-clicked,
  window-state and windows-changed events, with `flagRetrieveInteractiveWindows`. Show the
  tab when the input-focused node is editable and an input-method window is on screen. Hide
  it otherwise. Don't show the tab in Voxa's own settings screen, except over its test field.
- **Overlays:** two windows, both `FLAG_NOT_FOCUSABLE`.
  - The tab window is just the tab, roughly 14 × 72 dp, so it never blocks other touches.
    Once a gesture starts on the tab, moves outside the window are still delivered to it.
  - The pill window is `FLAG_NOT_TOUCHABLE` while you hold, and touchable only in locked
    mode, so the stop tap works.
- **Recording:** `AudioRecord`, 16 kHz mono 16-bit, kept in memory and wrapped as a WAV.
  Live levels drive the waveform. Recordings under 0.4 s are discarded. If Android blocks
  microphone access from the accessibility process, fall back to a short
  `foregroundServiceType="microphone"` service for the length of each recording. Check
  this on the S23.
- **Insertion:** insert at the cursor of the field that was focused when recording
  started.
  - Preferred: compose `text[0:selStart] + out + text[selEnd:]`, apply it with
    `ACTION_SET_TEXT`, then put the cursor after the inserted text with
    `ACTION_SET_SELECTION`. Treat hint text as empty.
  - If the field doesn't support that, or the text didn't change, put the text on the
    clipboard, run `ACTION_PASTE`, then restore the previous clipboard.
  - A trailing "press enter" runs `ACTION_IME_ENTER` (API 30+).
- **Storage:** `SharedPreferences`. The Groq key stays on the device only.
- **Errors:** show them briefly in the pill (for example "Add your Groq key in Voxa" or
  "Heard nothing") and never insert partial or garbage text.

## Left to the builder

Exact sizes, colours and animation timing (match the desktop pill: pink `#ff2e93` on
`#111110`), the haptic pattern, and the Gradle and AGP versions.

## Testing

- JVM unit tests for `TextPipeline`, covering desktop examples such as "Coffee at 2,
  actually 3", "new line" and "press enter", dictionary and snippets.
- A manual pass on the S23 in Messages, Chrome and one WebView app: tab shows and hides,
  move, talk, cancel, lock, insertion at the cursor, and typing is unaffected.
