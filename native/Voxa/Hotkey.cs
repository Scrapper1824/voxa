using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Voxa
{
    public enum HotkeyResult { Ok, Invalid, Taken }

    /// <summary>The global toggle hotkey (cfg.hotkey, Electron accelerator format) via RegisterHotKey. UI thread only.</summary>
    public sealed class Hotkey : IDisposable
    {
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
        const int WM_HOTKEY = 0x312, Id = 1;
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

        sealed class Sink : NativeWindow
        {
            public Action OnHotkey;
            public Sink() { CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); } // HWND_MESSAGE
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_HOTKEY && (int)m.WParam == Id) OnHotkey?.Invoke();
                base.WndProc(ref m);
            }
        }

        readonly Sink sink = new Sink();
        bool registered;
        public string Current { get; private set; } = "";
        public event Action Pressed;

        public Hotkey() { sink.OnHotkey = () => Pressed?.Invoke(); }

        /// <summary>Registers the accelerator, replacing any previous one.</summary>
        public HotkeyResult Register(string accel)
        {
            Unregister();
            if (!TryParse(accel, out uint mods, out uint vk)) { Log.Write("hotkey not understood: " + accel); return HotkeyResult.Invalid; }
            registered = RegisterHotKey(sink.Handle, Id, mods | MOD_NOREPEAT, vk);
            if (!registered) { Log.Write("hotkey " + accel + " is taken (error " + Marshal.GetLastWin32Error() + ")"); return HotkeyResult.Taken; }
            Current = accel;
            return HotkeyResult.Ok;
        }

        public void Unregister()
        {
            if (registered) UnregisterHotKey(sink.Handle, Id);
            registered = false; Current = "";
        }

        public void Dispose() { Unregister(); sink.DestroyHandle(); }

        static readonly Dictionary<string, uint> Named = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["Space"] = 0x20, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Return"] = 0x0D, ["Escape"] = 0x1B, ["Esc"] = 0x1B,
            ["Backspace"] = 0x08, ["Delete"] = 0x2E, ["Del"] = 0x2E, ["Insert"] = 0x2D, ["Ins"] = 0x2D, ["Home"] = 0x24, ["End"] = 0x23,
            ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["Up"] = 0x26, ["Down"] = 0x28, ["Left"] = 0x25, ["Right"] = 0x27,
            ["CapsLock"] = 0x14, ["NumLock"] = 0x90, ["ScrollLock"] = 0x91, ["PrintScreen"] = 0x2C,
            ["Plus"] = 0xBB, ["="] = 0xBB, ["-"] = 0xBD, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, [";"] = 0xBA, ["'"] = 0xDE,
            ["`"] = 0xC0, ["["] = 0xDB, ["]"] = 0xDD, ["\\"] = 0xDC,
            ["num0"] = 0x60, ["num1"] = 0x61, ["num2"] = 0x62, ["num3"] = 0x63, ["num4"] = 0x64, ["num5"] = 0x65, ["num6"] = 0x66,
            ["num7"] = 0x67, ["num8"] = 0x68, ["num9"] = 0x69, ["numadd"] = 0x6B, ["numsub"] = 0x6D, ["nummult"] = 0x6A, ["numdiv"] = 0x6F, ["numdec"] = 0x6E,
        };

        /// <summary>Parses "CmdOrCtrl+Shift+Space"-style accelerators: modifiers, then exactly one key.</summary>
        public static bool TryParse(string accel, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrWhiteSpace(accel)) return false;
            // Split on '+', but a trailing "++" means the Plus key.
            var parts = new List<string>(accel.Replace(" ", "").Split('+'));
            if (accel.EndsWith("++")) { parts.RemoveRange(parts.Count - 2, 2); parts.Add("Plus"); }
            foreach (var raw in parts)
            {
                if (raw.Length == 0) return false;
                switch (raw.ToLowerInvariant())
                {
                    case "cmdorctrl": case "commandorcontrol": case "ctrl": case "control": mods |= MOD_CONTROL; continue;
                    case "alt": case "option": case "altgr": mods |= MOD_ALT; continue;
                    case "shift": mods |= MOD_SHIFT; continue;
                    case "super": case "meta": case "cmd": case "command": case "win": mods |= MOD_WIN; continue;
                }
                if (vk != 0) return false;
                Match m;
                if (raw.Length == 1 && ((raw[0] >= 'A' && raw[0] <= 'Z') || (raw[0] >= 'a' && raw[0] <= 'z') || (raw[0] >= '0' && raw[0] <= '9')))
                    vk = char.ToUpperInvariant(raw[0]);
                else if ((m = Regex.Match(raw, "^[Ff]([0-9]{1,2})$")).Success && int.Parse(m.Groups[1].Value) is int f && f >= 1 && f <= 24)
                    vk = (uint)(0x6F + f);
                else if (Named.TryGetValue(raw, out var v)) vk = v;
                else return false;
            }
            return vk != 0;
        }
    }
}
