using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Voxa
{
    /// <summary>
    /// Clipboard paste and Enter, a port of KH.PasteFile / K:enter in HOLD_PS, plus grabSelection.
    /// Every key sent carries the marker so the hook ignores it. These calls block (sleeps and an
    /// STA thread), so call them off the UI thread.
    /// </summary>
    public static class Paster
    {
        const ushort VK_CONTROL = 0x11, VK_RETURN = 0x0D, VK_C = 0x43, VK_V = 0x56;
        const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 2;

        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        static INPUT Key(ushort vk, bool up) => new INPUT
        {
            type = INPUT_KEYBOARD,
            u = new UNION { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0, dwExtraInfo = new IntPtr(KeyHook.Marker) } }
        };

        static void Send(params INPUT[] keys)
        {
            uint n = SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(INPUT)));
            if (n != keys.Length) throw new InvalidOperationException("SendInput blocked (error " + Marshal.GetLastWin32Error() + ")");
        }

        static void Chord(ushort vk) => Send(Key(VK_CONTROL, false), Key(vk, false), Key(vk, true), Key(VK_CONTROL, true));

        static Exception Sta(Action a)
        {
            Exception err = null;
            var t = new Thread(() => { try { a(); } catch (Exception e) { err = e; } });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); t.Join();
            return err;
        }

        static Exception SetClipboard(string text)
        {
            Exception err = null;
            for (int i = 0; i < 5; i++)
            {
                err = Sta(() => Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), true, 1, 0)); // our own 5 x 40 ms retry
                if (err == null) break;
                Thread.Sleep(40);
            }
            return err;
        }

        public static bool Paste(string text) => Paste(text, out _);

        /// <summary>Sets the clipboard (5 tries) and sends Ctrl+V. Empty text pastes nothing and counts as done.</summary>
        public static bool Paste(string text, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(text)) return true;
            try
            {
                var e = SetClipboard(text);
                if (e != null) throw e;
                Thread.Sleep(30);
                Chord(VK_V);
                return true;
            }
            catch (Exception e)
            {
                error = (e.Message ?? e.GetType().Name).Replace('\r', ' ').Replace('\n', ' ');
                Log.Write("paste failed: " + error);
                return false;
            }
        }

        public static void Enter()
        {
            try { Send(Key(VK_RETURN, false), Key(VK_RETURN, true)); }
            catch (Exception e) { Log.Write("enter failed: " + e.Message); }
        }

        public const int PollMs = 20, CopyWaitMs = 800, KeysUpWaitMs = 300;

        /// <summary>
        /// grabSelection: clipboard " ", Ctrl+C, then wait for the clipboard to change (up to 800 ms, a second
        /// Ctrl+C if it doesn't) and read it back (trimmed). "" on any failure. A fixed wait was too short for
        /// slow clipboard owners such as Windows 11 Notepad.
        /// </summary>
        public static string GrabSelection()
        {
            try
            {
                WaitKeysUp(ModifiersUp, Thread.Sleep);
                if (SetClipboard(" ") != null) return "";
                bool changed = WaitForCopy(GetClipboardSequenceNumber, () => Chord(VK_C), Thread.Sleep);
                if (!changed) Log.Write("grab selection: the clipboard did not change (nothing selected?)");
                string s = "";
                for (int i = 0; i < 5; i++) // the owner may still have the clipboard open
                {
                    var err = Sta(() => s = Clipboard.GetText(TextDataFormat.UnicodeText) ?? "");
                    if (err == null && (!changed || Js.Trim(s).Length > 0)) break;
                    Thread.Sleep(40);
                }
                return Js.Trim(s);
            }
            catch (Exception e) { Log.Write("grab selection failed: " + e.GetType().Name); return ""; }
        }

        /// <summary>Ctrl, Alt, Shift and Win all physically up, so the target app sees a plain Ctrl+C.</summary>
        static bool ModifiersUp()
        {
            foreach (var vk in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
                if ((GetAsyncKeyState(vk) & 0x8000) != 0) return false;
            return true;
        }

        /// <summary>Waits (bounded) until keysUp() is true. Returns whether it became true.</summary>
        internal static bool WaitKeysUp(Func<bool> keysUp, Action<int> sleep, int waitMs = KeysUpWaitMs, int pollMs = 10)
        {
            for (int waited = 0; ; waited += pollMs)
            {
                if (keysUp()) return true;
                if (waited >= waitMs) return false;
                sleep(pollMs);
            }
        }

        /// <summary>
        /// Sends the copy and polls the clipboard sequence number every pollMs until it changes, for up to
        /// waitMs; if it never does, sends the copy once more and polls again. True once it changed.
        /// </summary>
        internal static bool WaitForCopy(Func<uint> seq, Action sendCopy, Action<int> sleep, int pollMs = PollMs, int waitMs = CopyWaitMs)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                uint before = seq();
                sendCopy();
                for (int waited = 0; waited < waitMs; waited += pollMs)
                {
                    sleep(pollMs);
                    if (seq() != before) return true;
                }
            }
            return false;
        }
    }
}
