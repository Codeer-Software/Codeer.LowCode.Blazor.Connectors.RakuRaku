using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽精算・楽楽請求・楽楽電子保存から受け取った応答 (本文はバイト列のまま)。</summary>
    sealed record RakuRakuResponse(HttpStatusCode StatusCode, string? MediaType, byte[] Body, string? FileName)
    {
        internal int Status => (int)StatusCode;

        /// <summary>本文を UTF-8 の文字にしたもの (先頭の BOM は除く)。</summary>
        internal string Text => HanbaiApi.DecodeText(Body);
    }

    /// <summary>
    /// 楽楽精算・楽楽請求・楽楽電子保存への送信。要求数の制御・直列の順番・やり直し・エラーの分類を受け持つ (楽楽販売の <see cref="HanbaiClient"/> と同じ規則)。
    /// 宛先は設定の Url の下だけ。リダイレクトには従わない。API トークンは製品ごとのヘッダーで送る。
    /// 読み出し (GET) は 429・502 / 503 / 504・通信の失敗を 3 回までやり直す (待ち時間は Retry-After があればそれ。60 秒を超えるなら待たずに失敗)。
    /// 書き込み (POST) は送り直さない。送ったあと応答を受け取れなかった・5xx・3xx は「結果不明」、つながる前の失敗は「送っていない」。
    /// 2xx の本文がサービスの成功の応答かどうかは見ない (製品ごとの Api の型が確かめる)。
    /// </summary>
    sealed class RakuRakuApiClient
    {
        //直列に送る製品の順番 (Url と API トークンごと。プロセスの中で共有する)
        static readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

        readonly HttpClient _http;
        readonly Uri _baseUri;
        readonly string _apiToken;
        readonly RakuRakuProduct _product;
        readonly HanbaiRateLimiter _limiter;
        readonly SemaphoreSlim? _gate;
        readonly Func<RakuRakuResponse, bool, RakuRakuException> _createError;

        //テストで待ち時間を無くすための差し替え口 (やり直しの待ち。要求数の制御の待ちは HanbaiRateLimiter)
        internal Func<TimeSpan, Task> Delay { get; set; } = Task.Delay;

        internal HanbaiRateLimiter Limiter => _limiter;

        internal RakuRakuProduct Product => _product;

        /// <param name="createError">2xx でない応答 → 例外 (製品ごとの本文の読み方。第 2 引数は読み出しか)。</param>
        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        /// <param name="limiter">要求数の制御を差し替えるとき (テスト)。null なら Url と API トークンで共有するもの。</param>
        internal RakuRakuApiClient(RakuRakuApiSettings settings, Func<RakuRakuResponse, bool, RakuRakuException> createError, HttpMessageHandler? handler, HanbaiRateLimiter? limiter)
        {
            settings.Validate();
            _product = settings.Product;
            _baseUri = settings.GetBaseUri();
            _apiToken = settings.ApiToken;
            _createError = createError;
            var key = settings.GetRateLimitKey();
            _limiter = limiter ?? HanbaiRateLimiter.For(key, settings.RequestsPerMinute, _product.Name);
            _gate = _product.IsSerial ? _gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1)) : null;
            _http = handler == null
                ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
                : new HttpClient(handler, false);
            _http.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        }

        /// <summary>
        /// GET する (読み出し。やり直してよい)。path は Url からの相対パス。成功 (2xx) と accept が true を返したステータスは応答、ほかは RakuRakuException。
        /// </summary>
        internal Task<RakuRakuResponse> GetAsync(string path, Func<HttpStatusCode, bool>? accept, CancellationToken cancellationToken)
            => SendAsync(HttpMethod.Get, path, null, true, accept, cancellationToken);

        /// <summary>POST する (書き込み。送り直さない)。本文は createContent が作る。成功 (2xx) は応答、ほかは RakuRakuException。</summary>
        internal Task<RakuRakuResponse> PostAsync(string path, Func<HttpContent> createContent, CancellationToken cancellationToken)
            => SendAsync(HttpMethod.Post, path, createContent, false, null, cancellationToken);

        async Task<RakuRakuResponse> SendAsync(HttpMethod method, string path, Func<HttpContent>? createContent, bool isRead, Func<HttpStatusCode, bool>? accept,
            CancellationToken cancellationToken)
        {
            var uri = new Uri(_baseUri, path);
            for (var attempt = 1; ; attempt++)
            {
                if (_gate != null && !await _gate.WaitAsync(_http.Timeout, cancellationToken))
                    throw new RakuRakuException($"{_product.Name}: the request was not sent because the previous request to the same tenant did not finish within TimeoutSeconds " +
                        "(requests are sent one at a time). Try again later.", RakuRakuErrorKind.ServiceUnavailable);
                (RakuRakuResponse? Response, TimeSpan Wait) sent;
                try
                {
                    sent = await SendOnceAsync(method, uri, createContent, isRead, accept, attempt, cancellationToken);
                }
                finally
                {
                    _gate?.Release();
                }
                if (sent.Response != null) return sent.Response;
                //やり直しの待ちは順番を持たずに待つ
                await Delay(sent.Wait);
            }
        }

        //1 回送る。応答を返すか、やり直すなら (null, 待ち時間)
        async Task<(RakuRakuResponse? Response, TimeSpan Wait)> SendOnceAsync(HttpMethod method, Uri uri, Func<HttpContent>? createContent, bool isRead,
            Func<HttpStatusCode, bool>? accept, int attempt, CancellationToken cancellationToken)
        {
            await _limiter.WaitAsync(_http.Timeout, cancellationToken);
            HttpResponseMessage response;
            using (var request = new HttpRequestMessage(method, uri))
            {
                request.Headers.TryAddWithoutValidation(_product.TokenHeader, _apiToken);
                if (createContent != null) request.Content = createContent();
                try
                {
                    response = await _http.SendAsync(request, cancellationToken);
                }
                catch (Exception e) when (HanbaiClient.IsTransport(e, cancellationToken))
                {
                    if (!isRead && HanbaiClient.IsNotSent(e))
                        throw new RakuRakuException($"{_product.Name}: could not connect, so nothing was sent.", RakuRakuErrorKind.ServiceUnavailable, e);
                    if (!isRead)
                        throw new RakuRakuException($"{_product.Name}: the request was sent but no response was received." + RakuRakuApiSupport.UnknownSuffix(_product),
                            RakuRakuErrorKind.WriteResultUnknown, e);
                    if (attempt < HanbaiClient.MaxAttempts) return (null, HanbaiClient.GetBackoff(attempt));
                    throw new RakuRakuException($"{_product.Name}: could not reach the service (network error or timeout).", RakuRakuErrorKind.ServiceUnavailable, e);
                }
            }

            using (response)
            {
                var status = (int)response.StatusCode;
                var isTemporary = status == 429 || response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
                if (isRead && isTemporary && attempt < HanbaiClient.MaxAttempts)
                {
                    var wait = HanbaiClient.GetRetryAfter(response) ?? HanbaiClient.GetBackoff(attempt);
                    if (wait <= HanbaiClient.MaxRetryAfter) return (null, wait);
                }

                byte[] body;
                try
                {
                    body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                }
                catch (Exception e) when (HanbaiClient.IsTransport(e, cancellationToken))
                {
                    if (!isRead)
                        throw new RakuRakuException($"{_product.Name}: the response could not be read." + RakuRakuApiSupport.UnknownSuffix(_product),
                            RakuRakuErrorKind.WriteResultUnknown, response.StatusCode, null, e);
                    throw new RakuRakuException($"{_product.Name}: the response could not be read.", RakuRakuErrorKind.ServiceUnavailable, response.StatusCode, null, e);
                }
                var result = new RakuRakuResponse(response.StatusCode, response.Content.Headers.ContentType?.MediaType, body, GetFileName(response.Content.Headers.ContentDisposition));
                if (response.IsSuccessStatusCode || accept?.Invoke(response.StatusCode) == true) return (result, TimeSpan.Zero);
                throw _createError(result, isRead);
            }
        }

        //Content-Disposition のファイル名 (フォルダ・制御文字は落とす)。無ければ null
        static string? GetFileName(ContentDispositionHeaderValue? disposition)
        {
            var name = disposition?.FileNameStar ?? disposition?.FileName;
            if (string.IsNullOrEmpty(name)) return null;
            name = name.Trim().Trim('"');
            name = name[(name.LastIndexOfAny(new[] { '/', '\\' }) + 1)..];
            return name.Length == 0 || name.Any(char.IsControl) || name is "." or ".." ? null : name;
        }
    }
}
