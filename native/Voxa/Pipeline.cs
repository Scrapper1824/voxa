using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Voxa
{
    public sealed class VoiceResult
    {
        public string Text;
        public bool Enter;
    }

    public sealed class Mode
    {
        public string Id, Name, Desc, Prompt;
        public Mode(string id, string name, string desc, string prompt) { Id = id; Name = name; Desc = desc; Prompt = prompt; }
    }

    /// <summary>
    /// What <c>finish</c> in index.html decides for one transcript, before any AI call.
    /// <list type="bullet">
    /// <item>IsCommand: the wake phrase matched. Grab the selection, send <see cref="Pipeline.CommandPrompt"/>
    /// to the big model, and use its reply as-is (no dict, no fixTokens). A null reply means "show the
    /// Command Mode toast, record nothing".</item>
    /// <item>NeedsAi: send <see cref="Prompt"/> (big model when <see cref="Big"/>) and pass the reply to
    /// <see cref="Pipeline.AfterAi"/>.</item>
    /// <item>Otherwise <see cref="Local"/> is the final text.</item>
    /// </list>
    /// </summary>
    public sealed class Decision
    {
        public bool IsCommand;
        public string Instruction;
        public bool Enter;
        /// <summary>The text after voice commands, dict, snips, with trailing breaks removed.</summary>
        public string Text;
        /// <summary>"", "\n" or "\n\n" (from a trailing new line / new paragraph).</summary>
        public string Trail = "";
        public bool NeedsAi;
        public string Prompt;
        public bool Big;
        public string Local;
    }

    /// <summary>Port of the text pipeline in index.html (d029695). Prompts and strings are verbatim.</summary>
    public static class Pipeline
    {
        public static readonly IReadOnlyList<Mode> Modes = new[]
        {
            new Mode("clean", "Clean", "Removes ums and repeats, fixes punctuation. Keeps your words.", "Clean up this dictated text: remove filler words (um, uh, like, you know), false starts and repetitions, fix punctuation, capitalization and obvious mis-hearings. Keep the speaker's wording, tone and meaning. If the speaker corrects themselves (\"no wait, I mean…\"), keep only the correction."),
            new Mode("email", "Email", "Polished, friendly and professional, with paragraphs.", "Turn this dictated text into a polished, friendly, professional email body. Use short paragraphs. Keep every fact and request. Do not invent a subject, names or a signature that were not said."),
            new Mode("chat", "Chat", "Short and casual for Slack, Discord or texts.", "Turn this dictated text into a short, casual chat message for Slack or a text. Lowercase is fine, no greeting or sign-off, keep it brief and natural."),
            new Mode("prompt", "AI prompt", "Clear, structured instructions for Claude Code, Cursor or ChatGPT.", "Turn this dictated text into a clear, well-structured prompt for an AI coding assistant. Keep every requirement, file name and technical term exactly. Use short paragraphs or a numbered list of steps where it helps. Do not add requirements that were not said."),
            new Mode("notes", "Notes", "Bullet points you can scan later.", "Turn this dictated text into concise bullet-point notes using \"- \" bullets. Keep every fact, number, name and action item."),
            new Mode("custom", "Custom", "Your own instructions, below.", ""),
            new Mode("raw", "Raw", "Exactly what the engine heard. No AI.", ""),
        };

        public const string Smart = "Also: if the speaker corrects themselves (\"actually\", \"I mean\", \"no wait\", \"scratch that\"), keep only the corrected version. If they list things with number or sequence words (\"one … two …\", \"first … second …\"), format them as a numbered list with one item per line. Keep the tokens [[NL]] and [[NP]] exactly as written.";

        static readonly Regex Fill = Js.Re(@"\b(um+|uh+|erm|uhm|you know|i mean|sort of|kind of)\b[,.]?\s*", true);
        static readonly Regex NeedAi = Js.Re(@"\b(actually|i mean|no wait|scratch that|rather)\b|\b(one|first)\b.*\b(two|second)\b", true);
        static readonly Regex Enter = Js.Re(@"[\s,.]*\b(press|hit)\s+enter\b[\s.!]*$", true);
        static readonly Regex NewPara = Js.Re(@"[\s,.]*\bnew\s+paragraph\b[\s,.]*", true);
        static readonly Regex NewLine = Js.Re(@"[\s,.]*\b(new\s+line|next\s+line)\b[\s,.]*", true);
        static readonly Regex SpacePunct = Js.Re(@"\s+([,.!?])", false);
        static readonly Regex Spaces2 = Js.Re(@"\s{2,}", false);
        static readonly Regex EndsPunct = Js.Re(@"[.!?]$", false);
        static readonly Regex NpTok = Js.Re(@"\s*\[\[NP\]\]\s*", false);
        static readonly Regex NlTok = Js.Re(@"\s*\[\[NL\]\]\s*", false);
        static readonly Regex NlLower = new Regex("(\n)([a-z])", RegexOptions.CultureInvariant);
        static readonly Regex Trailing = Js.Re(@"(\[\[N[PL]\]\]\s*)+$", false);
        static readonly Regex NonWord = new Regex("[^A-Za-z0-9_]", RegexOptions.CultureInvariant);

        public static VoiceResult VoiceCmds(string raw)
        {
            string s = raw ?? "";
            bool enter = false;
            s = Enter.Replace(s, m => { enter = true; return ""; }, 1);
            s = NewPara.Replace(s, " [[NP]] ");
            s = NewLine.Replace(s, " [[NL]] ");
            return new VoiceResult { Text = Js.Trim(s), Enter = enter };
        }

        public static string ApplyDict(string s, IList<(string from, string to)> d)
        {
            if (d == null) return s;
            foreach (var e in d)
            {
                if (string.IsNullOrEmpty(e.from)) continue;
                var re = new Regex(Js.B + Js.Escape(e.from) + Js.B, Js.ICase);
                var to = e.to ?? "";
                s = re.Replace(s, m => Js.Substitute(to, m, s));
            }
            return s;
        }

        public static string ApplySnips(string s, IList<(string trigger, string text)> n)
        {
            if (n == null) return s;
            foreach (var e in n)
            {
                if (string.IsNullOrEmpty(e.trigger)) continue;
                var re = new Regex(Js.B + Js.Escape(e.trigger) + Js.B + "[.!]?", Js.ICase);
                var text = e.text ?? "";
                s = re.Replace(s, m => Js.Substitute(text, m, s));
            }
            return s;
        }

        public static string Basic(string s)
        {
            s = Fill.Replace(s ?? "", "");
            s = SpacePunct.Replace(s, "$1");
            s = Spaces2.Replace(s, " ");
            s = Js.Trim(s);
            if (s.Length == 0) return s;
            s = Js.UpperChar(s[0]) + s.Substring(1);
            if (!EndsPunct.IsMatch(s)) s += ".";
            return s;
        }

        public static string FixTokens(string s)
        {
            s = NpTok.Replace(s ?? "", "\n\n");
            s = NlTok.Replace(s, "\n");
            s = NlLower.Replace(s, m => m.Groups[1].Value + char.ToUpperInvariant(m.Groups[2].Value[0]));
            return Js.Trim(s);
        }

        public static int Words(string s)
        {
            int n = 0; bool inWord = false;
            foreach (char c in s ?? "")
            {
                bool ws = Js.IsSpace(c);
                if (!ws && !inWord) n++;
                inWord = !ws;
            }
            return n;
        }

        public static bool NeedsAi(string s) => NeedAi.IsMatch(s ?? "");

        /// <summary>The wake test from finish: "hey|ok|okay [,] &lt;wake&gt; [,.!]" at the start.</summary>
        public static (bool isCommand, string instruction) Wake(string raw, string wake)
        {
            raw = raw ?? "";
            var w = NonWord.Replace(wake ?? "", "");
            var re = Js.Re(@"^\s*(hey|ok|okay)[,]?\s+" + w + @"[,.!]?\s*", true);
            var m = re.Match(raw);
            if (!m.Success) return (false, null);
            return (true, raw.Substring(0, m.Index) + raw.Substring(m.Index + m.Length));
        }

        public static string CommandPrompt(string instruction, string selection) =>
            !string.IsNullOrEmpty(selection)
                ? "You are a writing assistant inside a dictation app. Apply this spoken instruction to the selected text and return ONLY the rewritten text, nothing else.\nInstruction: " + instruction + "\nSelected text:\n\"\"\"" + selection + "\"\"\""
                : "You are a writing assistant inside a dictation app. Do what this spoken instruction asks and return ONLY the text to insert at the cursor, nothing else (no preamble, no quotes).\nInstruction: " + instruction;

        /// <summary>Removes trailing [[NP]]/[[NL]] tokens from s; returns "\n\n" if any was NP, "\n" if NL, else "".</summary>
        public static string TrailingBreaks(ref string s)
        {
            var m = Trailing.Match(s ?? "");
            if (!m.Success) return "";
            s = s.Substring(0, m.Index) + s.Substring(m.Index + m.Length);
            return m.Value.Contains("NP") ? "\n\n" : "\n";
        }

        /// <summary>The cleanup prompt finish builds. Unknown modes use the clean prompt (the JS would throw).</summary>
        public static string CleanPrompt(string mode, string custom, string s, IEnumerable<string> terms)
        {
            string instr = mode == "custom" ? (custom ?? "") : (Modes.FirstOrDefault(x => x.Id == mode) ?? Modes[0]).Prompt;
            var t = string.Join(", ", terms ?? Enumerable.Empty<string>());
            return instr + "\nSpell these terms exactly: " + (t.Length > 0 ? t : "(none)") + ".\nKeep any URLs or snippet text exactly as written. " + Smart
                + "\nReturn ONLY the final text with no preamble, quotes or explanation.\nDictated text:\n\"\"\"" + s + "\"\"\"";
        }

        /// <summary>Everything finish does before the AI call. See <see cref="Decision"/>.</summary>
        public static Decision Decide(string raw, string mode, bool aiClean, string custom, string wake,
            IList<(string from, string to)> dict, IList<(string trigger, string text)> snips)
        {
            raw = raw ?? "";
            dict = dict ?? new List<(string, string)>();
            var d = new Decision();
            var (cmd, ins) = Wake(raw, wake);
            if (cmd) { d.IsCommand = true; d.Instruction = ins; d.Big = true; return d; }
            var vc = VoiceCmds(raw);
            d.Enter = vc.Enter;
            var s = ApplySnips(ApplyDict(vc.Text, dict), snips);
            d.Trail = TrailingBreaks(ref s);
            d.Text = s;
            if (mode == "raw" || !aiClean || (mode == "clean" && Words(s) < 7 && !NeedsAi(s)))
                d.Local = FixTokens(mode == "raw" ? s : Basic(s)) + d.Trail;
            else
            {
                d.NeedsAi = true;
                d.Big = mode == "email" || mode == "custom";
                d.Prompt = CleanPrompt(mode, custom, s, dict.Select(x => x.to ?? ""));
            }
            return d;
        }

        /// <summary>finish after the AI call: null reply falls back to Basic, then dict, tokens and the trail.</summary>
        public static string AfterAi(Decision d, string aiReply, IList<(string from, string to)> dict)
        {
            var o = aiReply ?? Basic(d.Text);
            o = ApplyDict(o, dict);
            return FixTokens(o) + d.Trail;
        }

        /// <summary>The Store's dict array as (from, to) pairs; missing values become "".</summary>
        public static List<(string from, string to)> DictOf(JToken arr) =>
            (arr as JArray ?? new JArray()).OfType<JObject>().Select(o => ((string)o["from"] ?? "", (string)o["to"] ?? "")).ToList();

        /// <summary>The Store's snips array as (trigger, text) pairs; missing values become "".</summary>
        public static List<(string trigger, string text)> SnipsOf(JToken arr) =>
            (arr as JArray ?? new JArray()).OfType<JObject>().Select(o => ((string)o["trigger"] ?? "", (string)o["text"] ?? "")).ToList();
    }

    /// <summary>JavaScript regex and string semantics on top of .NET (ASCII \w and \b, JS whitespace, $ = end of input).</summary>
    internal static class Js
    {
        // JS WhiteSpace + LineTerminator, the set used by \s and String.prototype.trim.
        const string Ws = @"\t\n\x0B\f\r \u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000\uFEFF";
        const string W = "A-Za-z0-9_";
        public const string B = "(?:(?<=[" + W + "])(?![" + W + "])|(?<![" + W + "])(?=[" + W + "]))";
        public const RegexOptions ICase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        public static bool IsSpace(char c) =>
            c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r' || c == ' ' || c == '\u00A0' || c == '\u1680'
            || (c >= '\u2000' && c <= '\u200A') || c == '\u2028' || c == '\u2029' || c == '\u202F' || c == '\u205F'
            || c == '\u3000' || c == '\uFEFF';

        public static string Trim(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && IsSpace(s[a])) a++;
            while (b > a && IsSpace(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        public static string TrimEnd(string s)
        {
            int b = s.Length;
            while (b > 0 && IsSpace(s[b - 1])) b--;
            return s.Substring(0, b);
        }

        /// <summary>Translates a JS (non-unicode, no m/s flag) pattern: \s \S \w \b, '.' and '$' get JS meaning.</summary>
        public static Regex Re(string js, bool ignoreCase)
        {
            var sb = new StringBuilder();
            bool inClass = false;
            for (int i = 0; i < js.Length; i++)
            {
                char c = js[i];
                if (c == '\\' && i + 1 < js.Length)
                {
                    char n = js[++i];
                    if (n == 's') sb.Append(inClass ? Ws : "[" + Ws + "]");
                    else if (n == 'S' && !inClass) sb.Append("[^" + Ws + "]");
                    else if (n == 'w') sb.Append(inClass ? W : "[" + W + "]");
                    else if (n == 'b' && !inClass) sb.Append(B);
                    else sb.Append('\\').Append(n);
                    continue;
                }
                if (inClass) { if (c == ']') inClass = false; sb.Append(c); continue; }
                if (c == '[') { inClass = true; sb.Append(c); if (i + 1 < js.Length && js[i + 1] == '^') sb.Append(js[++i]); continue; }
                if (c == '.') { sb.Append(@"[^\n\r\u2028\u2029]"); continue; }
                if (c == '$') { sb.Append(@"\z"); continue; }
                sb.Append(c);
            }
            return new Regex(sb.ToString(), ignoreCase ? ICase : RegexOptions.CultureInvariant);
        }

        /// <summary>The escape index.html applies to dict/snip text: /[.*+?^${}()|[\]\\]/g → '\\$&amp;'.</summary>
        public static string Escape(string s)
        {
            var sb = new StringBuilder(s.Length * 2);
            foreach (char c in s)
            {
                if (".*+?^${}()|[]\\".IndexOf(c) >= 0) sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>JS GetSubstitution for a pattern with no capture groups: $$ $&amp; $` $' ; anything else is literal.</summary>
        public static string Substitute(string template, Match m, string input)
        {
            if (template.IndexOf('$') < 0) return template;
            var sb = new StringBuilder();
            for (int i = 0; i < template.Length; i++)
            {
                char c = template[i];
                if (c == '$' && i + 1 < template.Length)
                {
                    char n = template[i + 1];
                    if (n == '$') { sb.Append('$'); i++; continue; }
                    if (n == '&') { sb.Append(m.Value); i++; continue; }
                    if (n == '`') { sb.Append(input, 0, m.Index); i++; continue; }
                    if (n == '\'') { sb.Append(input, m.Index + m.Length, input.Length - m.Index - m.Length); i++; continue; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>String.prototype.toUpperCase on one UTF-16 unit (with the common one-to-many mappings).</summary>
        public static string UpperChar(char c)
        {
            switch (c)
            {
                case '\u00DF': return "SS";
                case '\u0149': return "\u02BCN";
                case '\u01F0': return "J\u030C";
                case '\uFB00': return "FF";
                case '\uFB01': return "FI";
                case '\uFB02': return "FL";
                case '\uFB03': return "FFI";
                case '\uFB04': return "FFL";
                case '\uFB05':
                case '\uFB06': return "ST";
            }
            return char.ToUpperInvariant(c).ToString();
        }
    }
}
