# Voxa for Windows, native (no Electron)

## Why

Voxa on Windows is an Electron app that also runs two PowerShell helpers, one for the talk key and recording and one for the overlay. Measured idle on Jacob's PC (2026-12-14): about **580 MB** (Electron about 325 MB, PowerShell helpers about 255 MB). Jacob wants Voxa to be light, especially while he isn't using it, and doesn't like Electron. The goal is the same Voxa, with the same features, look and saved data, costing next to nothing at idle.

## Goals

- One native Windows process. Idle working set **under 50 MB** with the settings window closed. No PowerShell, no Electron, no background web page.
- Every feature people use today keeps working:
  - Hold-to-talk with any key or combo, and the key is swallowed so it doesn't type.
  - Hands-free double-tap lock and tap to stop, with a 600 s cap.
  - Microphone choice.
  - Groq Whisper, or a local command (`{file}` replaced by the WAV path).
  - Language.
  - The text pipeline: voice commands ("new line", "new paragraph", "press enter"), dictionary, snippets, backtrack, smart lists, the basic clean-up, AI clean-up via Groq chat in each style (Clean, Email, Chat, AI prompt, Notes, Custom, Raw), and Command Mode ("Hey Voxa…", which rewrites the selection or writes new text).
  - Paste at the cursor, then Enter when "press enter" was said.
  - Optional notification. History, stats and the Groq usage bars.
- The silence gate, silence trim and hallucination filter now in the desktop app (commit d029695) and the Android app, with the same rules and numbers.
- The overlay pill looks and behaves exactly like the current desktop overlay (commit 8feeba3): a flat #111110 152×42 pill, a pink mic dot, nine bars that are pink while recording and grey while working, fades, DPI-aware, per-pixel alpha. Its level now comes straight from the recorder's own audio instead of the Windows endpoint meter.
- **Data carries over.** Read and write the same `%USERPROFILE%\.voxa\voxa-data.json`, with the same shape `{cfg, hist, dict, snips, use}` and the same keys. Existing settings, dictionary, snippets, history and usage keep working, and the file stays compatible.
- **The settings window looks like today's app.** It's the same `index.html` design (sidebar, Home console, Features, History, Style, Dictionary, Snippets, Settings), shown in WebView2. The window is created when opened and fully destroyed when closed, so it costs nothing at idle.

## Non-goals

- macOS and Linux.
- The "Claude built-in dictation" engine. It only worked inside Claude's own window.
- The Claude-artifact plumbing in `index.html`: the permissions prompts, the "Install as app" banner and `window.claude.use`.
- Auto-update.
- A visual redesign beyond what exists now. The restyle Jacob was offered is a separate step.

## Anti-goals (a failure even if it works)

- Typing feels laggy anywhere. The keyboard hook has to return at once, and nothing slow runs on the hook thread.
- Higher idle memory or CPU than about 50 MB and about 0% CPU while idle.
- Lost or reset settings, dictionary, snippets or history.
- Anything sent anywhere except Groq. Audio and text go only to Groq, with the user's own key. The key is never logged.

## Approaches considered

- **A. Fully native C# app (chosen by Jacob).** One process handles everything. The settings UI is the existing page in WebView2, only while open. Idle is about 25 to 40 MB. It's the most work, because the text pipeline is rewritten in C#.
- **B. A light C# shell that keeps today's page running hidden** as the brain. It's about half the work, but idle is about 120 to 150 MB.
- **C. Tauri (Rust).** It's like B, plus a multi-GB Rust toolchain, and gives no gain on Windows.

## How it's built (decided)

- **Language and runtime:** C# with the installed .NET SDK, an SDK-style project targeting **.NET Framework 4.8** (`net48`). That ships with Windows, so no runtime install is needed. Use `LangVersion` latest. WinForms for the tray, the overlay and the settings host window.
- **WebView2** comes from the `Microsoft.Web.WebView2` NuGet package. The WebView2 runtime is already on Windows 11; this PC has 159.x.
  - The settings window hosts `index.html` from the app folder.
  - The page talks to the app over `chrome.webview.postMessage`, with JSON messages.
  - The page only shows and edits data. All dictation runs in C#.
