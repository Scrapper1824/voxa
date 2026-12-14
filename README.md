# Voxa: free voice dictation for Windows

**Hold a key. Speak. Let go.** Clean text lands wherever your cursor is.
Use it for essays, code, and talking to your AI. You speak about 3x faster than you type.

## [⬇ Download for Windows](../../releases/latest)

Click the link, then download **Voxa-Windows.zip** under *Assets*.

## Features

Hold to talk · Hands-free (double-tap to lock) · Auto clean-up · Backtrack ("2, actually 3") · Smart lists · Voice commands ("new line", "press enter") · Command Mode ("Hey Voxa, make this formal") · Styles · Dictionary · Snippets · Any language · Mic picker · Usage bar

## Setup (2 minutes)

1. **Unzip** the download and open `Voxa.exe`.
   If Windows shows a blue warning, click **More info**, then **Run anyway**. It shows because the app isn't code-signed.
2. **Paste a free Groq key** into Settings. Get one at [console.groq.com/keys](https://console.groq.com/keys).
3. **Pick your talk key.** Click the Talk key box and press the key you want. That key stops typing while it's bound, so choose one you never use.
4. **Hold the key, speak, release.** Your text pastes at the blinking cursor in any app.

Closing the window keeps Voxa running in the system tray. Right-click the tray icon to quit.

## Privacy

Voxa runs on your PC. Audio is sent to Groq only to be transcribed, using your own key.

## Build it yourself

```
npm install
npm start          # run
npm run dist       # build (run on Windows)
```

## Android

A native Android version lives in `android/`. A thin pink tab sits on the right edge of the screen whenever a text field is focused and the keyboard is up. It is never shown on password fields.

1. **Build and install.** You need JDK 17+. Run `cd android && ./gradlew :app:assembleDebug`, then install `android/app/build/outputs/apk/debug/app-debug.apk` (`adb install -r`, or copy it to your phone and open it).
2. **Open Voxa** and finish the checklist:
   - **Microphone:** allow it.
   - **Accessibility:** turn on the Voxa service. On Android 13+ a sideloaded app is greyed out until you open **App info → ⋮ → Allow restricted settings**. Then try again.
   - **Groq key:** paste a free key from [console.groq.com/keys](https://console.groq.com/keys).
3. **Drag the tab.** Drag the pink tab inward and hold while you talk. Release to insert the text at the cursor.
   - Drag back to the edge to cancel.
   - Drag far out (past about 60% of the screen) and release to lock hands-free. Tap to stop.
   - If you say nothing, Voxa shows "Heard nothing" and inserts nothing.

Only Microphone and Accessibility are used. There is no "Display over other apps" permission. Audio is sent to Groq only to be transcribed, using your own key.
