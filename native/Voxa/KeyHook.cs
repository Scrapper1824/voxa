using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace Voxa
{
    /// <summary>
    /// Low-level keyboard hook on its own message-loop thread: a port of KH in HOLD_PS.
    /// The callback only updates the key sets and enqueues the new Active state; a second
    /// thread raises ActiveChanged, so a slow subscriber can never delay keystrokes.
    /// </summary>
    public sealed class KeyHook : IDisposable
    {
        public const long Marker = 0x564F5841L;
        const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        const uint WM_QUIT = 0x12, WM_APP_RESET = 0x8001, WM_APP_KEYS = 0x8002;

        delegate IntPtr Proc(int n, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w; public IntPtr l; public uint t; public int x; public int y; }
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint tid);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint tid, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

        Proc proc; IntPtr hook; uint tid; Thread thread, dispatcher;
        // Owned by the hook thread only.
        readonly HookKeys state = new HookKeys();
        volatile int[] pendingKeys;
        volatile bool active;
        int last = Environment.TickCount;
        readonly BlockingCollection<bool> queue = new BlockingCollection<bool>();

        /// <summary>Raised on the dispatcher thread (never the hook thread), in order.</summary>
        public event Action<bool> ActiveChanged;
        volatile bool ready;
        public bool Ready { get => ready; private set => ready = value; }
        /// <summary>All keys of the combo are down.</summary>
        public bool Active => active;
        /// <summary>Milliseconds since the last key-down of one of the keys.</summary>
        public int IdleMs => unchecked(Environment.TickCount - Volatile.Read(ref last));

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        static bool PhysicallyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        IntPtr Cb(int n, IntPtr w, IntPtr l)
        {
            try
            {
                if (n >= 0)
                {
                    int vk = Marshal.ReadInt32(l); int fl = Marshal.ReadInt32(l, 8); int msg = (int)w;
                    long ex = Marshal.ReadIntPtr(l, 16).ToInt64(); bool mine = (fl & 0x10) != 0 && ex == Marker;
                    if (!mine && state.Watches(vk))
                    {
                        bool dn = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN, up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                        if (dn) Volatile.Write(ref last, Environment.TickCount);
                        bool swallow = state.Key(vk, dn, up);
                        Publish(state.Active);
                        if (swallow) return (IntPtr)1;
                    }
                }
            }
            catch (Exception) { }
            return CallNextHookEx(hook, n, w, l);
        }

        void Publish(bool a)
        {
            if (a == active) return;
            active = a;
            queue.Add(a); // unbounded: never blocks
        }

        /// <summary>Starts the hook thread and waits up to 2 s for the hook to be installed.</summary>
        public void Start(int[] vks)
        {
            if (thread != null) return;
            state.Set(vks ?? new int[0], PhysicallyDown);
            dispatcher = new Thread(() =>
            {
                foreach (var a in queue.GetConsumingEnumerable())
                {
                    try { ActiveChanged?.Invoke(a); } catch (Exception e) { Log.Write("key event handler failed: " + e.GetType().Name); }
                }
            }) { IsBackground = true, Name = "key-events" };
            dispatcher.Start();
            var started = new ManualResetEventSlim();
            thread = new Thread(() =>
            {
                tid = GetCurrentThreadId();
                MSG m;
                PeekMessage(out m, IntPtr.Zero, 0, 0, 0); // create the message queue before anyone posts to it
                proc = Cb;
                hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
                Ready = hook != IntPtr.Zero;
                if (!Ready) Log.Write("keyboard hook failed (error " + Marshal.GetLastWin32Error() + "): the key will still type");
                started.Set();
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.h == IntPtr.Zero && m.m == WM_APP_RESET) { state.Reset(); Publish(false); continue; }
                    if (m.h == IntPtr.Zero && m.m == WM_APP_KEYS)
                    {
                        var p = pendingKeys; if (p == null) continue;
                        state.Set(p, PhysicallyDown); Publish(false);
                        continue;
                    }
                    TranslateMessage(ref m); DispatchMessage(ref m);
                }
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero; Ready = false;
            }) { IsBackground = true, Name = "key-hook", Priority = ThreadPriority.Highest };
            thread.Start();
            if (!started.Wait(2000)) Log.Write("keyboard hook did not start within 2 s");
        }

        /// <summary>
        /// Replaces the key set at once (runs on the hook thread). Keys of the new set that are physically down
        /// at that moment must be released first: their autorepeat is not a new press (a key picked in settings
        /// while still held must not start a recording).
        /// </summary>
        public void SetKeys(int[] vks)
        {
            pendingKeys = (int[])(vks ?? new int[0]).Clone();
            if (thread != null) PostThreadMessage(tid, WM_APP_KEYS, IntPtr.Zero, IntPtr.Zero);
            else state.Set(pendingKeys, PhysicallyDown);
        }

        /// <summary>The 2.5 s stuck-key reset: forget which keys are down.</summary>
        public void Reset() { if (thread != null) PostThreadMessage(tid, WM_APP_RESET, IntPtr.Zero, IntPtr.Zero); }

        public void Stop()
        {
            if (thread == null) return;
            PostThreadMessage(tid, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            thread.Join(1000);
            queue.CompleteAdding();
            thread = null;
        }

        public void Dispose() => Stop();

        static readonly Dictionary<string, int> VK = new Dictionary<string, int>
        {
            ["ControlLeft"] = 0xA2, ["ControlRight"] = 0xA3, ["AltLeft"] = 0xA4, ["AltRight"] = 0xA5, ["ShiftLeft"] = 0xA0, ["ShiftRight"] = 0xA1,
            ["MetaLeft"] = 0x5B, ["MetaRight"] = 0x5C, ["Space"] = 0x20, ["CapsLock"] = 0x14, ["Tab"] = 9, ["Enter"] = 13, ["NumpadEnter"] = 13,
            ["Backspace"] = 8, ["Delete"] = 0x2E, ["Insert"] = 0x2D, ["Home"] = 0x24, ["End"] = 0x23, ["PageUp"] = 0x21, ["PageDown"] = 0x22,
            ["ArrowLeft"] = 0x25, ["ArrowUp"] = 0x26, ["ArrowRight"] = 0x27, ["ArrowDown"] = 0x28, ["ScrollLock"] = 0x91, ["Pause"] = 0x13,
            ["NumLock"] = 0x90, ["ContextMenu"] = 0x5D, ["Semicolon"] = 0xBA, ["Equal"] = 0xBB, ["Comma"] = 0xBC, ["Minus"] = 0xBD,
            ["Period"] = 0xBE, ["Slash"] = 0xBF, ["Backquote"] = 0xC0, ["BracketLeft"] = 0xDB, ["Backslash"] = 0xDC, ["BracketRight"] = 0xDD,
            ["Quote"] = 0xDE, ["NumpadMultiply"] = 0x6A, ["NumpadAdd"] = 0x6B, ["NumpadSubtract"] = 0x6D, ["NumpadDecimal"] = 0x6E, ["NumpadDivide"] = 0x6F,
        };

        /// <summary>vkOf from index.html: a KeyboardEvent.code to a virtual-key code, 0 if unknown.</summary>
        public static int VkOf(string c)
        {
            if (string.IsNullOrEmpty(c)) return 0;
            if (VK.TryGetValue(c, out var v)) return v;
            Match m;
            if ((m = Regex.Match(c, @"^F([0-9]{1,2})$")).Success) return 0x6F + int.Parse(m.Groups[1].Value);
            if ((m = Regex.Match(c, @"^Key([A-Z])$")).Success) return m.Groups[1].Value[0];
            if ((m = Regex.Match(c, @"^Digit([0-9])$")).Success) return 0x30 + int.Parse(m.Groups[1].Value);
            if ((m = Regex.Match(c, @"^Numpad([0-9])$")).Success) return 0x60 + int.Parse(m.Groups[1].Value);
            return 0;
        }
    }

    /// <summary>
    /// The hook's key-state logic (hook thread only; pure, so it is unit-tested): which keys are down,
    /// which non-modifier presses were swallowed, and keys that were already held when the set changed.
    /// </summary>
    internal sealed class HookKeys
    {
        HashSet<int> keys = new HashSet<int>();
        readonly HashSet<int> down = new HashSet<int>(), swallowed = new HashSet<int>(), held = new HashSet<int>();

        internal static bool IsMod(int v) => (v >= 0xA0 && v <= 0xA5) || v == 0x5B || v == 0x5C || (v >= 0x10 && v <= 0x12);

        public bool Watches(int vk) => keys.Contains(vk);

        /// <summary>All keys of the combo are down.</summary>
        public bool Active
        {
            get
            {
                if (keys.Count == 0) return false;
                foreach (int k in keys) if (!down.Contains(k)) return false;
                return true;
            }
        }

        /// <summary>New key set. Keys that isDown reports as held must see a key-up before they count.</summary>
        public void Set(IEnumerable<int> vks, Func<int, bool> isDown)
        {
            keys = new HashSet<int>(vks);
            down.Clear(); swallowed.Clear(); held.Clear();
            foreach (int k in keys) if (isDown != null && isDown(k)) held.Add(k);
        }

        /// <summary>The stuck-key reset. Keys still waiting for their release keep waiting.</summary>
        public void Reset() { down.Clear(); swallowed.Clear(); }

        /// <summary>One key event for a watched key. Returns true to swallow it.</summary>
        public bool Key(int vk, bool dn, bool up)
        {
            if (!keys.Contains(vk)) return false;
            if (held.Contains(vk))
            {
                // Held since before the set changed: autorepeat is not a press. Repeats of a normal key are
                // swallowed (they would type, or click the focused button); the release goes through.
                if (up) held.Remove(vk);
                return dn && !IsMod(vk);
            }
            bool swallow = false;
            if (dn)
            {
                down.Add(vk);
                if (!IsMod(vk))
                {
                    bool others = true;
                    foreach (int k in keys) if (k != vk && !down.Contains(k)) others = false;
                    if (others) { swallowed.Add(vk); swallow = true; }
                }
            }
            else if (up) { down.Remove(vk); if (swallowed.Remove(vk)) swallow = true; }
            return swallow;
        }
    }
}
