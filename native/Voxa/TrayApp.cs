using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Voxa
{
    /// <summary>Tray icon and menu. Later tasks add a Dictation controller owned here.</summary>
    public class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "VoxaNative";
        readonly Store store;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem startup;

        public Store Store => store;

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
        }

        static Icon LoadIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
            catch { return SystemIcons.Application; }
        }

        /// <summary>Stub until the WebView2 settings window lands (Task 5).</summary>
        public void ShowSettings() { Log.Write("ShowSettings requested"); }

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

        void Quit()
        {
            tray.Visible = false;
            tray.Dispose();
            store.SaveNow();
            ExitThread();
        }
    }
}
