using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Voxa
{
    /// <summary>Whisper hallucination filter from index.html (d029695): SILENCE_PHRASES, hnorm, isHintEcho, isJunk, stripTrailingEcho.</summary>
    public static class Hallucination
    {
        static readonly HashSet<string> SilencePhrases = new HashSet<string>(StringComparer.Ordinal)
        {
            "thanks for watching", "thank you for watching", "you", "subtitles by the amara.org community", "please subscribe", "so",
        };

        static string Lower(string s) => s.Replace("İ", "i̇").ToLowerInvariant();

        /// <summary>hnorm: lowercase, every code point that is not a letter, number or space becomes a space, spaces collapsed, trimmed.</summary>
        public static string Norm(string s)
        {
            s = Lower(s ?? "");
            var sb = new StringBuilder(s.Length);
            bool space = false;
            for (int i = 0; i < s.Length; i++)
            {
                int len = char.IsSurrogatePair(s, i) ? 2 : 1;
                var cat = CharUnicodeInfo.GetUnicodeCategory(s, i);
                bool keep = !Js.IsSpace(s[i]) && IsLetterOrNumber(cat);
                if (keep) { if (space && sb.Length > 0) sb.Append(' '); space = false; sb.Append(s, i, len); }
                else space = true;
                i += len - 1;
            }
            return sb.ToString();
        }

        static bool IsLetterOrNumber(UnicodeCategory c) =>
            c == UnicodeCategory.UppercaseLetter || c == UnicodeCategory.LowercaseLetter || c == UnicodeCategory.TitlecaseLetter
            || c == UnicodeCategory.ModifierLetter || c == UnicodeCategory.OtherLetter
            || c == UnicodeCategory.DecimalDigitNumber || c == UnicodeCategory.LetterNumber || c == UnicodeCategory.OtherNumber;

        static bool IsHintEcho(string t, IList<string> hints)
        {
            var terms = hints.Select(Norm).Where(x => x.Length > 0).Distinct().OrderByDescending(x => x.Length).ToList();
            if (terms.Count == 0) return false;
            string rest = t;
            var counts = new Dictionary<string, int>();
            while (rest.Length > 0)
            {
                var m = terms.FirstOrDefault(x => rest == x || rest.StartsWith(x + " ", StringComparison.Ordinal));
                if (m == null) break;
                rest = Js.Trim(rest.Substring(m.Length));
                counts[m] = counts.TryGetValue(m, out var c) ? c + 1 : 1;
            }
            return counts.Values.DefaultIfEmpty(0).Max() >= 2 && rest.Length <= 4;
        }

        public static bool IsJunk(string s, IList<string> hints)
        {
            s = s ?? "";
            hints = hints ?? new string[0];
            var t = Norm(s);
            if (t.Length == 0) return true;
            var light = Js.Trim(Lower(s));
            int end = light.Length;
            while (end > 0 && ".!?,".IndexOf(light[end - 1]) >= 0) end--;
            light = CollapseSpaces(light.Substring(0, end));
            return SilencePhrases.Contains(t) || SilencePhrases.Contains(light) || IsHintEcho(t, hints);
        }

        /// <summary>Cuts a run of repeated dictionary terms (the Whisper prompt echoed back) off the end.</summary>
        public static string StripTrailingEcho(string s, IList<string> hints)
        {
            s = s ?? "";
            if (hints == null || hints.Count == 0) return s;
            for (int i = 0; i < s.Length; i++)
            {
                if ((i == 0 || Js.IsSpace(s[i - 1])) && !Js.IsSpace(s[i]) && IsHintEcho(Norm(s.Substring(i)), hints))
                    return Js.TrimEnd(s.Substring(0, i));
            }
            return s;
        }

        static string CollapseSpaces(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool prev = false;
            foreach (char c in s)
            {
                bool ws = Js.IsSpace(c);
                if (ws) { if (!prev) sb.Append(' '); }
                else sb.Append(c);
                prev = ws;
            }
            return sb.ToString();
        }
    }
}
