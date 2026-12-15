using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Voxa
{
    /// <summary>What the bridge needs from its window. All calls happen on the UI thread.</summary>
    public interface IBridgeHost
    {
        /// <summary>Sends one JSON message to the page.</summary>
        void Post(string json);
        /// <summary>Milliseconds, monotonic (Environment.TickCount).</summary>
        int Now { get; }
        /// <summary>Runs the action once on the UI thread after the delay.</summary>
        void Schedule(int delayMs, Action action);
        string Phase { get; }
        bool KeyReady { get; }
        IList<string> Mics();
        string[] LogLines();
        string DataDir { get; }
        void Toggle();
        void TestPaste();
        void OpenFolder();
        void KeyCapture(bool on);
    }

    /// <summary>
    /// The settings page protocol (JSON over chrome.webview.postMessage).
    /// page → app: ready, patch{op,arg,seq}, openFolder, refreshMics, testPaste, toggle, keyCapture{on}, flushed.
    /// app → page: state{data,phase,mics,keyReady,log,dir,seq} (on ready and on every change, at most 10 per second), toast{text}, view{v}.
    /// The page never writes data: it sends patches, and the Store (the only writer) pushes the whole state back.
    /// </summary>
    public sealed class Bridge
    {
        public const int MinIntervalMs = 100;
        public const int LogLinesSent = 40;
        readonly Store store;
        readonly IBridgeHost host;
        bool ready, scheduled, sentOnce;
        int lastSent, stateSends;
        long lastSeq; // the newest patch seq the page sent, echoed in state so the page can tell stale pushes
        static readonly System.Text.RegularExpressions.Regex Word = new System.Text.RegularExpressions.Regex("^[A-Za-z]{1,32}$");
        IList<string> mics = new string[0];
        string pendingView;

        /// <summary>The page sent "flushed": every edit it had waiting has arrived (messages are in order).</summary>
        public event Action Flushed;

        public Bridge(Store store, IBridgeHost host) { this.store = store; this.host = host; }

        /// <summary>The page said "ready": state messages flow from now on.</summary>
        public bool Ready => ready;

        /// <summary>Handles one message from the page (its JSON). Bad messages are logged by type only and dropped.</summary>
        public void OnMessage(string json)
        {
            JObject m;
            try { m = JsonConvert.DeserializeObject<JObject>(json ?? "", new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }); }
            catch (Exception e) { Log.Write("bridge: unreadable message (" + e.GetType().Name + ")"); return; }
            if (m == null) return;
            var type = m["type"]?.Type == JTokenType.String ? (string)m["type"] : null;
            switch (type)
            {
                case "ready":
                    ready = true;
                    lastSeq = 0; // a (re)loaded page counts from 1 again
                    mics = SafeMics();
                    SendState();
                    if (pendingView != null) { var v = pendingView; pendingView = null; ShowView(v); }
                    break;
                case "patch":
                    {
                        var op = m["op"]?.Type == JTokenType.String ? (string)m["op"] : null;
                        if (m["seq"]?.Type == JTokenType.Integer) lastSeq = (long)m["seq"]; // patches arrive and apply in order
                        if (op == null || !Word.IsMatch(op)) { Log.Write("bridge: patch without a valid op"); RequestState(); return; }
                        int sends = stateSends; bool wasScheduled = scheduled;
                        store.Patch(op, m["arg"]); // Store.Changed then pushes the new state
                        if (stateSends == sends && !wasScheduled && !scheduled) RequestState(); // changed nothing: the page still learns its seq
                        break;
                    }
                case "refreshMics":
                    mics = SafeMics();
                    RequestState();
                    break;
                case "flushed": Flushed?.Invoke(); break;
                case "openFolder": host.OpenFolder(); break;
                case "testPaste": host.TestPaste(); break;
                case "toggle": host.Toggle(); break;
                case "keyCapture": host.KeyCapture(m["on"]?.Type == JTokenType.Boolean && (bool)m["on"]); break;
                default: Log.Write("bridge: unknown message " + (type != null && Word.IsMatch(type) ? type : "(invalid)")); break;
            }
        }

        IList<string> SafeMics()
        {
            try { return host.Mics() ?? new string[0]; }
            catch (Exception e) { Log.Write("bridge: microphone list failed: " + e.GetType().Name); return new string[0]; }
        }

        /// <summary>Store or phase changed: send the state now, or once at the end of the 100 ms window.</summary>
        public void RequestState()
        {
            if (!ready || scheduled) return;
            int since = unchecked(host.Now - lastSent);
            if (!sentOnce || since >= MinIntervalMs || since < 0) { SendState(); return; }
            scheduled = true;
            host.Schedule(MinIntervalMs - since, () => { scheduled = false; SendState(); });
        }

        void SendState()
        {
            lastSent = host.Now; sentOnce = true; stateSends++;
            host.Post(BuildState().ToString(Formatting.None));
        }

        internal JObject BuildState()
        {
            var d = store.Snapshot();
            var data = new JObject();
            foreach (var k in new[] { "cfg", "hist", "dict", "snips", "use" }) data[k] = d[k] ?? new JArray();
            return new JObject
            {
                ["type"] = "state",
                ["data"] = data,
                ["phase"] = host.Phase ?? Dictation.Idle,
                ["mics"] = new JArray(mics.Cast<object>().ToArray()),
                ["keyReady"] = host.KeyReady,
                ["log"] = new JArray((host.LogLines() ?? new string[0]).Take(LogLinesSent).Cast<object>().ToArray()),
                ["dir"] = host.DataDir ?? "",
                ["seq"] = lastSeq,
            };
        }

        /// <summary>Switches the page to a view (home, settings, ...); sent once the page is ready.</summary>
        public void ShowView(string v)
        {
            if (string.IsNullOrEmpty(v) || !Word.IsMatch(v)) return;
            if (!ready) { pendingView = v; return; }
            host.Post(new JObject { ["type"] = "view", ["v"] = v }.ToString(Formatting.None));
        }

        public void Toast(string text)
        {
            if (!ready || string.IsNullOrEmpty(text)) return;
            host.Post(new JObject { ["type"] = "toast", ["text"] = text }.ToString(Formatting.None));
        }
    }
}
