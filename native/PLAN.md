# Voxa Native (Windows, no Electron) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the Electron app and its PowerShell helpers with one native Windows process that does everything Voxa does today, using under 50 MB at idle.

**Architecture:** A C# WinForms tray app targeting .NET Framework 4.8 owns the keyboard hook, recording, overlay, transcription, the text pipeline, pasting and the data file. The settings window is today's `index.html`, refactored to talk to the app over a WebView2 message bridge. It is created when opened and disposed when closed.

**Tech Stack:** C# (LangVersion latest) with the installed .NET SDK 10, `net48`, WinForms, Win32 (`SetWindowsHookEx`, `waveIn*`, `UpdateLayeredWindow`, `SendInput`, `RegisterHotKey`), `Microsoft.Web.WebView2` NuGet, xUnit test project, Node (for generating golden test data only).

**Spec:** `native/DESIGN.md`. Read it with the plan; its "Decisions from the builder check" section is binding.

## Global Constraints

- Target `net48`. No other runtime install. Output `Voxa.exe` (WinExe). The app folder is `native/Voxa/`, tests are in `native/Voxa.Tests/`, and the web UI is in `native/Voxa/web/`.
- The data file is `%USERPROFILE%\.voxa\voxa-data.json`, shape `{cfg, hist, dict, snips, use}`. Unknown keys are preserved. The C# `Store` is the only writer, and it writes atomically (temp file, then replace). History is capped at 500, newest first.
- The behaviour source of truth is the JS in the repo-root `index.html` at commit `d029695`: functions `voiceCmds`, `applyDict`, `applySnips`, `basic`, `fixTokens`, `words`, `finish`, `groqChat`, `transcribe`, `rawTranscribe`, `grabSelection`, `paste`, and the consts `MODES`, `FILL`, `SMART`, `NEEDAI`. Prompts and strings are copied verbatim.
- Groq:
  - Transcription: `POST https://api.groq.com/openai/v1/audio/transcriptions`, model `whisper-large-v3-turbo`, `response_format=text`, `language` unless `auto`, and `prompt` = the dict `to` values joined `", "`, filtered to `[\w ,.\-]`, max 400 characters. Timeout 60 s.
  - Chat: `.../chat/completions`, model `openai/gpt-oss-120b` when "big" (email and custom) and `openai/gpt-oss-20b` otherwise, `temperature 0.2`, `reasoning_effort low`, `max_completion_tokens 2000`. Timeout 25 s. After 2 failures, that model is skipped for the session. A key is valid only if it matches `^[A-Za-z0-9_\-]{20,}$`.
  - Use TLS 1.2+.
- SpeechGate: frames of 480 samples. Speech means the loudest frame RMS ≥ 600 and ≥ 8 frames at RMS ≥ 400. Trim keeps 4800 samples of padding. Hallucination: same rules as `isJunk`/`stripTrailingEcho` in `index.html` d029695.
- The injected-key marker is `0x564F5841` (dwExtraInfo) on every key Voxa sends. The hook ignores marked keys.
- The overlay is pixel-equivalent to `OVERLAY_PS` at d029695: 152×42 at 96 dpi scaled by DPI, #111110, pink #FF2E93 dot, 9 bars, grey (150,150,145) while working, fade in +0.25 and out −0.2 per 33 ms frame, centered 26 px (scaled) above the taskbar's working area.
- Never log the Groq key. Audio and text go only to Groq. The page loads only local files, with Space Grotesk bundled.
- Single instance via a named mutex `VoxaNative.SingleInstance`. A second launch signals the first to open settings, then exits.
- Commit by path on branch `native`. Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Never push.

## Review Focus

1. **Typing latency:** the hook callback must only update key state and post to another thread. A blocked UI thread must never delay keystrokes in other apps.
2. **A key released while the app is busy** (transcribing): a second press must not start a parallel recording, matching `holdSkip` in the JS.
3. **A settings window open during a dictation:** history must appear in the window without the page overwriting it. The Store is the only writer, and the page only sends patches.
4. **Mic name truncated at 31 characters**, or the mic unplugged: the recording falls back to the default device with a logged warning instead of failing.
5. **A Groq error or no network:** the user sees today's message wording, nothing is pasted, and the app returns to idle (overlay hidden).

---

### Task 1: Scaffold, single instance, tray, Store

