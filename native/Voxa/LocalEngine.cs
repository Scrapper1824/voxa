using System;
using System.Diagnostics;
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

        public static async Task<string> Run(string cmdTemplate, string wavPath, CancellationToken ct)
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
                p.StandardInput.Close();
                var so = p.StandardOutput.ReadToEndAsync();
                var se = p.StandardError.ReadToEndAsync();
                var exited = new TaskCompletionSource<bool>();
                p.EnableRaisingEvents = true;
                p.Exited += (s, e) => exited.TrySetResult(true);
                if (p.HasExited) exited.TrySetResult(true);
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(Timeout);
                    using (cts.Token.Register(() => { try { Kill(p); } catch { } exited.TrySetResult(false); }))
                        await exited.Task.ConfigureAwait(false);
                    if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    if (cts.IsCancellationRequested) throw new VoxaException("Local command failed");
                }
                var stdout = await so.ConfigureAwait(false);
                var stderr = await se.ConfigureAwait(false);
                if (p.ExitCode != 0 && stdout.Trim().Length == 0)
                {
                    var m = stderr.Length > 0 ? stderr : "Local command failed";
                    throw new VoxaException(m.Length > 200 ? m.Substring(0, 200) : m);
                }
                return Regex.Replace(Regex.Replace(stdout, @"\[[\d:.\s\->]+\]", "", RegexOptions.ECMAScript),
                    @"\s+", " ", RegexOptions.ECMAScript).Trim();
            }
        }

        static void Kill(Process p)
        {
            using (var k = Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + p.Id) { CreateNoWindow = true, UseShellExecute = false }))
                k?.WaitForExit(3000);
        }
    }
}
