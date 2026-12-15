using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Voxa.Tests
{
    public class FakeHandler : HttpMessageHandler
    {
        public HttpRequestMessage Request; public string Body; public int Calls;
        public Func<HttpRequestMessage, HttpResponseMessage> Reply = r => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("hello") };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Calls++; Request = r; Body = r.Content == null ? null : await r.Content.ReadAsStringAsync();
            return Reply(r);
        }
    }

    public class GroqTests
    {
        const string Key = "gsk_abcdefghijklmnopqrstuvwx";
        static HttpResponseMessage Json(string s, HttpStatusCode c = HttpStatusCode.OK) => new HttpResponseMessage(c) { Content = new StringContent(s) };
        static readonly string Good = "{\"choices\":[{\"message\":{\"content\":\"  hi there \"}}]}";

        [Fact]
        public async Task TranscribeSendsMultipartFields()
        {
            var h = new FakeHandler();
            var g = new Groq(() => Key, h);
            var r = await g.Transcribe(new byte[] { 1, 2, 3 }, "en", "Zoom, a$b!c", CancellationToken.None);
            Assert.Equal("hello", r);
            Assert.Equal("https://api.groq.com/openai/v1/audio/transcriptions", h.Request.RequestUri.ToString());
            Assert.Equal("Bearer " + Key, h.Request.Headers.Authorization.ToString());
            Assert.Contains("name=model", h.Body); Assert.Contains("whisper-large-v3-turbo", h.Body);
            Assert.Contains("name=response_format", h.Body);
            Assert.Contains("name=language", h.Body);
            Assert.Contains("name=prompt", h.Body); Assert.Contains("Zoom, abc", h.Body);
            Assert.Contains("name=file", h.Body);
        }

        [Fact]
        public async Task TranscribeOmitsLanguageForAuto()
        {
            var h = new FakeHandler();
            await new Groq(() => Key, h).Transcribe(new byte[] { 1 }, "auto", "", CancellationToken.None);
            Assert.DoesNotContain("name=language", h.Body);
        }

        [Fact]
        public async Task TranscribeErrorBodyBecomesMessage()
        {
            var h = new FakeHandler { Reply = r => Json("{\"error\":{\"message\":\"Invalid API Key\"}}", HttpStatusCode.Unauthorized) };
            var e = await Assert.ThrowsAsync<VoxaException>(() => new Groq(() => Key, h).Transcribe(new byte[] { 1 }, "en", "", CancellationToken.None));
            Assert.StartsWith("{\"error\"", e.Message);
        }

        [Fact]
        public async Task TranscribeEmptyErrorUsesFallback()
        {
            var h = new FakeHandler { Reply = r => Json("", HttpStatusCode.BadGateway) };
            var e = await Assert.ThrowsAsync<VoxaException>(() => new Groq(() => Key, h).Transcribe(new byte[] { 1 }, "en", "", CancellationToken.None));
            Assert.Equal("Groq request failed", e.Message);
        }

        [Fact]
        public async Task ChatPicks120bWhenBig()
        {
            var h = new FakeHandler { Reply = r => Json(Good) };
            var g = new Groq(() => Key, h);
            Assert.Equal("hi there", await g.Chat("p", true, CancellationToken.None));
            Assert.Contains("\"model\":\"openai/gpt-oss-120b\"", h.Body);
            Assert.Contains("\"reasoning_effort\":\"low\"", h.Body);
            Assert.Contains("\"max_completion_tokens\":2000", h.Body);
            Assert.Contains("\"temperature\":0.2", h.Body);
            await g.Chat("p", false, CancellationToken.None);
            Assert.Contains("\"model\":\"openai/gpt-oss-20b\"", h.Body);
        }

        [Fact]
        public async Task ChatSkipsAfterTwoFailures()
        {
            var h = new FakeHandler { Reply = r => Json("not json") };
            var g = new Groq(() => Key, h);
            for (int i = 0; i < 2; i++)
            {
                var e = await Assert.ThrowsAsync<VoxaException>(() => g.Chat("p", false, CancellationToken.None));
                Assert.Equal("bad reply from Groq", e.Message);
            }
            Assert.Null(await g.Chat("p", false, CancellationToken.None));
            Assert.Equal(2, h.Calls);
            // the other model is unaffected
            h.Reply = r => Json(Good);
            Assert.Equal("hi there", await g.Chat("p", true, CancellationToken.None));
        }

        [Fact]
        public async Task ChatErrorMessageAndEmptyReply()
        {
            var h = new FakeHandler { Reply = r => Json("{\"error\":{\"message\":\"rate limited\"}}") };
            var g = new Groq(() => Key, h);
            Assert.Equal("rate limited", (await Assert.ThrowsAsync<VoxaException>(() => g.Chat("p", true, CancellationToken.None))).Message);
            h.Reply = r => Json("{}");
            Assert.Equal("empty reply", (await Assert.ThrowsAsync<VoxaException>(() => g.Chat("p", true, CancellationToken.None))).Message);
        }

        [Fact]
        public async Task ChatKeepsDateLikeReplyUnchanged()
        {
            var h = new FakeHandler { Reply = r => Json("{\"choices\":[{\"message\":{\"content\":\"2026-12-14T10:00:00\"}}]}") };
            Assert.Equal("2026-12-14T10:00:00", await new Groq(() => Key, h).Chat("p", true, CancellationToken.None));
        }

        [Theory]
        [InlineData("123")]
        [InlineData("{\"a\":1}")]
        [InlineData("[\"x\"]")]
        [InlineData("true")]
        public async Task ChatNonStringContentIsEmptyReply(string content)
        {
            var h = new FakeHandler { Reply = r => Json("{\"choices\":[{\"message\":{\"content\":" + content + "}}]}") };
            var e = await Assert.ThrowsAsync<VoxaException>(() => new Groq(() => Key, h).Chat("p", true, CancellationToken.None));
            Assert.Equal("empty reply", e.Message);
        }

        [Fact]
        public async Task ChatNonObjectBodyIsEmptyReply()
        {
            // JS: JSON.parse succeeds, j.choices is undefined, so "empty reply".
            var h = new FakeHandler { Reply = r => Json("[1,2]") };
            var e = await Assert.ThrowsAsync<VoxaException>(() => new Groq(() => Key, h).Chat("p", true, CancellationToken.None));
            Assert.Equal("empty reply", e.Message);
        }

        [Theory]
        [InlineData("")]
        [InlineData("short")]
        [InlineData("has space in it 1234567890")]
        public async Task ChatReturnsNullForBadKey(string key)
        {
            var h = new FakeHandler();
            Assert.Null(await new Groq(() => key, h).Chat("p", true, CancellationToken.None));
            Assert.Equal(0, h.Calls);
        }

        [Fact]
        public async Task LocalEngineRunsCommandAndCleansOutput()
        {
            var r = await LocalEngine.Run("echo [00:00.000]   hello   {file}", "C:\\x.wav", CancellationToken.None);
            Assert.Equal("hello C:\\x.wav", r);
        }

        [Fact]
        public async Task LocalEngineFailureUsesStderr()
        {
            var e = await Assert.ThrowsAsync<VoxaException>(() => LocalEngine.Run("echo boom 1>&2 & exit 3", "x", CancellationToken.None));
            Assert.StartsWith("boom", e.Message);
        }
    }
}
