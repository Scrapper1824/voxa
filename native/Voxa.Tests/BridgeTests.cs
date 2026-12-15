using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Voxa;
using Xunit;

public class BridgeTests : IDisposable
{
    sealed class FakeHost : IBridgeHost
    {
        public readonly List<JObject> Posted = new List<JObject>();
        public readonly List<(int delay, Action a)> Scheduled = new List<(int, Action)>();
        public readonly List<string> Calls = new List<string>();
        public int Clock;
        public string PhaseValue = "idle";
        public IList<string> MicList = new[] { "Mic A", "Headset (USB Audio Device)" };
        public void Post(string json) => Posted.Add(JObject.Parse(json));
        public int Now => Clock;
        public void Schedule(int delayMs, Action action) => Scheduled.Add((delayMs, action));
        public string Phase => PhaseValue;
        public bool KeyReady => true;
        public IList<string> Mics() { Calls.Add("mics"); return MicList; }
        public string[] LogLines() => Enumerable.Range(0, 60).Select(i => "line " + i).ToArray();
        public string DataDir => @"C:\Users\x\.voxa";
        public void Toggle() => Calls.Add("toggle");
        public void TestPaste() => Calls.Add("testPaste");
        public void OpenFolder() => Calls.Add("openFolder");
        public void KeyCapture(bool on) => Calls.Add("keyCapture:" + on);
        public List<JObject> States => Posted.Where(p => (string)p["type"] == "state").ToList();
    }

    readonly string dir = Path.Combine(Path.GetTempPath(), "voxa-bridge-" + Guid.NewGuid().ToString("N"));
    readonly Store store;
    readonly FakeHost host = new FakeHost();
    readonly Bridge bridge;

    public BridgeTests()
    {
        Directory.CreateDirectory(dir);
        store = new Store(Path.Combine(dir, "voxa-data.json"));
        store.Load();
        bridge = new Bridge(store, host);
        store.Changed += bridge.RequestState; // as SettingsWindow does (there via the UI thread)
    }

    public void Dispose() { store.SaveNow(); try { Directory.Delete(dir, true); } catch { } }

    [Fact]
    public void NothingIsSentBeforeReady()
    {
        store.Patch("setCfg", JObject.Parse("{\"key\":\"mode\",\"value\":\"email\"}"));
        bridge.Toast("hi");
        Assert.Empty(host.Posted);
    }

