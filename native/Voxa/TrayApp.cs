using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Voxa
{
    /// <summary>Tray icon and menu. Owns the Dictation controller; the tooltip and icon follow its phase.</summary>
    public class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "VoxaNative";
        readonly Store store;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem startup;
        readonly Dictation dictation;
        readonly Icon idleIcon, recIcon, busyIcon;
        int configPosted; bool quitting;

        public Store Store => store;
        public Dictation Dictation => dictation;

        public TrayApp(Store store)
        {
            this.store = store;
            startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = false };
            startup.Click += (s, e) => SetStartup(!IsStartupEnabled());
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open Voxa", null, (s, e) => ShowSettings());
            menu.Items.Add(startup);
            menu.Items.Add("Quit", null, (s, e) => Quit());
            menu.Opening += (s, e) => startup.Checked = IsStartupEnabled();
            tray = new NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "Voxa",
                ContextMenuStrip = menu,
                Visible = true,
            };
            tray.DoubleClick += (s, e) => ShowSettings();

            if (!(SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            idleIcon = tray.Icon;
            recIcon = Badge(idleIcon, Color.FromArgb(255, 255, 46, 147));
            busyIcon = Badge(idleIcon, Color.FromArgb(255, 150, 150, 145));
            dictation = new Dictation(store);
            dictation.PhaseChanged += p => UpdateTray();
            dictation.Toast += m => Balloon(m);
            dictation.Notify += m => Balloon(m);
            dictation.OpenSettingsRequested += () => ShowSettings("settings");
            dictation.Start();
            var ui = SynchronizationContext.Current;
            store.Changed += () =>
            {
                // Coalesce bursts (a dictation adds history and usage) into one config check on the UI thread.
                if (Interlocked.Exchange(ref configPosted, 1) == 1) return;
                ui.Post(_ => { Interlocked.Exchange(ref configPosted, 0); if (quitting) return; dictation.ApplyConfig(); UpdateTray(); }, null);
            };
            UpdateTray();
        }

        void UpdateTray()
        {
            var p = dictation.Phase;
            tray.Icon = p == Dictation.Rec ? recIcon : p == Dictation.Busy ? busyIcon : idleIcon;
            string text;
            if (p == Dictation.Rec) text = "Listening — press your hotkey to finish";
            else
            {
                var id = store.GetCfg<string>("mode");
                text = "Voxa · " + (Pipeline.Modes.FirstOrDefault(m => m.Id == id)?.Name ?? "");
            }
            tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        void Balloon(string m)
        {
            if (quitting || string.IsNullOrEmpty(m)) return;
            tray.ShowBalloonTip(4000, "Voxa", m, ToolTipIcon.None);
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        /// <summary>The tray icon with a coloured dot in the lower right (recording / working).</summary>
        static Icon Badge(Icon baseIcon, Color dot)
        {
            var sz = SystemInformation.SmallIconSize;
            using (var src = new Icon(baseIcon, sz))
            using (var b = new Bitmap(sz.Width, sz.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawIcon(src, new Rectangle(0, 0, sz.Width, sz.Height));
                    float d = sz.Width * 0.5f, x = sz.Width - d, y = sz.Height - d;
                    using (var ring = new SolidBrush(Color.FromArgb(255, 17, 17, 16))) g.FillEllipse(ring, x - 1, y - 1, d + 1, d + 1);
                    using (var br = new SolidBrush(dot)) g.FillEllipse(br, x, y, d - 1, d - 1);
                }
                var h = b.GetHicon();
                var ic = (Icon)Icon.FromHandle(h).Clone();
                DestroyIcon(h);
                return ic;
            }
        }

        static Icon LoadIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
            catch { return SystemIcons.Application; }
        }

        SettingsWindow settings;

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        /// <summary>Opens the settings window, or brings the open one to the front. UI thread.</summary>
        public void ShowSettings() => ShowSettings(null);

        /// <summary>view: a page view to switch to (e.g. "settings"), or null to keep the current one.</summary>
        public void ShowSettings(string view)
        {
            if (quitting) return;
            if (settings != null && !settings.IsDisposed)
            {
                if (view != null) settings.ShowView(view);
                if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
                settings.Activate();
                SetForegroundWindow(settings.Handle);
                return;
            }
            var w = new SettingsWindow(store, dictation, idleIcon);
            w.FormClosed += (s, e) =>
            {
                if (settings == w) settings = null;
                Log.Write("settings window closed");
            };
            settings = w;
            if (view != null) w.ShowView(view);
            w.Show();
            w.Activate();
            Log.Write("settings window opened");
        }

        static bool IsStartupEnabled()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue(RunName) != null; }
            catch { return false; }
        }

        static void SetStartup(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch (Exception e) { Log.Write("Startup toggle failed: " + e.GetType().Name); }
        }

        async void Quit()
        {
            if (quitting) return;
            quitting = true;
            try
            {
                // Let a dictation that is being processed finish (bounded), so its history is saved below.
                var pending = dictation.BeginShutdown();
                if (pending != null && !pending.IsCompleted)
                {
                    Log.Write("quit: waiting for the current dictation");
                    await Task.WhenAny(pending, Task.Delay(10000));
                }
                // The window sends its unsaved text edits before it closes (bounded at about 1 s).
                var w = settings;
                if (w != null && !w.IsDisposed)
                {
                    var gone = new TaskCompletionSource<bool>();
                    w.FormClosed += (s, e) => gone.TrySetResult(true);
                    w.Close();
                    await Task.WhenAny(gone.Task, Task.Delay(2000));
                }
            }
            catch (Exception e) { Log.Write("quit: " + e.GetType().Name + " while waiting"); }
            Safe("dictation", () => dictation.Dispose());
            Safe("tray", () => { tray.Visible = false; tray.Dispose(); recIcon.Dispose(); busyIcon.Dispose(); });
            Safe("save", () => store.SaveNow());
            ExitThread();
        }

        static void Safe(string what, Action a)
        {
            try { a(); } catch (Exception e) { Log.Write("quit: " + what + " failed: " + e.GetType().Name); }
        }
    }
}
