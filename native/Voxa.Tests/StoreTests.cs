using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Voxa;
using Xunit;

public class StoreTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "voxa-test-" + Guid.NewGuid().ToString("N"));
    string P => Path.Combine(dir, "voxa-data.json");
    public StoreTests() { Directory.CreateDirectory(dir); }
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    [Fact]
    public void LoadsExistingFileAndKeepsUnknownKeys()
    {
        File.WriteAllText(P, "{\"cfg\":{\"mode\":\"email\",\"extra\":5},\"hist\":[],\"dict\":[],\"snips\":[],\"use\":[],\"zzz\":{\"a\":1}}");
        var s = new Store(P); s.Load();
        Assert.Equal("email", (string)s.Cfg["mode"]);
        s.SaveNow();
        var o = JObject.Parse(File.ReadAllText(P));
        Assert.Equal(1, (int)o["zzz"]["a"]);
        Assert.Equal(5, (int)o["cfg"]["extra"]);
    }

    [Fact]
    public void DateLikeStringsSurviveLoadAndSave()
    {
        const string raw = "{\"cfg\":{},\"hist\":[{\"out\":\"2026-12-14T10:00:00.000Z\",\"raw\":\"2026-12-14T10:00:00\"}],\"dict\":[],\"snips\":[],\"use\":[]}";
        File.WriteAllText(P, raw);
        var s = new Store(P); s.Load();
        s.SaveNow();
        var text = File.ReadAllText(P);
        Assert.Contains("\"2026-12-14T10:00:00.000Z\"", text);
        Assert.Contains("\"2026-12-14T10:00:00\"", text);
    }

    [Fact]
    public void NonObjectCfgKeepsDefaults()
    {
        File.WriteAllText(P, "{\"cfg\":null,\"hist\":[],\"dict\":[],\"snips\":[],\"use\":[]}");
        var s = new Store(P); s.Load();
        Assert.Equal("clean", s.GetCfg<string>("mode"));
    }

    [Fact]
    public void AddUsageDropsEntriesOlderThan24h()
    {
        File.WriteAllText(P, "{\"cfg\":{},\"hist\":[],\"dict\":[],\"snips\":[],\"use\":[{\"t\":1000,\"secs\":1},{\"t\":90000000,\"secs\":2},{\"t\":\"x\",\"secs\":3}]}");
        var s = new Store(P); s.Load();
        s.AddUsage(90000000 + 3600000, 4);
        var use = (JArray)s.Snapshot()["use"];
        Assert.Equal(new long[] { 90000000, 93600000 }, use.Select(u => (long)u["t"]).ToArray());
    }

    [Fact]
    public void FillsMissingCfgDefaults()
    {
        var s = new Store(P); s.Load();
        Assert.Equal("clean", (string)s.Cfg["mode"]);
        Assert.Equal("Voxa", (string)s.Cfg["wake"]);
        Assert.True((bool)s.Cfg["hands"]);
        Assert.Equal("groq", (string)s.Cfg["engine"]);
        Assert.Equal(2, ((JArray)s.Cfg["holdKeys"]).Count);
    }

    [Fact]
    public void PatchSetCfgSavesAtomically()
    {
        var s = new Store(P); s.Load();
        int changed = 0; s.Changed += () => changed++;
        s.Patch("setCfg", JObject.Parse("{\"key\":\"mode\",\"value\":\"email\"}"));
        s.SaveNow();
        Assert.Equal(1, changed);
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        Assert.Equal("email", (string)JObject.Parse(File.ReadAllText(P))["cfg"]["mode"]);
    }

    [Fact]
    public void HistoryCappedAt500NewestFirst()
    {
        var s = new Store(P); s.Load();
        for (int i = 0; i < 510; i++) s.AddHistory(new JObject { ["t"] = i, ["out"] = "x" });
        var h = (JArray)s.Data["hist"];
        Assert.Equal(500, h.Count);
        Assert.Equal(509, (int)h[0]["t"]);
        Assert.Equal(10, (int)h[499]["t"]);
    }

    [Fact]
    public void RemoveDictByIndex()
    {
        var s = new Store(P); s.Load();
        s.Patch("addDict", JObject.Parse("{\"from\":\"aa\",\"to\":\"AA\"}"));
        var d = (JArray)s.Data["dict"];
        Assert.Equal("aa", (string)d[0]["from"]);
        int n = d.Count;
        s.Patch("removeDict", JObject.Parse("{\"index\":0}"));
        Assert.Equal(n - 1, ((JArray)s.Data["dict"]).Count);
        Assert.DoesNotContain(((JArray)s.Data["dict"]), x => (string)x["from"] == "aa");
    }

    [Fact]
    public void SnipsClearHistoryAndUsage()
    {
        var s = new Store(P); s.Load();
        s.Patch("addSnip", JObject.Parse("{\"trigger\":\"t\",\"text\":\"body\"}"));
        Assert.Equal("t", (string)((JArray)s.Data["snips"])[0]["trigger"]);
        s.Patch("removeSnip", JObject.Parse("{\"index\":0}"));
        Assert.DoesNotContain(((JArray)s.Data["snips"]), x => (string)x["trigger"] == "t");
        s.AddHistory(new JObject { ["t"] = 1 });
        s.AddUsage(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), 2.5);
        Assert.Single((JArray)s.Data["use"]);
        s.Patch("clearHistory", null);
        Assert.Empty((JArray)s.Data["hist"]);
    }

    [Fact]
    public void CorruptFileIsBackedUpBeforeOverwrite()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("{ not json \"groqKey\": ");
        File.WriteAllBytes(P, bytes);
        var s = new Store(P); s.Load(); s.SaveNow();
        var bad = Directory.GetFiles(dir, "voxa-data.json.bad-*");
        Assert.Single(bad);
        Assert.Equal(bytes, File.ReadAllBytes(bad[0]));
        Assert.Equal("clean", (string)JObject.Parse(File.ReadAllText(P))["cfg"]["mode"]);
    }

    [Fact]
    public void MalformedPatchArgsAreIgnored()
    {
        var s = new Store(P); s.Load();
        int changed = 0; s.Changed += () => changed++;
        s.Patch("setCfg", null);
        s.Patch("addDict", null);
        s.Patch("removeDict", new JValue("x"));
        s.Patch("removeSnip", JObject.Parse("{}"));
        s.Patch("setCfg", JObject.Parse("{\"value\":1}"));
        s.Patch("bogus", null);
        Assert.Equal(0, changed);
        Assert.Equal(3, ((JArray)s.Data["dict"]).Count);
    }

    [Fact]
    public void SnapshotIsIndependentAndGetCfgWorks()
    {
        var s = new Store(P); s.Load();
        var snap = s.Snapshot();
        snap["cfg"]["mode"] = "zzz";
        Assert.Equal("clean", s.GetCfg<string>("mode"));
        Assert.True(s.GetCfg<bool>("hands"));
        Assert.Null(s.GetCfg<string>("nope"));
    }

    [Fact]
    public void SetDictAndSetSnipEditOneField()
    {
        var s = new Store(P); s.Load();
        s.Patch("setDict", JObject.Parse("{\"index\":1,\"key\":\"to\",\"value\":\"N8N\"}"));
        Assert.Equal("N8N", (string)s.Snapshot()["dict"][1]["to"]);
        Assert.Equal("n eight n", (string)s.Snapshot()["dict"][1]["from"]);
        s.Patch("setSnip", JObject.Parse("{\"index\":0,\"key\":\"trigger\",\"value\":\"my link\"}"));
        Assert.Equal("my link", (string)s.Snapshot()["snips"][0]["trigger"]);
        int changed = 0; s.Changed += () => changed++;
        s.Patch("setDict", JObject.Parse("{\"index\":1,\"key\":\"evil\",\"value\":\"x\"}"));
        s.Patch("setDict", JObject.Parse("{\"index\":9,\"key\":\"to\",\"value\":\"x\"}"));
        s.Patch("setSnip", JObject.Parse("{\"index\":0,\"key\":\"from\",\"value\":\"x\"}"));
        Assert.Equal(0, changed);
        Assert.Null(s.Snapshot()["dict"][1]["evil"]);
    }

    [Fact]
    public void RemoveHistByTimestamp()
    {
        var s = new Store(P); s.Load();
        s.AddHistory(new JObject { ["t"] = 100L, ["out"] = "a" });
        s.AddHistory(new JObject { ["t"] = 200L, ["out"] = "b" });
        s.Patch("removeHist", JObject.Parse("{\"t\":100}"));
        var h = (JArray)s.Snapshot()["hist"];
        Assert.Single(h);
        Assert.Equal("b", (string)h[0]["out"]);
        s.Patch("removeHist", JObject.Parse("{\"t\":999}"));
        s.Patch("removeHist", JObject.Parse("{\"t\":\"200\"}"));
        Assert.Single((JArray)s.Snapshot()["hist"]);
    }
}
