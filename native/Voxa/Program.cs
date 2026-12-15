using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Voxa
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        [STAThread]
        static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, "VoxaNative.SingleInstance", out first))
            {
                if (!first)
                {
                    AllowSetForegroundWindow(-1); // ASFW_ANY: let the running Voxa bring its window to the front
                    try { EventWaitHandle.OpenExisting("VoxaNative.Show").Set(); } catch { }
                    return;
                }
                SetProcessDPIAware(); // as the overlay process did; the pill scales itself by DPI
                var show = new EventWaitHandle(false, EventResetMode.AutoReset, "VoxaNative.Show");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var store = new Store(Store.DefaultPath);
                store.Load();
                Log.Write("Voxa native started");
                var app = new TrayApp(store);
                var ctx = SynchronizationContext.Current;
                var t = new Thread(() =>
                {
                    while (show.WaitOne()) ctx.Post(_ => app.ShowSettings(), null);
                }) { IsBackground = true, Name = "show-signal" };
                t.Start();
                Application.Run(app);
                store.SaveNow();
                GC.KeepAlive(mutex);
            }
        }
    }
}