**Files:**
- Create: `native/Voxa.sln`, `native/Voxa/Voxa.csproj`, `native/Voxa/Program.cs`, `native/Voxa/TrayApp.cs`, `native/Voxa/Store.cs`, `native/Voxa/Log.cs`, `native/Voxa/voxa.ico` (copy `build/icon.ico`)
- Create: `native/Voxa.Tests/Voxa.Tests.csproj` (xUnit, net48), `native/Voxa.Tests/StoreTests.cs`
- Create: `native/.gitignore` (`bin/ obj/`)

**Interfaces:**
- Produces:
  - `class Store`:
    - `Store(string path)`, `JObject Data`, `JObject Cfg`
    - `void Load()`, `void Save()` (debounced 250 ms, atomic), `void SaveNow()`
    - `void Patch(string op, JToken arg)` for ops `setCfg{key,value}`, `addDict{from,to}`, `removeDict{index}`, `addSnip{trigger,text}`, `removeSnip{index}`, `clearHistory`
    - `void AddHistory(JObject h)`, `void AddUsage(long t, double secs)`
    - `event Action Changed`
  - Use Newtonsoft.Json (`Newtonsoft.Json` NuGet). `Store` fills missing cfg keys with today's defaults from `index.html` `load()`.
  - `static class Log`: `Log.Write(string)` appends to a ring buffer of 200 lines plus `%USERPROFILE%\.voxa\native.log` (max 256 KB, rolled). `Log.Lines` exists for the page's Diagnostics.
  - `TrayApp : ApplicationContext` with the tray icon, menu "Open Voxa" / "Start with Windows" (HKCU Run value `VoxaNative`) / "Quit", and `ShowSettings()` (stub until Task 5).

- [ ] **Step 1: Write failing StoreTests.** `LoadsExistingFileAndKeepsUnknownKeys` (a fixture with an extra top-level key `zzz` survives `SaveNow`). `FillsMissingCfgDefaults` (`mode` = `clean`, `wake` = `Voxa`, `hands` = true). `PatchSetCfgSavesAtomically` (no `.tmp` left behind, and the file parses). `HistoryCappedAt500NewestFirst`. `RemoveDictByIndex`.
- [ ] **Step 2:** `dotnet test native/Voxa.sln`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement** the Store, Log, TrayApp and Program. Program takes the mutex, and on a second instance it signals through a named `EventWaitHandle` `VoxaNative.Show` that the first instance waits on.
- [ ] **Step 4:** `dotnet test`. Expected: PASS. `dotnet build -c Release` produces `native/Voxa/bin/Release/net48/Voxa.exe`.
- [ ] **Step 5: Commit.**

### Task 2: Text pipeline, SpeechGate, Hallucination (golden-tested against the JS)

**Files:**
- Create: `native/tools/golden.js` (extracts the JS functions from `index.html` and writes `native/Voxa.Tests/golden.json`)
- Create: `native/Voxa/Pipeline.cs`, `native/Voxa/SpeechGate.cs`, `native/Voxa/Hallucination.cs`
- Test: `native/Voxa.Tests/PipelineGoldenTests.cs`, `native/Voxa.Tests/SpeechGateTests.cs`, `native/Voxa.Tests/HallucinationTests.cs`

**Interfaces:**
- Consumes: `Store.Cfg`, the dict/snips arrays.
- Produces:
  - `static class Pipeline`:
    - `VoiceResult VoiceCmds(string raw)` (`.Text`, `.Enter`)
    - `string ApplyDict(string s, IList<(string from,string to)> d)`, `string ApplySnips(string s, IList<(string trigger,string text)> n)`
    - `string Basic(string s)`, `string FixTokens(string s)`, `int Words(string s)`
    - `bool NeedsAi(string s)` (the NEEDAI test)
    - `string CleanPrompt(string mode, string custom, string s, IEnumerable<string> terms)`, the exact prompt `finish` builds
    - `(bool isCommand, string instruction) Wake(string raw, string wake)`
    - `string CommandPrompt(string instruction, string selection)`
    - `string TrailingBreaks(ref string s)`, the `[[NL]]`/`[[NP]]` trailing handling
  - `static class SpeechGate`: `Stats Analyze(short[] pcm)` (`.Max`, `.Voiced`, `.First`, `.Last`, `.Speech`), `short[] Trim(short[] pcm, Stats s)`.
  - `static class Hallucination`: `bool IsJunk(string s, IList<string> hints)`, `string StripTrailingEcho(string s, IList<string> hints)`.

