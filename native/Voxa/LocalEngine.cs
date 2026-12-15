using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Voxa
{
    /// <summary>rawTranscribe's local-command branch: run the user's command with {file} replaced.</summary>
    public static class LocalEngine
    {
        public static TimeSpan Timeout = TimeSpan.FromSeconds(180);

        public static async Task<string> Run(string cmdTemplate, string wavPath, CancellationToken ct, TimeSpan? timeout = null)
        {
            var cmd = (cmdTemplate ?? "").Replace("{file}", wavPath); // cmd.exe expands %VAR%
            var psi = new ProcessStartInfo("cmd.exe", "/s /c \"" + cmd + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using (var p = new Process { StartInfo = psi })
            {
                p.Start();
                var job = Job.Attach(p); // so a timeout also kills children that outlive cmd.exe and hold its stdout
                try
                {
                    p.StandardInput.Close();
                    var so = p.StandardOutput.ReadToEndAsync();
                    var se = p.StandardError.ReadToEndAsync();
                    var exited = new TaskCompletionSource<bool>();
                    p.EnableRaisingEvents = true;
                    p.Exited += (s, e) => exited.TrySetResult(true);
                    if (p.HasExited) exited.TrySetResult(true);
                    var stopped = new TaskCompletionSource<bool>();
                    using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cts.CancelAfter(timeout ?? Timeout);
                        // The exit and both stream reads are all under the timeout: a child process that keeps
                        // stdout open after cmd.exe exits would otherwise leave the read hanging forever.
                        using (cts.Token.Register(() => { try { Kill(p, job); } catch { } stopped.TrySetResult(true); }))
                            await Task.WhenAny(Task.WhenAll(exited.Task, so, se), stopped.Task).ConfigureAwait(false);
                        if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                        if (cts.IsCancellationRequested) throw new VoxaException("Local command failed");
                    }
                    var stdout = so.Result;
                    var stderr = se.Result;
                    if (p.ExitCode != 0 && stdout.Trim().Length == 0)
                    {
                        var m = stderr.Length > 0 ? stderr : "Local command failed";
                        throw new VoxaException(m.Length > 200 ? m.Substring(0, 200) : m);
                    }
                    return Regex.Replace(Regex.Replace(stdout, @"\[[\d:.\s\->]+\]", "", RegexOptions.ECMAScript),
                        @"\s+", " ", RegexOptions.ECMAScript).Trim();
                }
                finally { job?.Dispose(); }
            }
        }

        static void Kill(Process p, Job job)
        {
            if (job != null && job.Terminate()) return;
            using (var k = Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + p.Id) { CreateNoWindow = true, UseShellExecute = false }))
                k?.WaitForExit(3000);
        }

        /// <summary>A Win32 job object holding the command and every process it starts.</summary>
        sealed class Job : IDisposable
        {
            IntPtr _h;
            Job(IntPtr h) { _h = h; }

            /// <summary>Null if the job can't be made; the caller then falls back to taskkill /T.</summary>
            public static Job Attach(Process p)
            {
                var h = CreateJobObject(IntPtr.Zero, null);
                if (h == IntPtr.Zero) return null;
                if (AssignProcessToJobObject(h, p.Handle)) return new Job(h);
                CloseHandle(h);
                return null;
            }

            public bool Terminate() => _h != IntPtr.Zero && TerminateJobObject(_h, 1);

            public void Dispose()
            {
                if (_h != IntPtr.Zero) { CloseHandle(_h); _h = IntPtr.Zero; }
            }

            [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
            static extern IntPtr CreateJobObject(IntPtr attrs, string name);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool TerminateJobObject(IntPtr job, uint exitCode);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool CloseHandle(IntPtr h);
        }
    }
}
