# Voxa: free voice dictation for Windows and Android

**Hold a key. Speak. Let go.** Clean text lands wherever your cursor is.
Use it for essays, code, and talking to your AI. You speak about 3x faster than you type.

This is a fork of [bennettc1213/voxa](https://github.com/bennettc1213/voxa). It adds:

- **A native Windows app.** No Electron. It idles at about 30 MB of memory (the Electron version used about 580 MB).
- **An Android app.** A small tab on the edge of the screen that you drag out to talk.
- **Fewer made-up words.** Silent recordings are never sent, and Whisper's repeated filler (like "Claude Code. Claude Code…") is removed.

## Download

Get both from the [latest release](https://github.com/Scrapper1824/voxa/releases/latest):

- **Windows:** `Voxa-Setup-2.0.0.exe`
- **Android:** `Voxa-2.0.0.apk`

Both need a free Groq key from [console.groq.com/keys](https://console.groq.com/keys). Audio goes only to Groq, using your own key.

## Features

Hold to talk · Hands-free (double-tap to lock) · Auto clean-up · Backtrack ("2, actually 3") · Smart lists · Voice commands ("new line", "press enter") · Command Mode ("Hey Voxa, make this formal") · Styles · Dictionary · Snippets · Any language · Mic picker · Usage bar

## Windows

1. **Run `Voxa-Setup-2.0.0.exe`.** It installs for your Windows account only and doesn't ask for admin.
   - Windows may show "Windows protected your PC" because the setup isn't signed. Click **More info → Run anyway**.
   - If the old Electron Voxa is installed, the setup offers to remove it. Say yes: both would react to your talk key.
2. **Open Voxa** from the tray icon (right-click → *Open Voxa*).
3. **Paste your Groq key** in Settings.
4. **Pick your talk key.** Click the Talk key box and press the key or combo you want (for example Ctrl + Alt).
5. **Hold the key, speak, release.** The text pastes at your cursor.
   - **Hands-free:** double-tap the key to lock, tap to stop. Ctrl+Shift+Space also starts and stops hands-free.
   - **Command Mode:** select text, hold the key and say "Hey Voxa, make this shorter". With nothing selected, "Hey Voxa, write …" types new text.

**Tray menu:** *Open Voxa*, *Start with Windows*, *Quit*. Closing the settings window keeps Voxa running in the tray.

**Your data** is in `%USERPROFILE%\.voxa\voxa-data.json`: settings, history, dictionary, snippets and usage. Installing, updating and uninstalling never touch it.

**Uninstall** from Windows Settings → Apps → Installed apps → Voxa.

**Limit:** Windows doesn't let an app type into a window that's running as administrator. Voxa can't paste there unless Voxa also runs as administrator.

Voxa needs Windows 10 or 11, with the WebView2 runtime (built into Windows 11).

## Android

1. **Install `Voxa-2.0.0.apk`.** Open it on your phone and allow installing from your browser or file manager when asked.
2. **Open Voxa** and finish the checklist:
   - **Microphone:** allow it.
   - **Accessibility:** turn on the Voxa service. On Android 13 and later a downloaded app is greyed out at first: open **App info → ⋮ → Allow restricted settings**, then try again.
   - **Groq key:** paste it in.
3. **Tap any text field.** A thin pink tab appears on the right edge. It's never shown on password fields.
4. **Drag the tab inward and hold while you talk.** Let go to insert the text at your cursor.
   - Drag back to the edge to cancel.
   - Drag far out (past about 60% of the screen) and let go to lock hands-free. Tap to stop.

Voxa uses only Microphone and Accessibility. It doesn't need "Display over other apps".

## Build from source

**Windows** (needs the .NET SDK):

```
dotnet test native\Voxa.sln
powershell -ExecutionPolicy Bypass -File native\install.ps1
```

`install.ps1` builds a Release build and installs it like the setup does. To make the setup itself, build Release, then run NSIS: `makensis /DVERSION=2.0.0 native\installer\voxa.nsi` (output: `dist\Voxa-Setup-2.0.0.exe`). The design is in `native/DESIGN.md`.

**Android** (needs JDK 17+ and the Android SDK):

```
cd android
./gradlew :app:testDebugUnitTest :app:assembleDebug
```

The APK is at `android/app/build/outputs/apk/debug/app-debug.apk`. The design is in `android/DESIGN.md`.

**Signed release APK:** `powershell -ExecutionPolicy Bypass -File android\build-release.ps1` builds `app-release.apk` signed with the key in `%USERPROFILE%\.android-keys\voxa-release.jks` (alias `voxa`). It asks for the key's password and never stores it. The key isn't in the repo. Keep a backup: without it, updates can't be signed.

The original Electron app (`index.html`, `main.js`, `preload.js`) is still in the repo for reference.

## Privacy

Voxa runs on your device. Audio and text are sent to Groq only to be transcribed and cleaned up, using your own key. Nothing else is sent anywhere.
