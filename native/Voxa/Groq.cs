using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Voxa
{
    /// <summary>An error whose message is shown to the user as-is.</summary>
    public class VoxaException : Exception
    {
        public VoxaException(string message) : base(message) { }
    }

    /// <summary>Groq client: rawTranscribe (groq branch) and groqChat from index.html (d029695).</summary>
    public class Groq
    {
        public const string TranscribeUrl = "https://api.groq.com/openai/v1/audio/transcriptions";
        public const string ChatUrl = "https://api.groq.com/openai/v1/chat/completions";
        static readonly Regex KeyRe = new Regex(@"^[A-Za-z0-9_\-]{20,}$", RegexOptions.CultureInvariant);

        readonly Func<string> _key;
        readonly HttpClient _http;
        readonly Dictionary<string, int> _fails = new Dictionary<string, int>();
        readonly Dictionary<string, DateTime> _skipSince = new Dictionary<string, DateTime>();

        /// <summary>After 2 failures in a row a chat model is skipped for this long, then tried again with a fresh count.</summary>
        public static readonly TimeSpan SkipFor = TimeSpan.FromMinutes(5);
        /// <summary>Clock for the skip window; tests replace it.</summary>
        public Func<DateTime> Now = () => DateTime.UtcNow;

        public TimeSpan TranscribeTimeout = TimeSpan.FromSeconds(60);
        public TimeSpan ChatTimeout = TimeSpan.FromSeconds(25);

        public Groq(Func<string> key, HttpMessageHandler handler = null)
        {
            // net48 defaults to SystemDefault (the OS picks TLS 1.2 or 1.3); only force 1.2 on when that is not the case.
            if (ServicePointManager.SecurityProtocol != SecurityProtocolType.SystemDefault)
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            _key = key;
            _http = handler == null ? new HttpClient() : new HttpClient(handler);
            _http.Timeout = Timeout.InfiniteTimeSpan; // per-call timeouts below
        }

        static string Clip(string s) => s.Length > 200 ? s.Substring(0, 200) : s;

        /// <summary>hint: the dict "to" values joined ", ". Filtered to [\w ,.\-] and cut to 400 as in the JS.</summary>
        public async Task<string> Transcribe(byte[] wav, string lang, string hint, CancellationToken ct)
        {
            hint = Regex.Replace(hint ?? "", @"[^\w ,.\-]", "", RegexOptions.ECMAScript);
            if (hint.Length > 400) hint = hint.Substring(0, 400);
            var form = new MultipartFormDataContent();
            form.Add(new StringContent("whisper-large-v3-turbo"), "model");
            form.Add(new StringContent("text"), "response_format");
            if (!string.IsNullOrEmpty(lang) && lang != "auto") form.Add(new StringContent(lang), "language");
            form.Add(new StringContent(hint), "prompt");
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "rec.wav");

            string body; HttpStatusCode status;
            try { (status, body) = await Send(TranscribeUrl, form, TranscribeTimeout, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new VoxaException("Groq request failed"); }
            catch (HttpRequestException e) { throw new VoxaException(Clip(string.IsNullOrEmpty(e.Message) ? "Groq request failed" : e.Message)); }

            var o = body.Trim();
            if ((int)status >= 400 || o.StartsWith("{\"error\""))
            {
                var msg = Clip(o);
                throw new VoxaException(msg.Length > 0 ? msg : "Groq request failed");
            }
            return o;
        }

        /// <summary>
        /// Null when skipped (bad key, or the model failed twice in a row less than 5 minutes ago).
        /// "" when the model replied with empty content. Throws VoxaException on a network, HTTP or parse error.
        /// </summary>
        public async Task<string> Chat(string prompt, bool big, CancellationToken ct)
        {
            var model = big ? "openai/gpt-oss-120b" : "openai/gpt-oss-20b";
            var key = _key?.Invoke() ?? "";
            if (!KeyRe.IsMatch(key) || Skipped(model)) return null;

            var json = JsonConvert.SerializeObject(new
            {
                model,
                temperature = 0.2,
                reasoning_effort = "low",
                max_completion_tokens = 2000,
                messages = new[] { new { role = "user", content = prompt } }
            });
            var content = new StringContent(json, new UTF8Encoding(false), "application/json");

            string body; HttpStatusCode status;
            try { (status, body) = await Send(ChatUrl, content, ChatTimeout, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { Fail(model); throw new VoxaException("bad reply from Groq"); }
            catch (HttpRequestException) { Fail(model); throw new VoxaException("bad reply from Groq"); }

            JToken j;
            try { j = JsonConvert.DeserializeObject<JToken>(body, ParseSettings); }
            catch (JsonException) { Fail(model); throw new VoxaException("bad reply from Groq"); }
            if (j == null || j.Type == JTokenType.Null) { Fail(model); throw new VoxaException("bad reply from Groq"); }
            var t = Str(j as JObject, "choices[0].message.content"); // non-string content counts as empty
            // The model answered but had nothing to say (e.g. Command Mode with no selection): no result, and
            // not a failure of the model, so it doesn't count toward the skip.
            if (t != null && t.Trim().Length == 0 && (int)status < 400 && Str(j as JObject, "error.message") == null) return "";
            if (string.IsNullOrEmpty(t))
            {
                Fail(model);
                var em = Str(j as JObject, "error.message");
                throw new VoxaException(string.IsNullOrEmpty(em) ? "empty reply" : em);
            }
            lock (_fails) { _fails.Remove(model); _skipSince.Remove(model); } // a success resets the count
            return t.Trim();
        }

        // DateParseHandling.None keeps ISO-date-looking strings as written (JObject.Parse would reformat them).
        static readonly JsonSerializerSettings ParseSettings = new JsonSerializerSettings { DateParseHandling = DateParseHandling.None };

        static string Str(JObject o, string path)
        {
            var v = o?.SelectToken(path);
            return v != null && v.Type == JTokenType.String ? (string)v : null;
        }

        bool Skipped(string model)
        {
            lock (_fails)
            {
                int f; _fails.TryGetValue(model, out f);
                if (f < 2) return false;
                DateTime since;
                if (_skipSince.TryGetValue(model, out since) && Now() - since < SkipFor) return true;
                _fails.Remove(model); _skipSince.Remove(model); // the skip has expired: try again with a fresh count
                return false;
            }
        }

        void Fail(string model)
        {
            lock (_fails)
            {
                int f; _fails.TryGetValue(model, out f);
                _fails[model] = ++f;
                if (f == 2) _skipSince[model] = Now();
            }
        }

        async Task<(HttpStatusCode, string)> Send(string url, HttpContent content, TimeSpan timeout, CancellationToken ct)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(timeout);
                var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key?.Invoke() ?? "");
                using (var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false))
                    return (resp.StatusCode, await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            }
        }
    }
}
