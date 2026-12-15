# Voxa: free voice dictation for Windows

**Hold a key. Speak. Let go.** Clean text lands wherever your cursor is.
Use it for essays, code, and talking to your AI. You speak about 3x faster than you type.

## Get it for Windows

Build and install it from source with `install.ps1`. See *Windows (native)* below. There is no native release download yet.

## Features

Hold to talk · Hands-free (double-tap to lock) · Auto clean-up · Backtrack ("2, actually 3") · Smart lists · Voice commands ("new line", "press enter") · Command Mode ("Hey Voxa, make this formal") · Styles · Dictionary · Snippets · Any language · Mic picker · Usage bar

## Windows (native)

Voxa for Windows is a small native app (C#, .NET Framework 4.8, no Electron). It needs no extra runtime and uses the WebView2 runtime that ships with Windows 10/11.

**Build and install** (needs the .NET SDK):

```
powershell -ExecutionPolicy Bypass -File native\install.ps1
```

The script builds a Release build, installs to `%LOCALAPPDATA%\Programs\VoxaNative`, adds Start menu and desktop shortcuts named "Voxa", and starts the app. If the old Electron Voxa is installed, it asks "Remove the old Electron Voxa? (y/n)" and, on yes, runs its uninstaller silently. Two copies would fight over the talk key, so remove the old one.

**First use**

1. Open **Voxa** from the tray icon (right-click, *Open Voxa*).
2. **Paste a free Groq key** into Settings. Get one at [console.groq.com/keys](https://console.groq.com/keys).
3. **Pick your talk key.** Click the Talk key box and press the key you want. That key stops typing while it's bound, so choose one you never use.
4. **Hold the key, speak, release.** Your text pastes at the blinking cursor. Ctrl+Shift+Space toggles hands-free.

**Tray menu:** *Open Voxa*, *Start with Windows* (adds or removes a `VoxaNative` entry under the current user's Run key), *Quit*. Closing the settings window keeps Voxa running in the tray. Starting Voxa a second time just opens the settings window.

**Settings window:** the page for your key, style, dictionary, snippets and history. It exists only while it is open, so Voxa idles at a small memory footprint.

**Your data** is in `%USERPROFILE%\.voxa\voxa-data.json` (settings, history, dictionary, snippets, usage). Installing and uninstalling never touch it. Back it up by copying that file.

**Limit:** Windows blocks one app from sending keystrokes to an elevated one. If the window you dictate into runs as administrator, Voxa can't paste there unless Voxa is also run as administrator.

**Uninstall:**

```
powershell -ExecutionPolicy Bypass -File native\uninstall.ps1
```

This stops Voxa and removes the install folder, the shortcuts, the startup entry and the WebView2 cache. `~\.voxa` stays.

**Build only, and tests:**

```
dotnet build native\Voxa.sln -c Release   # output: native\Voxa\bin\Release\net48
dotnet test native\Voxa.Tests
```

## Privacy

Voxa runs on your PC. Audio is sent to Groq only to be transcribed, using your own key.
