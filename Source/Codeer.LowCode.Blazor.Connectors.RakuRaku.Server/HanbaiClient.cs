using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽販売から受け取った成功 (2xx) の応答。本文は UTF-8 の文字 (先頭の BOM は除く)。</summary>
    sealed record HanbaiResponse(HttpStatusCode StatusCode, string? MediaType, string Text);

    /// <summary>
    /// 楽楽販売への送信。要求数の制御・やり直し・エラーの分類を受け持つ。宛先は設定の Url の下だけ。リダイレクトには従わない。
    /// 全部 POST (本文は JSON。ファイルの送信は multipart)。API トークンはヘッダー X-HD-apitoken で送る。
    /// 読み出しは 429・502 / 503 / 504・通信の失敗を 3 回までやり直す (待ち時間は Retry-After があればそれ。60 秒を超えるなら待たずに失敗)。
    /// 書き込みは送り直さない。送ったあと応答を受け取れなかった・5xx・3xx は「結果不明」、つながる前の失敗は「送っていない」。
    /// </summary>
    sealed class HanbaiClient
    {
        internal const int MaxAttempts = 4;
        internal static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(60);

        //日本語などをエスケープせずに UTF-8 のまま送る (本文は HTML に埋め込まないので、HTML 向けのエスケープは要らない)
        static readonly JsonSerializerOptions _jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        readonly HttpClient _http;
        readonly Uri _baseUri;
        readonly string _apiToken;
        readonly HanbaiRateLimiter _limiter;

        //テストで待ち時間を無くすための差し替え口 (やり直しの待ち。要求数の制御の待ちは HanbaiRateLimiter)
        internal Func<TimeSpan, Task> Delay { get; set; } = Task.Delay;

        internal HanbaiRateLimiter Limiter => _limiter;

        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        internal HanbaiClient(Uri baseUri, string apiToken, int timeoutSeconds, HanbaiRateLimiter limiter, HttpMessageHandler? handler)
        {
            _baseUri = baseUri;
            _apiToken = apiToken;
            _limiter = limiter;
            _http = handler == null
                ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
                : new HttpClient(handler, false);
            _http.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        }

        //接続が出来る前の失敗 (名前の解決・接続・TLS・プロキシ)。要求は送られていない。分類の無い例外 (HTTP の送信を差し替えたときなど) は「送られたかもしれない」として扱う
        internal static bool IsNotSent(Exception e)
            => e is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError };

        //通信の失敗・タイムアウト (呼び出し側が取り消したものは含めない)
        internal static bool IsTransport(Exception e, CancellationToken cancellationToken)
            => e is HttpRequestException || e is IOException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested);

        /// <summary>
        /// POST する。path は Url からの相対パス (api/csvexport/version/v1 など)。成功 (2xx) は応答の本文。失敗は RakuRakuException。
        /// 2xx でも本文が楽楽販売の成功の応答かどうかは見ない (API ごとに <see cref="HanbaiApi"/> が確かめる)。
        /// </summary>
        internal Task<HanbaiResponse> PostAsync(string path, JsonObject body, bool isRead, CancellationToken cancellationToken = default)
        {
            var bytes = Encoding.UTF8.GetBytes(body.ToJsonString(_jsonOptions));
            return SendAsync(path, () =>
            {
                var content = new ByteArrayContent(bytes);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
                return content;
            }, isRead, cancellationToken);
        }

        /// <summary>JSON の本文を文字にする (multipart の JSON 部に入れる。送る本文と同じ書き方)。</summary>
        internal static string ToJsonText(JsonObject body) => body.ToJsonString(_jsonOptions);

        /// <summary>
        /// POST する (本文は送るたびに作る。multipart のファイルの送信など)。isRead は送り直してよいか (読み出しと同じ扱い) で、false なら書き込みと同じ扱い
        /// (送り直さない・送った後の失敗と 5xx・3xx は結果不明)。
        /// </summary>
        internal async Task<HanbaiResponse> SendAsync(string path, Func<HttpContent> createContent, bool isRead, CancellationToken cancellationToken = default)
        {
            var uri = new Uri(_baseUri, path);
            for (var attempt = 1; ; attempt++)
            {
                await _limiter.WaitAsync(_http.Timeout, cancellationToken);
                HttpResponseMessage response;
                using (var request = new HttpRequestMessage(HttpMethod.Post, uri))
                {
                    request.Headers.TryAddWithoutValidation(HanbaiApi.TokenHeader, _apiToken);
                    request.Content = createContent();
                    try
                    {
                        response = await _http.SendAsync(request, cancellationToken);
                    }
                    catch (Exception e) when (IsTransport(e, cancellationToken))
                    {
                        if (!isRead && IsNotSent(e))
                            throw new RakuRakuException("RakuRaku Hanbai: could not connect, so nothing was sent.", RakuRakuErrorKind.ServiceUnavailable, e);
                        if (!isRead)
                            throw new RakuRakuException("RakuRaku Hanbai: the request was sent but no response was received. Whether it was processed is unknown. Check the record in RakuRaku Hanbai before retrying.",
                                RakuRakuErrorKind.WriteResultUnknown, e);
                        if (attempt < MaxAttempts)
                        {
                            await Delay(GetBackoff(attempt));
                            continue;
                        }
                        throw new RakuRakuException("RakuRaku Hanbai: could not reach the service (network error or timeout).", RakuRakuErrorKind.ServiceUnavailable, e);
                    }
                }

                using (response)
                {
                    var status = (int)response.StatusCode;
                    var isTemporary = status == 429 || response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
                    if (isRead && isTemporary && attempt < MaxAttempts)
                    {
                        var wait = GetRetryAfter(response) ?? GetBackoff(attempt);
                        if (wait <= MaxRetryAfter)
                        {
                            await Delay(wait);
                            continue;
                        }
                    }

                    string? text;
                    try
                    {
                        text = HanbaiApi.DecodeText(await response.Content.ReadAsByteArrayAsync(cancellationToken));
                    }
                    catch (Exception e) when (IsTransport(e, cancellationToken))
                    {
                        if (!isRead)
                            throw new RakuRakuException("RakuRaku Hanbai: the response could not be read. Whether the write was processed is unknown. Check the record in RakuRaku Hanbai before retrying.",
                                RakuRakuErrorKind.WriteResultUnknown, response.StatusCode, null, e);
                        throw new RakuRakuException("RakuRaku Hanbai: the response could not be read.", RakuRakuErrorKind.ServiceUnavailable, response.StatusCode, null, e);
                    }
                    if (response.IsSuccessStatusCode) return new HanbaiResponse(response.StatusCode, response.Content.Headers.ContentType?.MediaType, text);
                    throw HanbaiApi.CreateError(status, text, isRead);
                }
            }
        }

        internal static TimeSpan? GetRetryAfter(HttpResponseMessage response)
        {
            var retryAfter = response.Headers.RetryAfter;
            if (retryAfter?.Delta is { } delta) return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
            if (retryAfter?.Date is { } date)
            {
                var wait = date - DateTimeOffset.UtcNow;
                return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
            }
            return null;
        }

        internal static TimeSpan GetBackoff(int attempt)
            => TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)) + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 250));
    }
}
