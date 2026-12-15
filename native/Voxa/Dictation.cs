using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Voxa
{
    /// <summary>
    /// The dictation controller: hold key, hotkey toggle, recorder, overlay, engines, pipeline and paste.
    /// Threading: all state lives on the UI thread. The hook raises key changes on its own dispatcher
    /// thread and they are posted here; engine calls, paste and selection grabs run with Task.Run and
    /// their awaits come back to the UI SynchronizationContext.
    /// </summary>
    public sealed class Dictation : IDisposable
    {
        public const string Idle = "idle", Rec = "rec", Busy = "busy";
        public const int StuckMs = 2500, ToggleCapMs = HoldLogic.CapMs;
        static readonly Regex KeyRe = new Regex(@"^[A-Za-z0-9_\-]{20,}$", RegexOptions.CultureInvariant);

        readonly Store store;
        readonly SynchronizationContext ui;
        readonly Groq groq;
        readonly KeyHook hook = new KeyHook();
        readonly Recorder rec = new Recorder();
        readonly Overlay overlay = new Overlay();
        readonly Hotkey hotkey = new Hotkey();
        readonly HoldLogic hold = new HoldLogic();
        readonly System.Windows.Forms.Timer holdTimer = new System.Windows.Forms.Timer { Interval = 100 };
        readonly System.Windows.Forms.Timer capTimer = new System.Windows.Forms.Timer { Interval = ToggleCapMs };
        string phase = Idle;
        bool holdSkip, disposed, shuttingDown, holdPaused;
        string lastHotkey; // the cfg.hotkey last tried, so a failure is reported once per change
        readonly int uiThread;
        Task pending = Task.CompletedTask;
        int[] keys = new int[0];

        /// <summary>"idle", "rec" or "busy". Raised on the UI thread.</summary>
        public event Action<string> PhaseChanged;
        /// <summary>Today's toasts, word for word. Raised on the UI thread.</summary>
        public event Action<string> Toast;
        /// <summary>The optional "Pasted N words" notification.</summary>
        public event Action<string> Notify;
        /// <summary>Toggle found no working engine ("Finish engine setup first.").</summary>
        public event Action OpenSettingsRequested;

        public string Phase => phase;
        /// <summary>The keyboard hook is installed.</summary>
        public bool KeyReady => hook.Ready;
        public string HotkeyRegistered => hotkey.Current;

        /// <summary>Create on the UI thread (it owns the overlay and the hotkey window).</summary>
        public Dictation(Store store, Groq groq = null)
        {
            this.store = store;
            ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Dictation must be created on the UI thread");
            uiThread = Thread.CurrentThread.ManagedThreadId;
            this.groq = groq ?? new Groq(() => store.GetCfg<string>("groqKey"));
            overlay.LevelSource = () => rec.Level;
            holdTimer.Tick += (s, e) => HoldTick();
            capTimer.Tick += (s, e) => { capTimer.Stop(); if (phase == Rec) { Log.Write("hands-free cap reached"); StopAndProcess(false); } };
            hotkey.Pressed += Toggle;
            hook.ActiveChanged += a => { int now = Environment.TickCount; ui.Post(_ => OnKey(a, now), null); };
        }

        public void Start()
        {
            keys = HoldVks();
            hook.Start(keys);
            if (hook.Ready) Log.Write("key hook ready for " + string.Join("+", store.GetCfg<string[]>("holdKeys") ?? new string[0]));
            RegisterHotkey();
        }

        int[] HoldVks() => (store.GetCfg<string[]>("holdKeys") ?? new string[0]).Select(KeyHook.VkOf).Where(v => v != 0).Take(3).ToArray();
        bool Hands => store.GetCfg<bool?>("hands") != false;

        /// <summary>Re-reads holdKeys and hotkey from the Store and applies any change at once. UI thread.</summary>
        public void ApplyConfig()
        {
            var k = HoldVks();
            if (!k.SequenceEqual(keys)) { keys = k; if (!holdPaused) hook.SetKeys(k); Log.Write("talk key set to " + string.Join("+", store.GetCfg<string[]>("holdKeys") ?? new string[0])); }
            var hk = store.GetCfg<string>("hotkey") ?? "";
            if (hk != lastHotkey && !holdPaused) RegisterHotkey();
        }

        /// <summary>
        /// While the settings page captures a new talk key: the hook stops watching (and swallowing) the old
        /// key and the toggle hotkey is released, so pressing them only reaches the page. UI thread.
        /// </summary>
        public void PauseHold(bool on)
        {
            if (disposed || holdPaused == on) return;
            holdPaused = on;
            if (on) { hook.SetKeys(new int[0]); hotkey.Unregister(); Log.Write("talk key paused while a new one is picked"); }
            else { hook.SetKeys(keys); RegisterHotkey(); Log.Write("talk key resumed"); }
        }

        void RegisterHotkey()
        {
            var hk = store.GetCfg<string>("hotkey") ?? "";
            lastHotkey = hk;
            if (hk.Length == 0) { hotkey.Unregister(); return; }
            switch (hotkey.Register(hk))
            {
                case HotkeyResult.Taken: Say("That hotkey is taken. Try another in Settings."); break;
                case HotkeyResult.Invalid: Say("Hotkey not set: \"" + hk + "\" is not a valid shortcut"); break;
            }
        }

        void Say(string m) { Log.Write(m); if (!disposed) Toast?.Invoke(m); }

        void SetPhase(string p)
        {
            if (disposed || phase == p) return;
            phase = p;
            overlay.SetState(p == Rec ? OverlayState.Rec : p == Busy ? OverlayState.Busy : OverlayState.Idle);
            PhaseChanged?.Invoke(p);
        }

        // ---------- hold key ----------

        void OnKey(bool a, int now)
        {
            if (disposed || shuttingDown) return;
            Handle(hold.Step(a, now, Hands));
        }

        void HoldTick()
        {
            if (hold.Active && hold.On && !hold.Locked && hook.Ready && hook.IdleMs > StuckMs)
            {
                Log.Write("stuck key reset");
                hook.Reset(); // the hook then reports Active=false, which stops the recording
                return;
            }
            Handle(hold.Step(hold.Active, Environment.TickCount, Hands));
        }

        void Handle(HoldEvent e)
        {
            switch (e)
            {
                case HoldEvent.Start:
                    Log.Write("key down");
                    if (phase == Idle) { holdSkip = false; BeginRecording(); }
                    else holdSkip = true;
                    break;
                case HoldEvent.Lock:
                    Log.Write("hands-free");
                    // A double tap while busy: nothing is recording, so the lock must not eat the next press.
                    if (phase != Rec) { holdSkip = false; ResetHold(); }
                    break;
                case HoldEvent.Stop:
                    Log.Write("key released");
                    if (holdSkip || phase != Rec) holdSkip = false;
                    else StopAndProcess(true);
                    break;
            }
            if (hold.On) holdTimer.Start(); else holdTimer.Stop();
        }

        // ---------- toggle (hotkey, settings talk button) ----------

        /// <summary>Starts a hands-free recording if idle, stops it if recording, ignored while busy. Any thread.</summary>
        public void Toggle()
        {
            if (Thread.CurrentThread.ManagedThreadId != uiThread) { ui.Post(_ => Toggle(), null); return; }
            if (disposed || shuttingDown || phase == Busy) return;
            if (phase == Rec) { StopAndProcess(false); return; }
            if (!EngineOk()) { Say("Finish engine setup first."); OpenSettingsRequested?.Invoke(); return; }
            if (BeginRecording()) capTimer.Start();
        }

        bool EngineOk()
        {
            var engine = store.GetCfg<string>("engine");
            if (engine == "groq") return KeyRe.IsMatch(store.GetCfg<string>("groqKey") ?? "");
            if (engine == "local") return !string.IsNullOrEmpty(store.GetCfg<string>("localCmd"));
            return false;
        }

        bool BeginRecording()
        {
            try { rec.Start(store.GetCfg<string>("mic")); }
            catch (Exception e) { ResetHold(); SetPhase(Idle); Say("Microphone unavailable: " + e.Message); return false; }
            SetPhase(Rec);
            return true;
        }

        /// <summary>A recording ended without the talk key: a locked hold must not swallow the next press.</summary>
        void ResetHold()
        {
            hold.Reset();
            holdTimer.Stop();
        }

        void StopAndProcess(bool fromHold)
        {
            capTimer.Stop();
            if (!fromHold) ResetHold();
            SetPhase(Busy);
            short[] pcm;
            try { pcm = rec.Stop(); }
            catch (Exception e) { SetPhase(Idle); Say("Something went wrong: " + e.Message); return; }
            pending = Process(pcm, fromHold);
        }

        // ---------- processing ----------

        /// <summary>holdProcess (fromHold) or stop(): 0.4 s minimum, gate, trim, engine, filters, then Finish. UI thread.</summary>
        public async Task Process(short[] pcm, bool fromHold = true)
        {
            SetPhase(Busy);
            int t1 = Environment.TickCount;
            try
            {
                double secs = (pcm?.Length ?? 0) / (double)Recorder.Rate;
                Log.Write("recorded " + secs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s");
                if (secs < .4)
                {
                    SetPhase(Idle);
                    if (!fromHold) Say("Too short — hold on a moment longer.");
                    return;
                }
                var snap = store.Snapshot();
                var raw = await Task.Run(() => Transcribe(pcm, snap));
                Log.Write("heard in " + unchecked(Environment.TickCount - t1) + " ms (" + raw.Length + " chars)");
                if (raw.Length == 0)
                {
                    SetPhase(Idle);
                    Say(fromHold ? "Heard nothing." : "Heard nothing. Check your microphone.");
                    return;
                }
                await Finish(raw, secs, t1);
            }
            catch (Exception e)
            {
                SetPhase(Idle);
                Say("Something went wrong: " + e.Message);
            }
        }

        /// <summary>transcribe(): the speech gate, trim, the engine, the trailing-echo strip and the junk filter. "" = nothing heard.</summary>
        async Task<string> Transcribe(short[] pcm, JObject snap)
        {
            var cfg = (JObject)snap["cfg"];
            var hints = Pipeline.DictOf(snap["dict"]).Select(d => d.to).ToList();
            var sp = SpeechGate.Analyze(pcm);
            Log.Write("speech check: loudest " + Math.Round(sp.Max) + ", voiced frames " + sp.Voiced);
            if (!sp.Speech) { Log.Write("no speech, not sent"); return ""; }
            var wav = Wav.Encode(SpeechGate.Trim(pcm, sp));
            string o;
            if ((string)cfg["engine"] == "groq")
                o = await groq.Transcribe(wav, (string)cfg["lang"] ?? "en", string.Join(", ", hints), CancellationToken.None).ConfigureAwait(false);
            else
            {
                var f = Path.Combine(Log.DataDir, "rec.wav");
                Directory.CreateDirectory(Log.DataDir);
                File.WriteAllBytes(f, wav);
                o = await LocalEngine.Run((string)cfg["localCmd"] ?? "", f, CancellationToken.None).ConfigureAwait(false);
            }
            o = Hallucination.StripTrailingEcho(o ?? "", hints);
            if (Hallucination.IsJunk(o, hints)) { Log.Write("dropped made-up text (" + o.Length + " chars)"); return ""; }
            return o;
        }

        /// <summary>The AI reply; null when skipped or failed, "" when the model replied with nothing.</summary>
        async Task<string> Ai(string prompt, bool big, string engine)
        {
            if (engine != "groq") return null;
            try
            {
                var t = await Task.Run(() => groq.Chat(prompt, big, CancellationToken.None));
                if (t != null && t.Trim().Length == 0) { Log.Write("fast cleanup: empty reply"); return ""; }
                return t;
            }
            catch (Exception e) { Log.Write("fast cleanup failed: " + e.Message); }
            return null;
        }

        /// <summary>finish() from index.html: Command Mode or the text pipeline, history and usage, paste, Enter, notification.</summary>
        async Task Finish(string raw, double secs, int t1)
        {
            var snap = store.Snapshot();
            var c = (JObject)snap["cfg"];
            string mode = (string)c["mode"] ?? "clean", engine = (string)c["engine"] ?? "";
            var dict = Pipeline.DictOf(snap["dict"]);
            var snips = Pipeline.SnipsOf(snap["snips"]);
            int tf = Environment.TickCount;
            var d = Pipeline.Decide(raw, mode, Bool(c["aiClean"]), (string)c["custom"] ?? "", (string)c["wake"] ?? "", dict, snips);
            string output;
            if (d.IsCommand)
            {
                var sel = await Task.Run(() => Paster.GrabSelection());
                output = await Ai(Pipeline.CommandPrompt(d.Instruction, sel), true, engine);
                if (output == null)
                {
                    SetPhase(Idle);
                    Say(engine == "groq" ? "Command Mode could not reach Groq. Check your key and try again." : "Command Mode needs the Groq engine. Pick it in Settings.");
                    return;
                }
                if (output.Length == 0)
                {
                    Log.Write("command mode: empty reply (selection " + sel.Length + " chars)");
                    SetPhase(Idle);
                    Say("Voxa couldn't do that. Select the text you want changed and try again.");
                    return;
                }
            }
            else if (d.NeedsAi)
            {
                var ai = await Ai(d.Prompt, d.Big, engine);
                output = Pipeline.AfterAi(d, string.IsNullOrEmpty(ai) ? null : ai, dict); // blank = no AI result
            }
            else output = d.Local;

            long t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            int words = Pipeline.Words(output);
            store.AddHistory(new JObject { ["t"] = t, ["raw"] = raw, ["out"] = output, ["words"] = words, ["rw"] = Pipeline.Words(raw), ["secs"] = secs, ["mode"] = c["mode"]?.DeepClone() ?? mode });
            if (engine == "groq") store.AddUsage(t, secs);

            if (Bool(c["autoPaste"]))
            {
                int tp = Environment.TickCount;
                string err = null;
                bool ok = await Task.Run(() => Paster.Paste(output, out err));
                if (!ok) Say("Paste failed: " + Clip(err ?? "", 160));
                if (ok && d.Enter) await Task.Run(() => Paster.Enter());
                int now = Environment.TickCount;
                Log.Write("cleanup " + unchecked(tp - tf) + " ms, paste " + unchecked(now - tp) + " ms, total " + unchecked(now - t1) + " ms");
                if (Bool(c["notify"]) && ok) Notify?.Invoke("Pasted " + words + " words");
            }
            SetPhase(Idle);
        }

        /// <summary>JS truthiness of a cfg value.</summary>
        static bool Bool(JToken t)
        {
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Null: case JTokenType.Undefined: return false;
                case JTokenType.String: return ((string)t).Length > 0;
                case JTokenType.Integer: case JTokenType.Float: var v = (double)t; return v != 0 && !double.IsNaN(v);
                default: return true;
            }
        }
        static string Clip(string s, int n) => s.Length > n ? s.Substring(0, n) : s;

        /// <summary>"Test paste in 3s".</summary>
        public async Task TestPaste()
        {
            Say("Click into another app — pasting in 3 seconds…");
            await Task.Delay(3000);
            string err = null;
            bool ok = await Task.Run(() => Paster.Paste("Hello from Voxa 👋", out err));
            if (ok) Log.Write("pasted test text");
            else Say("Paste failed: " + Clip(err ?? "", 160));
        }

        /// <summary>
        /// For quitting: ignores the talk key and the toggle from now on, drops a recording in progress,
        /// and returns the dictation still being processed (if any) so its history can be saved first.
        /// </summary>
        public Task BeginShutdown()
        {
            shuttingDown = true;
            capTimer.Stop(); ResetHold();
            if (phase == Rec) { try { rec.Stop(); } catch { } SetPhase(Idle); }
            return pending;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            holdTimer.Dispose(); capTimer.Dispose();
            try { hook.Stop(); } catch { }
            try { rec.Dispose(); } catch { }
            try { hotkey.Dispose(); } catch { }
            try { overlay.Dispose(); } catch { }
        }
    }
}
