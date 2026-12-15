using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Voxa;
using Xunit;

/// <summary>
/// Every case in golden.json was produced by running the JS from index.html
/// (native/tools/golden.js). The C# must give exactly the same output.
/// </summary>
public class PipelineGoldenTests
{
    static readonly Lazy<JArray> Golden = new Lazy<JArray>(() =>
        JArray.Parse(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden.json"))));

    static JObject Defaults => (JObject)Golden.Value.First(c => (string)c["fn"] == "defaults")["expected"];

    public static IEnumerable<object[]> Cases() =>
        Enumerable.Range(0, Golden.Value.Count).Select(i => new object[] { i, (string)Golden.Value[i]["fn"] });

    [Fact]
    public void HasEnoughCases() => Assert.True(Golden.Value.Count >= 60, "golden cases: " + Golden.Value.Count);

    [Theory]
    [MemberData(nameof(Cases))]
    public void MatchesJs(int index, string fn)
    {
        var c = Golden.Value[index];
        var a = (JArray)c["args"];
        var e = c["expected"];
        switch (fn)
        {
            case "words": Assert.Equal((int)e, Pipeline.Words((string)a[0])); break;
            case "basic": Assert.Equal((string)e, Pipeline.Basic((string)a[0])); break;
            case "fixTokens": Assert.Equal((string)e, Pipeline.FixTokens((string)a[0])); break;
            case "needsAi": Assert.Equal((bool)e, Pipeline.NeedsAi((string)a[0])); break;
            case "voiceCmds":
                {
                    var r = Pipeline.VoiceCmds((string)a[0]);
                    Assert.Equal((string)e["text"], r.Text);
                    Assert.Equal((bool)e["enter"], r.Enter);
                    break;
                }
            case "applyDict": Assert.Equal((string)e, Pipeline.ApplyDict((string)a[0], Pipeline.DictOf(a[1]))); break;
            case "applySnips": Assert.Equal((string)e, Pipeline.ApplySnips((string)a[0], Pipeline.SnipsOf(a[1]))); break;
            case "finish": Finish((JObject)a[0], (JObject)e); break;
            case "isJunk": Assert.Equal((bool)e, Hallucination.IsJunk((string)a[0], Strings(a[1]))); break;
            case "hnorm": Assert.Equal((string)e, Hallucination.Norm((string)a[0])); break;
            case "stripTrailingEcho": Assert.Equal((string)e, Hallucination.StripTrailingEcho((string)a[0], Strings(a[1]))); break;
            case "speechStats":
                {
                    var pcm = Pcm((string)a[1]);
                    var s = SpeechGate.Analyze(pcm);
                    Assert.Equal((double)e["max"], s.Max, 9);
                    Assert.Equal((int)e["voiced"], s.Voiced);
                    Assert.Equal((int)e["first"], s.First);
                    Assert.Equal((int)e["last"], s.Last);
                    Assert.Equal((bool)e["speech"], s.Speech);
                    if (e["trim"].Type != JTokenType.Null)
                    {
                        int from = (int)e["trim"][0], to = (int)e["trim"][1];
                        Assert.Equal(pcm.Skip(from).Take(to - from).ToArray(), SpeechGate.Trim(pcm, s));
                    }
                    break;
                }
            case "pcmWav":
                Assert.Equal((string)e, Convert.ToBase64String(SpeechGate.ToWav(a[0].Select(x => (short)x).ToArray())));
                break;
            case "wavPcm":
                Assert.Equal(e.Select(x => (short)x).ToArray(), SpeechGate.WavPcm(Convert.FromBase64String((string)a[0])));
                break;
            case "modes":
                {
                    var m = (JArray)e;
                    Assert.Equal(m.Count, Pipeline.Modes.Count);
                    for (int i = 0; i < m.Count; i++)
                    {
                        Assert.Equal((string)m[i]["id"], Pipeline.Modes[i].Id);
                        Assert.Equal((string)m[i]["n"], Pipeline.Modes[i].Name);
                        Assert.Equal((string)m[i]["d"], Pipeline.Modes[i].Desc);
                        Assert.Equal((string)m[i]["p"], Pipeline.Modes[i].Prompt);
                    }
                    break;
                }
            case "smart": Assert.Equal((string)e, Pipeline.Smart); break;
            case "defaults":
                {
                    // The Store's seed dict and snips must be the ones the JS starts with.
                    var dir = Path.Combine(Path.GetTempPath(), "voxa-golden-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(dir);
                    try
                    {
                        var store = new Store(Path.Combine(dir, "voxa-data.json"));
                        store.Load();
                        var snap = store.Snapshot();
                        Assert.True(JToken.DeepEquals(e["dict"], snap["dict"]), snap["dict"].ToString());
                        Assert.True(JToken.DeepEquals(e["snips"], snap["snips"]), snap["snips"].ToString());
                    }
                    finally { try { Directory.Delete(dir, true); } catch { } }
                    break;
                }
            default: throw new Exception("unknown golden fn " + fn);
        }
    }

    // Composes the pipeline helpers the way finish() does in index.html, with a
    // stubbed AI that returns `reply` (null = no AI available).
    static void Finish(JObject a, JObject e)
    {
        var cfg = (JObject)a["cfg"];
        var dictTok = a["dict"].Type == JTokenType.Null ? Defaults["dict"] : a["dict"];
        var dict = Pipeline.DictOf(dictTok);
        var snips = Pipeline.SnipsOf(Defaults["snips"]);
        string reply = (string)a["reply"], sel = (string)a["sel"];

        var d = Pipeline.Decide((string)a["raw"], (string)cfg["mode"], (bool)cfg["aiClean"], (string)cfg["custom"], (string)cfg["wake"], dict, snips);
        string prompt = null, @out; bool? big = null;
        if (d.IsCommand)
        {
            prompt = Pipeline.CommandPrompt(d.Instruction, sel); big = true;
            @out = reply; // null: JS shows a toast and records nothing
        }
        else if (d.NeedsAi)
        {
            prompt = d.Prompt; big = d.Big;
            @out = Pipeline.AfterAi(d, reply, dict);
        }
        else @out = d.Local;

        Assert.Equal((string)e["prompt"], prompt);
        Assert.Equal(e["big"].Type == JTokenType.Null ? (bool?)null : (bool)e["big"], big);
        Assert.Equal((string)e["out"], @out);
    }

    static IList<string> Strings(JToken t) => t.Select(x => (string)x).ToList();

    static short[] Pcm(string b64)
    {
        var b = Convert.FromBase64String(b64);
        var p = new short[b.Length / 2];
        Buffer.BlockCopy(b, 0, p, 0, p.Length * 2);
        return p;
    }
}
