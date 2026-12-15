using System;
using System.IO;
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

        public JObject Data { get; private set; }
        public JObject Cfg => (JObject)Data["cfg"];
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
                        var o = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
                        foreach (var p in o.Properties())
                        {
                            if (p.Name == "cfg" && p.Value is JObject c)
                            {
                                var cfg = (JObject)d["cfg"];
                                foreach (var cp in c.Properties()) cfg[cp.Name] = cp.Value.DeepClone();
                            }
                            else if ((p.Name == "hist" || p.Name == "dict" || p.Name == "snips" || p.Name == "use") && !(p.Value is JArray)) { }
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
                    File.WriteAllText(tmp, Data.ToString(Formatting.None), new UTF8Encoding(false));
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
                switch (op)
                {
                    case "setCfg": Cfg[(string)arg["key"]] = arg["value"]?.DeepClone() ?? JValue.CreateNull(); break;
                    case "addDict": Arr("dict").Insert(0, new JObject { ["from"] = (string)arg["from"], ["to"] = (string)arg["to"] }); break;
                    case "removeDict": RemoveAt(Arr("dict"), (int)arg["index"]); break;
                    case "addSnip": Arr("snips").Insert(0, new JObject { ["trigger"] = (string)arg["trigger"], ["text"] = (string)arg["text"] }); break;
                    case "removeSnip": RemoveAt(Arr("snips"), (int)arg["index"]); break;
                    case "clearHistory": Data["hist"] = new JArray(); break;
                    default: Log.Write("Store.Patch: unknown op " + op); return;
                }
            }
            Touched();
        }

        static void RemoveAt(JArray a, int i) { if (i >= 0 && i < a.Count) a.RemoveAt(i); }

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
                var sorted = new JArray(System.Linq.Enumerable.OrderBy(a, x => (long)x["t"]));
                Data["use"] = sorted;
            }
            Touched();
        }

        void Touched() { Save(); Changed?.Invoke(); }
    }
}
