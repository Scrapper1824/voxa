using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Voxa
{
    /// <summary>
    /// The settings window: web/index.html in WebView2, talking to the app through <see cref="Bridge"/>.
    /// Created when opened; closing it disposes the form, the WebView2 control and its browser processes.
    /// </summary>
    public sealed class SettingsWindow : Form, IBridgeHost
    {
        public const string Host = "voxa.local";
        const string Origin = "https://" + Host + "/";
        readonly Store store;
        readonly Dictation dictation;
        readonly Bridge bridge;
        readonly WebView2 web;
        bool capturing, closed, flushed;
        TaskCompletionSource<bool> flushDone;
        int reloads;

        public static string WebDir => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web");
        public static string UserDataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoxaNative", "WebView2");

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        /// <summary>Shows a view of the page (now, or once it has loaded).</summary>
        public void ShowView(string v) => bridge.ShowView(v);

        public SettingsWindow(Store store, Dictation dictation, Icon icon)
        {
            this.store = store;
            this.dictation = dictation;
            float s;
            using (var g = CreateGraphics()) s = g.DpiX / 96f;
            Text = "Voxa";
            if (icon != null) Icon = icon;
            BackColor = Color.FromArgb(11, 10, 11);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size((int)Math.Round(1040 * s), (int)Math.Round(720 * s));
            MinimumSize = new Size((int)Math.Round(380 * s), (int)Math.Round(560 * s));
            web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(11, 10, 11) };
            Controls.Add(web);
            bridge = new Bridge(store, this);
            bridge.Flushed += () => flushDone?.TrySetResult(true);
            store.Changed += OnStoreChanged;
            dictation.PhaseChanged += OnPhase;
            dictation.Toast += OnToast;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { } // dark title bar, like the page
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                CoreWebView2Environment env;
                try { env = await CoreWebView2Environment.CreateAsync(null, UserDataDir, null); }
                catch (Exception ex) when (!(ex is WebView2RuntimeNotFoundException))
                {
                    // Reopened right after closing: the last browser process may still be shutting down. Retry once.
                    Log.Write("settings window: WebView2 environment failed (" + ex.GetType().Name + "), retrying");
                    await Task.Delay(800);
                    if (closed) return;
                    env = await CoreWebView2Environment.CreateAsync(null, UserDataDir, null);
                }
                if (closed) return;
                await web.EnsureCoreWebView2Async(env);
                if (closed) return;
                var core = web.CoreWebView2;
                var st = core.Settings;
#if !DEBUG
                st.AreDevToolsEnabled = false;
#endif
                st.IsStatusBarEnabled = false;
                st.IsGeneralAutofillEnabled = false;
                st.IsPasswordAutosaveEnabled = false;
                st.IsZoomControlEnabled = false;
                st.IsReputationCheckingRequired = false; // the page is local only: no SmartScreen lookups
                st.AreBrowserAcceleratorKeysEnabled = false;
                core.SetVirtualHostNameToFolderMapping(Host, WebDir, CoreWebView2HostResourceAccessKind.Deny);
                // Only the local page: no navigation away, no new windows, no requests to any other host.
                core.NavigationStarting += (o, a) => { if (!a.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) a.Cancel = true; };
                core.NewWindowRequested += (o, a) => a.Handled = true;
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (o, a) =>
                {
                    if (!a.Request.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase))
                        a.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
                };
                core.WebMessageReceived += (o, a) =>
                {
                    if (!a.Source.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return;
                    bridge.OnMessage(a.WebMessageAsJson);
                };
                core.ProcessFailed += (o, a) => OnProcessFailed(a.ProcessFailedKind);
                core.Navigate(Origin + "index.html");
            }
            catch (Exception ex)
            {
                Log.Write("settings window: WebView2 failed: " + ex.GetType().Name);
                if (closed) return;
                Controls.Remove(web);
                Controls.Add(new Label
                {
                    Dock = DockStyle.Fill, ForeColor = Color.FromArgb(247, 242, 245), TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI", 11f),
                    Text = "Voxa's settings need the Microsoft Edge WebView2 Runtime.\nInstall it from Microsoft, then open Voxa again.",
                });
            }
        }

        /// <summary>A crashed page must not leave the talk key paused or the window blank: un-pause, then reload once.</summary>
        void OnProcessFailed(CoreWebView2ProcessFailedKind kind)
        {
            Log.Write("settings window: browser process failed (" + kind + ")");
            if (closed) return;
            ((IBridgeHost)this).KeyCapture(false);
            if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                // The WebView2 control is unusable now; close, and the next "Open Voxa" starts fresh.
                flushed = true; // nothing to flush from a dead browser
                BeginInvoke((Action)Close);
                return;
            }
            if (kind == CoreWebView2ProcessFailedKind.RenderProcessExited || kind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
            {
                if (reloads++ >= 1) return;
                try { web.CoreWebView2?.Reload(); } catch (Exception e) { Log.Write("settings window: reload failed: " + e.GetType().Name); }
            }
        }

        void OnUi(Action a)
        {
            if (closed || IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(a); } catch (InvalidOperationException) { } }
            else a();
        }

        void OnStoreChanged() => OnUi(() => { if (!closed) bridge.RequestState(); });
        void OnPhase(string p) => OnUi(() => { if (!closed) bridge.RequestState(); });
        void OnToast(string m) => OnUi(() => { if (!closed) bridge.Toast(m); });

        /// <summary>
        /// Closing the window destroys the page, so a text edit still waiting on its 400 ms debounce (or not
        /// yet blurred) would be lost. The first close is cancelled, the page sends what it has, and once the
        /// app has applied it (or after 1 s) the window closes for real.
        /// </summary>
        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || flushed || closed || !bridge.Ready || web.CoreWebView2 == null) return;
            if (e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing) return; // can't wait here
            flushed = true;
            e.Cancel = true;
            flushDone = new TaskCompletionSource<bool>();
            try
            {
                var run = web.CoreWebView2.ExecuteScriptAsync(
                    "try{window.flushEdits&&flushEdits();document.activeElement&&document.activeElement.blur&&document.activeElement.blur()}finally{window.voxa&&voxa.send('flushed')}");
                if (await Task.WhenAny(flushDone.Task, Task.Delay(1000)) != flushDone.Task) Log.Write("settings window: closing without the page's flush");
                if (run.IsFaulted) Log.Write("settings window: flush script failed: " + run.Exception.InnerException?.GetType().Name);
            }
            catch (Exception ex) { Log.Write("settings window: flush failed: " + ex.GetType().Name); }
            if (!closed && !IsDisposed) Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closed = true;
            store.Changed -= OnStoreChanged;
            dictation.PhaseChanged -= OnPhase;
            dictation.Toast -= OnToast;
            if (capturing) { capturing = false; dictation.PauseHold(false); }
            base.OnFormClosed(e);
        }

        // ---------- IBridgeHost ----------

        void IBridgeHost.Post(string json)
        {
            if (closed) return;
            try { web.CoreWebView2?.PostWebMessageAsJson(json); }
            catch (Exception e) { Log.Write("settings window: post failed: " + e.GetType().Name); }
        }

        int IBridgeHost.Now => Environment.TickCount;

        void IBridgeHost.Schedule(int delayMs, Action action)
        {
            var t = new Timer { Interval = Math.Max(1, delayMs) };
            t.Tick += (o, a) => { t.Stop(); t.Dispose(); if (!closed) action(); };
            t.Start();
        }

        string IBridgeHost.Phase => dictation.Phase;
        bool IBridgeHost.KeyReady => dictation.KeyReady;
        IList<string> IBridgeHost.Mics() => Recorder.Devices();
        string[] IBridgeHost.LogLines() => Log.Lines;
        string IBridgeHost.DataDir => Log.DataDir;
        void IBridgeHost.Toggle() => dictation.Toggle();

        async void IBridgeHost.TestPaste()
        {
            try { await dictation.TestPaste(); }
            catch (Exception e) { Log.Write("test paste failed: " + e.GetType().Name); }
        }

        void IBridgeHost.OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Log.DataDir);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Log.DataDir + "\"") { UseShellExecute = true })?.Dispose();
            }
            catch (Exception e) { Log.Write("open folder failed: " + e.GetType().Name); bridge.Toast("Could not open the Voxa folder."); }
        }

        void IBridgeHost.KeyCapture(bool on)
        {
            if (capturing == on) return;
            capturing = on;
            dictation.PauseHold(on);
        }
    }
}