- [ ] **Step 1: Write `native/tools/golden.js`.** Load `index.html`, pull out the function bodies and consts named in Global Constraints with a regex, `eval` them with a stub `st` (default dict and snips from `load()`), and run every function over a fixed input list of at least 60 phrases. Cover fillers, "new line", "new paragraph", "press enter", trailing breaks, backtrack ("actually"), number lists, dict and snips hits, case, punctuation, the wake phrase with and without a selection, every mode's prompt, and the junk and echo cases from the Android tests. Write `golden.json` as `[{fn, args, expected}]`.
- [ ] **Step 2:** `node native/tools/golden.js`. Expected: `golden.json` written, with N cases (print N).
- [ ] **Step 3: Write `PipelineGoldenTests`.** One xUnit `[Theory]` reads `golden.json` and dispatches on `fn` to the C# methods, asserting exact string equality. Also write `SpeechGateTests` (zeros → false, 440 Hz amplitude 3000 → true, one loud 480-sample click → false, 1 s silence + 1 s tone + 2 s silence trims to 24000..26400 samples) and `HallucinationTests` (the cases in `native/DESIGN.md` §Goals via `index.html` d029695: "Claude Code. Claude Code. Claude Code. C 12" → junk, "Thank you." → not junk, "n8n GoHighLevel" → not junk, the strip example).
- [ ] **Step 4:** `dotnet test`. Expected: FAIL.
- [ ] **Step 5: Implement.** JS regexes map to .NET `Regex` with `RegexOptions.IgnoreCase | CultureInvariant`. `\b` and `\p{L}` behave the same for these inputs. If a golden case differs only because of a JS-vs-.NET regex difference, fix the C# to match the JS output.
- [ ] **Step 6:** `dotnet test`. Expected: PASS, all golden cases.
- [ ] **Step 7: Commit.**

### Task 3: Engines: Groq client, local command, usage

**Files:**
- Create: `native/Voxa/Groq.cs`, `native/Voxa/LocalEngine.cs`, `native/Voxa/Wav.cs`
- Test: `native/Voxa.Tests/GroqTests.cs`, `native/Voxa.Tests/WavTests.cs`

**Interfaces:**
- Produces:
  - `class Groq`:
    - `Groq(Func<string> key, HttpMessageHandler handler = null)`
    - `Task<string> Transcribe(byte[] wav, string lang, string hint, CancellationToken ct)`: throws `VoxaException` with today's message text
    - `Task<string> Chat(string prompt, bool big, CancellationToken ct)`: returns null when skipped (bad key or 2 failures)
  - `static class LocalEngine`: `Task<string> Run(string cmdTemplate, string wavPath, CancellationToken ct)` (cmd /c, env-expanded, 180 s, strips `[timestamps]`, collapses whitespace).
  - `static class Wav`: `byte[] Encode(short[] pcm)` (16 kHz mono 16-bit, 44-byte header), `short[] Decode(byte[] wav)` (finds the `data` chunk).

- [ ] **Step 1: Write failing tests.**
  - `TranscribeSendsMultipartFields`: a fake handler captures the request and asserts the URL, the bearer header, and the fields model/response_format/language/prompt/file.
  - `TranscribeOmitsLanguageForAuto`.
  - `ChatPicks120bWhenBig`.
  - `ChatSkipsAfterTwoFailures`.
  - `ChatReturnsNullForBadKey`.
  - `WavRoundTrip`.
  - `DecodeFindsDataAfterExtraChunk` (a `LIST` chunk before `data`, as MCI writes).
- [ ] **Step 2:** `dotnet test`. Expected: FAIL.
- [ ] **Step 3: Implement** with `HttpClient`, plus `ServicePointManager.SecurityProtocol |= Tls12`. Build the multipart body with `MultipartFormDataContent`.
- [ ] **Step 4:** `dotnet test`. Expected: PASS.
- [ ] **Step 5: Commit.**

### Task 4: Native dictation: hook, recorder, overlay, paster, controller

**Files:**
- Create: `native/Voxa/KeyHook.cs`, `native/Voxa/Recorder.cs`, `native/Voxa/Overlay.cs`, `native/Voxa/Paster.cs`, `native/Voxa/Hotkey.cs`, `native/Voxa/Dictation.cs`
- Modify: `native/Voxa/TrayApp.cs` (create and own the Dictation controller, and set the tray tooltip and icon from its state)
- Test: `native/Voxa.Tests/HoldLogicTests.cs`