    [Fact]
    public void FlushedArrivesAfterThePatchesBeforeIt()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        string modeAtFlush = null;
        bridge.Flushed += () => modeAtFlush = store.GetCfg<string>("mode");
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"setCfg\",\"arg\":{\"key\":\"mode\",\"value\":\"email\"},\"seq\":1}");
        bridge.OnMessage("{\"type\":\"flushed\"}");
        Assert.Equal("email", modeAtFlush);
    }

    [Fact]
    public void ViewIsSentOnceThePageIsReady()
    {
        bridge.ShowView("settings");
        Assert.Empty(host.Posted);
        bridge.OnMessage("{\"type\":\"ready\"}");
        var v = Assert.Single(host.Posted, p => (string)p["type"] == "view");
        Assert.Equal("settings", (string)v["v"]);
        bridge.ShowView("bad view!"); // not a word: ignored
        Assert.Single(host.Posted, p => (string)p["type"] == "view");
    }

    [Fact]
    public void ReadySendsTheWholeState()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        var s = Assert.Single(host.States);
        Assert.Equal("idle", (string)s["phase"]);
        Assert.True((bool)s["keyReady"]);
        Assert.Equal(new[] { "Mic A", "Headset (USB Audio Device)" }, s["mics"].ToObject<string[]>());
        Assert.Equal(Bridge.LogLinesSent, ((JArray)s["log"]).Count);
        Assert.Equal(@"C:\Users\x\.voxa", (string)s["dir"]);
        var data = (JObject)s["data"];
        Assert.Equal(new[] { "cfg", "hist", "dict", "snips", "use" }, data.Properties().Select(p => p.Name).ToArray());
        Assert.Equal("clean", (string)data["cfg"]["mode"]);
        Assert.Equal(3, ((JArray)data["dict"]).Count);
    }

    [Fact]
    public void PatchMessagesGoToTheStoreAndTheStateComesBack()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        host.Clock += 1000;
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"setCfg\",\"arg\":{\"key\":\"mode\",\"value\":\"email\"}}");
        Assert.Equal("email", store.GetCfg<string>("mode"));
        Assert.Equal(2, host.States.Count);
        Assert.Equal("email", (string)host.States[1]["data"]["cfg"]["mode"]);

        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"addDict\",\"arg\":{\"from\":\"vox a\",\"to\":\"Voxa\"}}");
        Assert.Equal("Voxa", (string)store.Snapshot()["dict"][0]["to"]);
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"removeDict\",\"arg\":{\"index\":0}}");
        Assert.Equal("Claude Code", (string)store.Snapshot()["dict"][0]["to"]);
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"setCfg\",\"arg\":{\"key\":\"holdKeys\",\"value\":[\"F9\"]}}");
        Assert.Equal(new[] { "F9" }, store.GetCfg<string[]>("holdKeys"));
    }

    [Fact]
    public void StateIsThrottledToTenPerSecondWithATrailingSend()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");          // sent at t=0
        host.Clock = 30;
        store.AddUsage(1, 1);                               // within 100 ms: scheduled for t=100
        store.AddUsage(2, 1);                               // already scheduled: no second timer
        Assert.Single(host.States);
        var sched = Assert.Single(host.Scheduled);
        Assert.Equal(70, sched.delay);
        host.Clock = 100;
        sched.a();
        Assert.Equal(2, host.States.Count);
        Assert.Equal(2, ((JArray)host.States[1]["data"]["use"]).Count); // the trailing send has both changes
        host.Clock = 250;
        store.AddUsage(3, 1);                               // window passed: immediate
        Assert.Equal(3, host.States.Count);
        Assert.Single(host.Scheduled);
    }

    [Fact]
    public void HistoryAddedByADictationReachesThePageAndThePageCannotOverwriteIt()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        host.Clock = 500;
        store.AddHistory(new JObject { ["t"] = 1000L, ["out"] = "first" });
        host.Clock = 1000;
        store.AddHistory(new JObject { ["t"] = 2000L, ["out"] = "second" });
        Assert.Equal("second", (string)host.States.Last()["data"]["hist"][0]["out"]);
        // The page can only patch; there is no message that replaces data wholesale.
        host.Clock = 1500;
        bridge.OnMessage("{\"type\":\"state\",\"data\":{\"hist\":[]}}");
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"setCfg\",\"arg\":{\"key\":\"mode\",\"value\":\"chat\"}}");
        Assert.Equal(2, ((JArray)store.Snapshot()["hist"]).Count);
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"removeHist\",\"arg\":{\"t\":1000}}");
        var hist = (JArray)store.Snapshot()["hist"];
        Assert.Equal("second", (string)Assert.Single(hist)["out"]);
    }

    [Fact]
    public void StateEchoesTheLastPatchSeqEvenWhenThePatchChangesNothing()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        Assert.Equal(0, (long)host.States[0]["seq"]);
        host.Clock = 1000;
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"setCfg\",\"arg\":{\"key\":\"mode\",\"value\":\"chat\"},\"seq\":7}");
        Assert.Equal(7, (long)host.States.Last()["seq"]);
        host.Clock = 2000;
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"removeDict\",\"arg\":{\"index\":99},\"seq\":8}"); // rejected by the Store
        Assert.Equal(8, (long)host.States.Last()["seq"]);
        host.Clock = 3000;
        bridge.OnMessage("{\"type\":\"ready\"}"); // page reloaded
        Assert.Equal(0, (long)host.States.Last()["seq"]);
    }

    [Fact]
    public void OddOpsAndTypesAreNotLoggedOrApplied()
    {
        var before = store.Snapshot().ToString();
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"set\\nCfg\",\"arg\":{}}");
        bridge.OnMessage("{\"type\":\"patch\",\"op\":\"" + new string('a', 40) + "\",\"arg\":{}}");
        bridge.OnMessage("{\"type\":\"bad\\ntype\"}");
        Assert.Equal(before, store.Snapshot().ToString());
        Assert.DoesNotContain(Log.Lines, l => l.Contains("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa") || l.Contains("bad\ntype"));
    }

    [Fact]
    public void PhaseFollowsTheHost()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        host.PhaseValue = "rec"; host.Clock = 200;
        bridge.RequestState();
        Assert.Equal("rec", (string)host.States.Last()["phase"]);
    }

    [Fact]
    public void CommandsReachTheHost()
    {
        bridge.OnMessage("{\"type\":\"toggle\"}");
        bridge.OnMessage("{\"type\":\"testPaste\"}");
        bridge.OnMessage("{\"type\":\"openFolder\"}");
        bridge.OnMessage("{\"type\":\"keyCapture\",\"on\":true}");
        bridge.OnMessage("{\"type\":\"keyCapture\",\"on\":false}");
        Assert.Equal(new[] { "toggle", "testPaste", "openFolder", "keyCapture:True", "keyCapture:False" }, host.Calls);
    }

    [Fact]
    public void RefreshMicsReenumeratesAndSends()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        host.MicList = new[] { "New mic" }; host.Clock = 500;
        bridge.OnMessage("{\"type\":\"refreshMics\"}");
        Assert.Equal(2, host.Calls.Count(c => c == "mics"));
        Assert.Equal(new[] { "New mic" }, host.States.Last()["mics"].ToObject<string[]>());
    }

    [Fact]
    public void ToastIsPosted()
    {
        bridge.OnMessage("{\"type\":\"ready\"}");
        bridge.Toast("That hotkey is taken. Try another in Settings.");
        var t = host.Posted.Last();
        Assert.Equal("toast", (string)t["type"]);
        Assert.Equal("That hotkey is taken. Try another in Settings.", (string)t["text"]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("[1,2]")]
    [InlineData("{\"type\":5}")]
    [InlineData("{\"type\":\"nope\"}")]
    [InlineData("{\"type\":\"patch\"}")]
    [InlineData("{\"type\":\"patch\",\"op\":\"removeDict\",\"arg\":{\"index\":99}}")]
    [InlineData("{\"type\":\"patch\",\"op\":\"setCfg\",\"arg\":\"x\"}")]
    public void BadMessagesAreIgnored(string json)
    {
        var before = store.Snapshot().ToString();
        bridge.OnMessage(json);
        Assert.Equal(before, store.Snapshot().ToString());
        Assert.Empty(host.Calls);
    }
}
