using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Voxa
{
    /// <summary>The only writer of voxa-data.json. Shape {cfg, hist, dict, snips, use}; unknown keys are preserved.</summary>
    public class Store
    {
        public const int HistoryCap = 500;
        readonly string path;
        readonly object L = new object();
        Timer timer;

        public Store(string path) { this.path = path; Data = Defaults(); }

        public static string DefaultPath => Path.Combine(Log.DataDir, "voxa-data.json");

        // Callers must not mutate Data/Cfg directly; use Patch/AddHistory/AddUsage, Snapshot() and GetCfg<T>().
        public JObject Data { get; private set; }
        public JObject Cfg => (JObject)Data["cfg"];

        /// <summary>Deep copy of all data, taken under the store lock.</summary>
        public JObject Snapshot() { lock (L) return (JObject)Data.DeepClone(); }

        public T GetCfg<T>(string key)
        {
            lock (L)
            {
                var v = Cfg[key];
                if (v == null || v.Type == JTokenType.Null) return default(T);
                try { return v.ToObject<T>(); } catch { return default(T); }
            }
        }
        public event Action Changed;

        static JObject DefaultCfg() => new JObject
        {
            ["engine"] = "groq",
            ["groqKey"] = "",
            ["localCmd"] = "whisper-cli -m \"%USERPROFILE%\\whisper\\ggml-base.en.bin\" -f \"{file}\" -nt -np",
            ["hotkey"] = "CmdOrCtrl+Shift+Space",
            ["holdKeys"] = new JArray("ControlLeft", "AltLeft"),
            ["mic"] = "",
            ["mode"] = "clean",
            ["autoPaste"] = true,
            ["aiClean"] = true,
            ["notify"] = false,
            ["custom"] = "Write like a confident founder: short sentences, no fluff.",
            ["wake"] = "Voxa",
            ["lang"] = "en",
            ["hands"] = true,
        };

        static JObject Defaults() => new JObject
        {
            ["cfg"] = DefaultCfg(),
            ["hist"] = new JArray(),
            ["dict"] = new JArray(
                new JObject { ["from"] = "claude code", ["to"] = "Claude Code" },
                new JObject { ["from"] = "n eight n", ["to"] = "n8n" },
                new JObject { ["from"] = "go high level", ["to"] = "GoHighLevel" }),
            ["snips"] = new JArray(new JObject
            {
                ["trigger"] = "my booking link",
                ["text"] = "You can grab a time that works for you here: https://cal.com/your-link"
            }),
            ["use"] = new JArray(),
        };

        public void Load()
        {
            lock (L)
            {
                var d = Defaults();
                try
                {
                    if (File.Exists(path))
                    {
                        JObject o;
                        try { o = JsonConvert.DeserializeObject<JObject>(File.ReadAllText(path, Encoding.UTF8), new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }) ?? throw new JsonException("empty"); }
                        catch (Exception e)
                        {
                            var bad = path + ".bad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                            try { File.Copy(path, bad, true); Log.Write("Store.Load: unreadable data file (" + e.GetType().Name + "), kept a copy at " + Path.GetFileName(bad)); }
                            catch (Exception e2) { Log.Write("Store.Load: unreadable data file and backup failed: " + e2.GetType().Name); }
                            o = new JObject();
                        }
                        foreach (var p in o.Properties())
                        {
                            if (p.Name == "cfg" && p.Value is JObject c)
                            {
                                var cfg = (JObject)d["cfg"];
                                foreach (var cp in c.Properties()) cfg[cp.Name] = cp.Value.DeepClone();
                            }
                            else if (p.Name == "cfg" || ((p.Name == "hist" || p.Name == "dict" || p.Name == "snips" || p.Name == "use") && !(p.Value is JArray))) { } // wrong shape: keep the defaults
                            else d[p.Name] = p.Value.DeepClone();
                        }
                    }
                }
                catch (Exception e) { Log.Write("Store.Load failed: " + e.GetType().Name); }
                Data = d;
            }
        }

        /// <summary>Debounced (250 ms) atomic save.</summary>
        public void Save()
        {
            lock (L)
            {
                if (timer == null) timer = new Timer(_ => SaveNow(), null, 250, Timeout.Infinite);
                else timer.Change(250, Timeout.Infinite);
            }
        }

        public void SaveNow()
        {
            lock (L)
            {
                timer?.Change(Timeout.Infinite, Timeout.Infinite);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var tmp = path + ".tmp";
                    File.WriteAllText(tmp, Data.ToString(Formatting.None), new UTF8Encoding(false)); // under lock
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                }
                catch (Exception e) { Log.Write("Store.Save failed: " + e.GetType().Name); }
            }
        }

        JArray Arr(string k) { if (!(Data[k] is JArray a)) Data[k] = a = new JArray(); return a; }

        public void Patch(string op, JToken arg)
        {
            lock (L)
            {
                try
                {
                    if (!Apply(op, arg)) return;
                }
                catch (Exception e) { Log.Write("Store.Patch " + op + " ignored: " + e.GetType().Name); return; }
            }
            Touched();
        }

        bool Apply(string op, JToken arg)
        {
                if (op != "clearHistory" && !(arg is JObject)) { Log.Write("Store.Patch " + op + ": bad argument"); return false; }
                switch (op)
                {
                    case "setCfg": { var k = (string)arg["key"]; if (string.IsNullOrEmpty(k)) { Log.Write("Store.Patch setCfg: no key"); return false; } Cfg[k] = arg["value"]?.DeepClone() ?? JValue.CreateNull(); break; }
                    case "addDict": Arr("dict").Insert(0, new JObject { ["from"] = (string)arg["from"], ["to"] = (string)arg["to"] }); break;
                    case "removeDict": if (!RemoveAt(Arr("dict"), ToInt(arg["index"]))) return false; break;
                    case "addSnip": Arr("snips").Insert(0, new JObject { ["trigger"] = (string)arg["trigger"], ["text"] = (string)arg["text"] }); break;
                    case "removeSnip": if (!RemoveAt(Arr("snips"), ToInt(arg["index"]))) return false; break;
                    case "setDict": if (!SetField(Arr("dict"), arg, "from", "to")) return false; break;
                    case "setSnip": if (!SetField(Arr("snips"), arg, "trigger", "text")) return false; break;
                    case "removeHist":
                        {
                            // By timestamp, not index: a dictation can add an entry while the page is open.
                            var t = arg["t"];
                            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return false;
                            var a = Arr("hist");
                            double want = (double)t;
                            var hit = a.FirstOrDefault(h => h is JObject o && IsNum(o["t"]) && (double)o["t"] == want);
                            if (hit == null) return false;
                            a.Remove(hit);
                            break;
                        }
                    case "clearHistory": Data["hist"] = new JArray(); break;
                    default: Log.Write("Store.Patch: unknown op " + op); return false;
                }
                return true;
        }

        static bool IsNum(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float);
        static int ToInt(JToken t) { if (!IsNum(t)) return -1; return (int)t; }

        /// <summary>{index, key, value}: edits one field of a dict or snippet row; only the two named keys are allowed.</summary>
        static bool SetField(JArray a, JToken arg, string k1, string k2)
        {
            int i = ToInt(arg["index"]);
            var k = (string)arg["key"];
            if (i < 0 || i >= a.Count || !(a[i] is JObject row) || (k != k1 && k != k2)) return false;
            row[k] = (string)arg["value"] ?? "";
            return true;
        }
        static bool RemoveAt(JArray a, int i) { if (i < 0 || i >= a.Count) return false; a.RemoveAt(i); return true; }

        public void AddHistory(JObject h)
        {
            lock (L)
            {
                var a = Arr("hist");
                a.Insert(0, h);
                while (a.Count > HistoryCap) a.RemoveAt(a.Count - 1);
            }
            Touched();
        }

        public void AddUsage(long t, double secs)
        {
            lock (L)
            {
                var a = Arr("use");
                a.Add(new JObject { ["t"] = t, ["secs"] = secs });
                // Only the last 24 h are shown (renderUsage), so older entries are dropped, as the JS did.
                var sorted = new JArray(a.Where(x => x is JObject o && IsNum(o["t"]) && (double)o["t"] > t - 86400000d).OrderBy(x => (long)x["t"]));
                Data["use"] = sorted;
            }
            Touched();
        }

        void Touched() { Save(); Changed?.Invoke(); }
    }
}