**Interfaces:**
- Consumes: Store, Pipeline, SpeechGate, Hallucination, Groq, LocalEngine, Wav, Log.
- Produces:
  - `class KeyHook`:
    - `Start(int[] vks)`, `SetKeys(int[] vks)` (live), `event Action<bool> ActiveChanged` (raised off the hook thread through a queue), `Stop()`
    - A port of `KH` in `HOLD_PS`: swallowing, the marker, `IdleMs` and the 2.5 s reset.
  - `static class HoldLogic`: a pure state machine ported from the `HOLD_PS` main loop, with `Step(bool active, int nowMs, bool lockEnabled) → HoldEvent` (None/Start/Stop/Lock). It covers the 300 ms tap, the 700 ms double-tap lock and the 600 000 ms cap.
  - `class Recorder`: `static IList<string> Devices()` (waveIn names), `Start(string micName)`, `float Level` (0..1 from the last buffer's peak, same mapping as the OVERLAY_PS meter), `short[] Stop()`.
  - `class Overlay`: `SetState(OverlayState Idle|Rec|Busy)`, `float Level` input. A port of the `Pill` class in OVERLAY_PS, using a WinForms timer at 33 ms on the UI thread.
  - `static class Paster`: `bool Paste(string text)` (STA clipboard set, retried 5×, then Ctrl+V by `SendInput` with the marker), `void Enter()`, `string GrabSelection()` (set the clipboard to " ", Ctrl+C, wait 180 ms, read it back).
  - `class Hotkey`: `RegisterHotKey` for `cfg.hotkey` (parse the `CmdOrCtrl+Shift+Space` format) → `event Action Pressed`.
  - `class Dictation`:
    - The phase is idle/rec/busy, with `holdSkip` semantics.
    - `Process(short[] pcm)`: the 0.4 s minimum → gate → trim → engine → strip/junk → `Finish(raw, secs)`.
    - `Finish` is a port of JS `finish`: wake/command mode, voiceCmds, snips/dict, ai, history and usage, paste, enter, notification. It shows today's toasts as tray balloon tips.
    - `event Action<string> PhaseChanged`, `Task TestPaste()`.

- [ ] **Step 1: Write failing `HoldLogicTests`.**
  - A hold of 1000 ms gives Start, then Stop.
  - A tap under 300 ms then a second tap within 700 ms gives Lock (when enabled). The next press after that gives Stop.
  - Lock disabled: a double tap is two short recordings.
  - Locked for over 600 000 ms gives Stop.
- [ ] **Step 2:** `dotnet test`. Expected: FAIL.
- [ ] **Step 3: Implement all components.**
  - The hook thread only records state and enqueues. `Dictation` runs engine calls with `Task.Run` and marshals back through the TrayApp `SynchronizationContext`.
  - Recorder: `waveInOpen` with `CALLBACK_FUNCTION`, or an event and a dedicated thread, with 4 buffers of 100 ms. Device by exact name, else by prefix match, else the default (`WAVE_MAPPER`) with `Log.Write("selected microphone not found, using default")`.
- [ ] **Step 4:** `dotnet test`. Expected: PASS.
- [ ] **Step 5: Manual check on this PC.**
  - Stop the Electron Voxa (`Get-Process Voxa | Stop-Process`, plus its `~\.voxa\*.ps1` PowerShell children).
  - Run `native/Voxa/bin/Release/net48/Voxa.exe`.
  - Focus Notepad, hold the talk key in silence: the overlay shows and fades, "Heard nothing", nothing is typed.
  - Normal typing of the talk key elsewhere is swallowed only while it's held as the combo.
  - Ask the user to dictate one sentence and confirm it's pasted.
  - Record the results in the report.
- [ ] **Step 6: Commit.**

### Task 5: Settings window: WebView2 host, bridge, refactored page

**Files:**
- Create: `native/Voxa/SettingsWindow.cs`, `native/Voxa/Bridge.cs`, `native/Voxa/web/index.html` (from the repo-root `index.html`), `native/Voxa/web/bridge.js`, `native/Voxa/web/fonts/SpaceGrotesk-*.woff2` (downloaded from Google Fonts, weights 400/500/600/700, with its `OFL.txt`)
- Modify: `native/Voxa/Voxa.csproj` (copy `web/**` to the output, and reference `Microsoft.Web.WebView2`), `native/Voxa/TrayApp.cs` (`ShowSettings`)

**Interfaces:**
- Consumes: Store (`Patch`, `Changed`), Dictation (`PhaseChanged`, `TestPaste`), Recorder.Devices, Log.Lines, KeyHook.SetKeys, Hotkey.
- Produces the bridge protocol (JSON over `chrome.webview.postMessage`):
  - page → app:
    - `{type:"ready"}`
    - `{type:"patch", op, arg}`
    - `{type:"openFolder"}`
    - `{type:"refreshMics"}`
    - `{type:"testPaste"}`
    - `{type:"toggle"}` (the Home talk button runs `Dictation` start/stop)
  - app → page:
    - `{type:"state", data:{cfg,hist,dict,snips,use}, phase, mics:[...], keyReady:bool, log:[...]}`, sent on ready and on every Store/phase change, throttled to 10 per second
    - `{type:"toast", text}`

- [ ] **Step 1: Take before screenshots.** Serve the repo-root `index.html` (`python -m http.server --bind 127.0.0.1`) and screenshot every view (Home, Features, History, Style, Dictionary, Snippets, Settings) in the browser pane at 1040×720. Save them to `native/screens/before-*.png` (git-ignored).
- [ ] **Step 2: Download the fonts.** Download Space Grotesk woff2 files and OFL.txt from Google Fonts. Replace the Google Fonts `<link>` with local `@font-face` rules.
- [ ] **Step 3: Refactor `web/index.html`.**
  - `bridge.js` replaces the `window.claude.use` shim. `st` is filled only from `state` messages.
  - `save()` becomes patch sends.
  - Delete `HOLD_PS`, `PASTE_PS`, `OVERLAY_PS`, `PS1`, the recorder, transcription, pipeline, paste, the permissions/install banners and the `builtin` engine option.
  - Keep every view's markup and CSS unchanged.
  - The Home talk button sends `toggle`, and its state follows `phase`.
  - The waveform stays still.
- [ ] **Step 4: Host the page.** `SettingsWindow` is a WinForms Form (1040×720, min 380×560, icon) with a WebView2. Its user data folder is `%LOCALAPPDATA%\VoxaNative\WebView2`. It loads via `SetVirtualHostNameToFolderMapping("voxa.local", webDir)` → `https://voxa.local/index.html`. Closing the window disposes the form and the WebView2.
- [ ] **Step 5: Verify.**
  - Run the app and open settings. Screenshot each view (Windows capture of the form) as `after-*.png` and compare with before: same layout, fonts and colours.
  - Change the mode, add and remove a dict entry, and change the talk key. Confirm `voxa-data.json` updates and the new key works without a restart.
  - Close the window, wait 60 s, then read the private working set: `(Get-Process Voxa).PrivateMemorySize64` < 50 MB. Record the number.
- [ ] **Step 6: Commit.**

### Task 6: Install script, README, end-to-end

**Files:**
- Create: `native/install.ps1`, `native/uninstall.ps1`
- Modify: `README.md` (a "Windows (native)" section replacing the Electron instructions), `native/PLAN.md` (record results)

**Interfaces:**
- Consumes: the Release build folder.

- [ ] **Step 1: Write `install.ps1`.**
  - It builds if needed (`dotnet build -c Release`).
  - It stops a running native Voxa.
  - It copies `bin/Release/net48/*` to `%LOCALAPPDATA%\Programs\VoxaNative`.
  - It creates Start-menu and desktop shortcuts named "Voxa".
  - If the Electron Voxa uninstaller (`%LOCALAPPDATA%\Programs\voxa\Uninstall Voxa.exe`) exists, it asks "Remove the old Electron Voxa? (y/n)" and runs it with `/S` on yes.
  - It starts `Voxa.exe`.
- [ ] **Step 2: Write `uninstall.ps1`.** It stops the app, removes the folder, shortcuts and the `VoxaNative` Run value, and leaves `~\.voxa` alone.
- [ ] **Step 3: README.** Cover build, install, the tray, the settings window, data location, and the admin-window paste limit.
- [ ] **Step 4: End-to-end.** Run `install.ps1` in the user's own terminal (run_in_terminal), not the sandboxed shell. The user answers the prompt. Confirm with the user: a silent hold gives "Heard nothing", a dictation pastes, the style and dictionary apply, the Ctrl+Shift+Space toggle works, the overlay looks the same, and the idle memory figure is reported.
- [ ] **Step 5: Commit.**

## Results (2026-12-15)

- All 6 tasks done and reviewed; final whole-branch review fixes applied (Groq skip expiry, settings save-on-type and flush on close, local engine timeout, guarded quit, Command Mode selection grab).
- Tests: 1234 passing (`dotnet test native/Voxa.sln`), including 1111 golden cases generated from the old JS.
- Installed on Jacob's PC with `install.ps1`; the Electron Voxa was removed by its own uninstaller.
- Idle memory: 28 MB private (Electron + helpers: about 580 MB). Settings window closed: 35 MB a minute after closing.
- Checked live by Jacob: dictation, silence ("Heard nothing"), Command Mode in Windows 11 Notepad (rewrite a selection, and write at the cursor).
- Known: faint dots in the Home console gradient under WebView2 on this PC (CSS unchanged; not reproducible in headless Edge).
