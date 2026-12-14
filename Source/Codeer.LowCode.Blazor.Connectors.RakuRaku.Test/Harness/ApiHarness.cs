using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using RakuRaku.Mock;
using System.Net;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness
{
    /// <summary>multipart の部 1 つ (テストで送った要求を確かめる)。</summary>
    public sealed record SentPart(string Name, string? FileName, string? ContentType, byte[] Content)
    {
        public string Text => Encoding.UTF8.GetString(Content);
    }

    /// <summary>送った要求の記録 (楽楽精算・楽楽請求・楽楽電子保存。ヘッダーは全部・本文はバイト列)。</summary>
    public sealed record SentApiRequest(HttpMethod Method, Uri Uri, Dictionary<string, string> Headers, string? ContentType, byte[] Body)
    {
        public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;

        public string BodyText => Encoding.UTF8.GetString(Body);

        /// <summary>multipart の部 (multipart でなければ空)。</summary>
        public List<SentPart> Parts() => ApiTestUtil.ReadParts(ContentType, Body);

        public SentPart Part(string name) => Parts().Single(e => e.Name == name);
    }

    /// <summary>偽の HTTP (楽楽精算・楽楽請求・楽楽電子保存)。決めた順に応答を返し (無くなったら例外)、送られた要求を記録する。</summary>
    public sealed class FakeApi : HttpMessageHandler
    {
        readonly Queue<Func<SentApiRequest, HttpResponseMessage>> _responses = new();

        public List<SentApiRequest> Sent { get; } = new();

        public FakeApi Respond(Func<SentApiRequest, HttpResponseMessage> response)
        {
            lock (_responses) _responses.Enqueue(response);
            return this;
        }

        public FakeApi Respond(HttpStatusCode status, string body, string contentType = "application/json", int? retryAfterSeconds = null)
            => Respond(_ =>
            {
                var message = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, contentType) };
                if (retryAfterSeconds != null) message.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds.Value));
                return message;
            });

        public FakeApi Json(string body, HttpStatusCode status = HttpStatusCode.OK) => Respond(status, body);

        public FakeApi Bytes(byte[] body, string contentType, string? fileName = null)
            => Respond(_ =>
            {
                var content = new ByteArrayContent(body);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
                if (fileName != null) content.Headers.TryAddWithoutValidation("Content-Disposition", "attachment; filename=" + fileName);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            });

        public FakeApi Throw(Exception exception) => Respond(_ => throw exception);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? Array.Empty<byte>() : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            var headers = request.Headers.ToDictionary(e => e.Key, e => string.Join(",", e.Value), StringComparer.OrdinalIgnoreCase);
            var sent = new SentApiRequest(request.Method, request.RequestUri!, headers, request.Content?.Headers.ContentType?.ToString(), body);
            lock (Sent) Sent.Add(sent);
            Func<SentApiRequest, HttpResponseMessage> next;
            lock (_responses)
            {
                if (_responses.Count == 0) throw new InvalidOperationException("No more fake responses: " + request.RequestUri);
                next = _responses.Dequeue();
            }
            return next(sent);
        }
    }

    /// <summary>
    /// 偽の HTTP (<see cref="FakeApi"/>) を相手にした楽楽精算・楽楽請求・楽楽電子保存の操作。要求数の制御は偽の時計で数える (待たずに時計を進める)。
    /// やり直しの待ちは記録するだけで待たない。
    /// </summary>
    public sealed class ApiFakeHarness
    {
        public const string SeisanUrl = "https://example.com/sample-account/";
        public const string SeikyuUrl = "https://example.com/sample-tenant/";
        //楽楽電子保存の API のホストは公開の資料にあるもの。テナント識別子は架空
        public const string DenshiHozonUrl = "https://api.rakuraku-e-hozon.jp/sampletnt01/";
        public const string Token = "fake-api-token-0123456789";

        public FakeApi Http { get; } = new();
        public FakeClock Clock { get; } = new();
        public List<TimeSpan> RetryDelays { get; } = new();

        Task RecordDelay(TimeSpan span)
        {
            lock (RetryDelays) RetryDelays.Add(span);
            return Task.CompletedTask;
        }

        internal HanbaiRateLimiter Limiter(int limit, string product) => new(limit, product) { Now = () => Clock.Now, Delay = Clock.Delay };

        internal SeisanOperations Seisan(int requestsPerMinute = SeisanSettings.MaxRequestsPerMinute, int timeoutSeconds = 60)
            => new(new SeisanSettings { Url = SeisanUrl, ApiToken = Token, TimeoutSeconds = timeoutSeconds }, Http, Limiter(requestsPerMinute, "RakuRaku Seisan")) { Delay = RecordDelay };

        internal SeikyuOperations Seikyu(int requestsPerMinute = SeikyuSettings.MaxRequestsPerMinute)
            => new(new SeikyuSettings { Url = SeikyuUrl, ApiToken = Token }, Http, Limiter(requestsPerMinute, "RakuRaku Seikyu")) { Delay = RecordDelay };

        internal DenshiHozonOperations DenshiHozon(int requestsPerMinute = DenshiHozonSettings.MaxRequestsPerMinute)
            => new(new DenshiHozonSettings { Url = DenshiHozonUrl, ApiToken = Token }, Http, Limiter(requestsPerMinute, "RakuRaku Denshi Hozon")) { Delay = RecordDelay };
    }

    /// <summary>
    /// モック (楽楽精算・楽楽請求・楽楽電子保存。楽楽販売のモックも同じアプリに立てる) をプロセスの中で立て、本物の操作の型をつなぐ。
    /// データはモックの既定の架空のサンプル (テストごとに作り直す)。要求数の制御は偽の時計で数える。
    /// </summary>
    public sealed class ApiMockHarness : IAsyncDisposable
    {
        WebApplication _app = null!;
        public MockRakuRakuSeisan Seisan { get; } = MockRakuRakuSeisan.CreateDefault();
        public MockRakuRakuSeikyu Seikyu { get; } = MockRakuRakuSeikyu.CreateDefault();
        public MockRakuRakuDenshiHozon DenshiHozon { get; } = MockRakuRakuDenshiHozon.CreateDefault();
        public MockRakuRakuHanbai Hanbai { get; } = MockRakuRakuHanbai.CreateDefault();
        public HttpMessageHandler Handler { get; private set; } = null!;
        public FakeClock Clock { get; } = new();
        public List<TimeSpan> RetryDelays { get; } = new();

        ApiMockHarness() { }

        public static async Task<ApiMockHarness> StartAsync()
        {
            var h = new ApiMockHarness();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            h._app = builder.Build();
            h._app.MapMockRakuRakuHanbai(h.Hanbai);
            h._app.MapMockRakuRakuSeisan(h.Seisan);
            h._app.MapMockRakuRakuSeikyu(h.Seikyu);
            h._app.MapMockRakuRakuDenshiHozon(h.DenshiHozon);
            await h._app.StartAsync();
            h.Handler = new AbortAsHttpRequestExceptionHandler(h._app.GetTestServer().CreateHandler());
            return h;
        }

        Task RecordDelay(TimeSpan span)
        {
            lock (RetryDelays) RetryDelays.Add(span);
            return Task.CompletedTask;
        }

        HanbaiRateLimiter Limiter(int limit, string product) => new(limit, product) { Now = () => Clock.Now, Delay = Clock.Delay };

        internal SeisanOperations SeisanOperations(string token = MockRakuRakuSeisan.ApiToken)
            => new(new SeisanSettings { Url = "http://localhost" + MockRakuRakuSeisan.BasePath + "/", ApiToken = token }, Handler,
                Limiter(SeisanSettings.MaxRequestsPerMinute, "RakuRaku Seisan")) { Delay = RecordDelay };

        internal SeikyuOperations SeikyuOperations(string token = MockRakuRakuSeikyu.ApiToken)
            => new(new SeikyuSettings { Url = "http://localhost" + MockRakuRakuSeikyu.BasePath + "/", ApiToken = token }, Handler,
                Limiter(SeikyuSettings.MaxRequestsPerMinute, "RakuRaku Seikyu")) { Delay = RecordDelay };

        /// <summary>楽楽電子保存の操作。直列の順番は Url とトークンで共有するもの (差し替えない)。</summary>
        internal DenshiHozonOperations DenshiHozonOperations(string token = MockRakuRakuDenshiHozon.ApiToken)
            => new(new DenshiHozonSettings { Url = "http://localhost" + MockRakuRakuDenshiHozon.BasePath + "/", ApiToken = token }, Handler,
                Limiter(DenshiHozonSettings.MaxRequestsPerMinute, "RakuRaku Denshi Hozon")) { Delay = RecordDelay };

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    public static class ApiTestUtil
    {
        static readonly Encoding _ms932 = CodePagesEncodingProvider.Instance.GetEncoding(932)!;

        public static byte[] Ms932(string text) => _ms932.GetBytes(text);

        public static string FromMs932(byte[] bytes) => _ms932.GetString(bytes);

        /// <summary>multipart/form-data の本文を部に分ける。</summary>
        public static List<SentPart> ReadParts(string? contentType, byte[] body)
        {
            var parts = new List<SentPart>();
            if (contentType == null || !MediaTypeHeaderValue.TryParse(contentType, out var mediaType) || mediaType.MediaType.Value != "multipart/form-data") return parts;
            var reader = new MultipartReader(HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value!, new MemoryStream(body));
            for (var section = reader.ReadNextSectionAsync().GetAwaiter().GetResult(); section != null; section = reader.ReadNextSectionAsync().GetAwaiter().GetResult())
            {
                ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition);
                using var stream = new MemoryStream();
                section.Body.CopyTo(stream);
                var fileName = disposition == null ? null : HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                parts.Add(new SentPart(HeaderUtilities.RemoveQuotes(disposition?.Name ?? default).Value ?? string.Empty, string.IsNullOrEmpty(fileName) ? null : fileName,
                    section.ContentType, stream.ToArray()));
            }
            return parts;
        }
    }
}