- **Components (one process):**
  - **Tray:** icon, "Open Voxa", "Quit", and the tooltip shows the state.
  - **KeyHook:** a low-level keyboard hook on its own message-loop thread. It's a port of the C# inside today's `hold.ps1`: the key set, swallowing, the injected-key marker `0x564F5841`, and the 2.5 s stuck-key reset.
  - **Recorder:** the Windows `waveIn` API, 16 kHz mono 16-bit, on the chosen device (matched by the `waveInGetDevCaps` name, as today). It keeps the PCM in memory, gives a level to the overlay, and enforces the 0.4 s minimum.
  - **Overlay:** a port of the C# inside today's `overlay.ps1` (UpdateLayeredWindow).
  - **Pipeline:** a port of the desktop JS pipeline (`finish`, `voiceCmds`, `applyDict`, `applySnips`, `basic`, `fixTokens`, the MODES prompts, `SMART`, `NEEDAI`, `words`), plus SpeechGate and Hallucination. The JS in `index.html` is the source of truth for the exact rules and prompts. The Android `TextPipeline.kt` and its tests are a cross-check, not the source.
  - **Groq:** an HTTPS client for `audio/transcriptions` and `chat/completions`, with the same models, parameters, prompt hint and errors as today.
  - **Paster:** put the text on the clipboard, send Ctrl+V with the injected-key marker, then Enter if asked. Command Mode grabs the selection with Ctrl+C the same way today's `grabSelection` does.
  - **Store:** loads and saves `voxa-data.json` atomically (write a temp file, then replace). It keeps keys it doesn't know, keeps the 500-entry history cap, and records usage.
- **Install:** `dotnet build -c Release` produces a folder with `Voxa.exe`, `index.html`, the icon and the WebView2 DLLs. A PowerShell install script:
  - copies the folder to `%LOCALAPPDATA%\Programs\VoxaNative`
  - makes Start-menu and desktop shortcuts
  - offers to remove the old Electron Voxa, using its own uninstaller
  - starts Voxa

  Jacob runs it once. There's no Electron installer any more.
- **Start with Windows:** a tray menu toggle, off by default, using an HKCU Run key.

## Left to the builder

- Exact class and file layout under `native/`, and the internal threading, as long as no slow work runs on the hook thread or the UI thread.
- How much of `index.html` to cut versus keep. Its look must stay, and anything that drove recording goes. The Home console's talk button may trigger native recording over the bridge, or be removed. The builder's call, recorded in the plan.
- Whether the Home waveform animates from levels pushed over the bridge, or stays still.

## Decisions from the builder check (Claude's calls unless marked)

1. **The C# Store is the only writer** of `voxa-data.json`. The page never writes the file. It sends small change messages (for example `setCfg {key, value}`, `addDict`, `removeDict`, `addSnip`, `removeSnip`, `clearHistory`), and the app pushes the whole state back whenever it changes, including when a dictation finishes while the window is open. The page re-renders on every push.
2. **The `index.html` refactor is allowed.** Replace the `window.claude.use('desktop')` shim with a WebView2 bridge, and delete the page's recorder, pipeline, PowerShell scripts and process spawning. The look must not regress: compare screenshots of every view before and after.
3. **Controls that depend on Windows:**
   - The mic list comes from the app (waveIn names, truncated at 31 characters, as today). The saved name is matched the same way, and the default device is used when it's missing.
   - The hold-key picker stays in the page and applies at once, without a restart.
   - The permission, "Install as app" and "Allow access" banners are removed.
   - "Test paste in 3s", "Open Voxa folder" and "Refresh microphones" stay, as bridge calls.
   - Today there's no Groq key check, and none is added.
4. **The toggle hotkey (`cfg.hotkey`, default Ctrl+Shift+Space) stays.** It's reimplemented with `RegisterHotKey` and starts or stops a hands-free recording, as today.
5. **Privacy:**
   - **Fonts (Jacob's OK needed):** bundle Space Grotesk (SIL Open Font License) in the app folder, so the page never contacts Google.
   - WebView2's user-data folder goes in `%LOCALAPPDATA%\VoxaNative\WebView2`.
   - WebView2 is started with no extra telemetry flags. The page loads only local files.
6. **Paste works as today.** Voxa sets the clipboard to the text, sends Ctrl+V with the marker, and doesn't restore the old clipboard. If it fails, the text stays in history and a short tray notification says the paste failed. Windows run as administrator can't receive the paste, same as today, and the README says so.
7. **Engines:**
   - The local command runs through `cmd /c`, with `%VAR%` expanded and `{file}` replaced. The timeout is 180 s. The transcript is stdout cleaned the same way as today: strip `[timestamps]` and collapse whitespace.
   - Groq transcription times out at 60 s and chat at 25 s, with no retries. Error messages keep today's wording.
8. **Verification:**
   - A unit test project for the pipeline. Its expected outputs are produced by running today's JS functions in Node over a shared list of inputs, plus SpeechGate and Hallucination cases ported from the Android tests.
   - The overlay is checked against screenshots of the current one.
   - The idle target means a private working set under 50 MB, measured one minute after start, with the settings window closed.
   - The installed Electron Voxa may be stopped while testing, because two keyboard hooks would fight over the key.
9. **Single instance** via a named mutex. Opening Voxa a second time shows the settings window. The installer removes the old Electron Voxa and its shortcuts using its own uninstaller, and skips that step if the uninstaller isn't found. The native app's Run key is named `VoxaNative`.

The 600 s cap applies only to hands-free, and the 2.5 s stuck-key reset is ported as-is.
