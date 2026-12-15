using System;
using System.Collections.Generic;
using System.IO;

namespace Voxa
{
    /// <summary>Ring buffer of the last 200 lines plus a rolled file log. Never log secrets.</summary>
    public static class Log
    {
        const int MaxLines = 200;
        const long MaxBytes = 256 * 1024;
        static readonly object L = new object();
        static readonly LinkedList<string> lines = new LinkedList<string>();
        static string path = Path.Combine(DataDir, "native.log");

        public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".voxa");

        /// <summary>Newest first.</summary>
        public static string[] Lines { get { lock (L) { var a = new string[lines.Count]; lines.CopyTo(a, 0); return a; } } }

        /// <summary>Redirects the file log (the tests point it at a temp file).</summary>
        internal static void SetPath(string p) { lock (L) path = p; }
        internal static string FilePath { get { lock (L) return path; } }

        public static void Write(string msg)
        {
            var line = DateTime.Now.ToString("HH:mm:ss") + "  " + (msg ?? "").Trim();
            lock (L)
            {
                lines.AddFirst(line);
                while (lines.Count > MaxLines) lines.RemoveLast();
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > MaxBytes)
                    {
                        var old = path + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                    }
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
