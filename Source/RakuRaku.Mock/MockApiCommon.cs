// 楽楽精算・楽楽請求・楽楽電子保存のモックの共通部分 (要求の記録・障害の注入・multipart の読み取り)。
// 実物で確かめたものではない (各製品のモックのファイルの先頭を参照)。
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace RakuRaku.Mock
{
    /// <summary>次の要求で起こす障害 (楽楽精算・楽楽請求・楽楽電子保存のモック)。</summary>
    public enum MockApiFaultKind
    {
        /// <summary>指定したステータスと、その製品のエラーの本文を返す (Retry-After を付けられる)。</summary>
        Status,
        /// <summary>メンテナンス中の応答 (楽楽精算は HTTP 200 で 1 行目が「Status: 503 Maintenance mode」の HTML・楽楽請求は 503。楽楽電子保存は使わない = Maintenance を true にする)。</summary>
        Maintenance,
        /// <summary>200 で、知らない HTML を返す。</summary>
        Html,
        /// <summary>200 で、知らない形の JSON を返す ({"unexpected": true})。</summary>
        UnexpectedJson,
        /// <summary>処理せずに接続を切る。</summary>
        Abort,
        /// <summary>処理した (受け付けた) 後で接続を切る。</summary>
        AbortAfterProcessing,
    }

    public sealed record MockApiFault(MockApiFaultKind Kind, int Status = 500, int? RetryAfterSeconds = null, string? PathContains = null);

    /// <summary>受けた要求の記録 (本文はバイト列のまま)。</summary>
    public sealed record MockApiRequest(string Method, string Path, string? Token, string? ContentType, byte[] Body)
    {
        public string BodyText => Encoding.UTF8.GetString(Body);
    }

    /// <summary>multipart の部 1 つ。</summary>
    public sealed record MockApiPart(string Name, string? FileName, string? ContentType, byte[] Content);

    /// <summary>応答。</summary>
    public sealed record MockApiReply(int Status, byte[] Body, string ContentType, string? FileName = null)
    {
        public static MockApiReply Json(int status, JsonNode body) => new(status, Encoding.UTF8.GetBytes(body.ToJsonString()), "application/json; charset=utf-8");

        public static MockApiReply Text(int status, string body, string contentType) => new(status, Encoding.UTF8.GetBytes(body), contentType);
    }

    /// <summary>モックの共通の状態 (要求の記録・障害の注入・同時に処理している要求の数)。</summary>
    public abstract class MockApiService
    {
        readonly Queue<MockApiFault> _faults = new();
        int _inFlight;
        int _maxInFlight;

        public object Sync { get; } = new();

        public List<MockApiRequest> Requests { get; } = new();

        /// <summary>要求ごとに処理の前に待つ時間 (同時に送られたかを確かめるとき)。</summary>
        public TimeSpan ProcessingDelay { get; set; }

        /// <summary>同時に処理していた要求の数の最大。</summary>
        public int MaxInFlight => Volatile.Read(ref _maxInFlight);

        /// <summary>次の要求で障害を起こす (PathContains を指定すれば、その文字を含むパスの要求だけ)。</summary>
        public void FailNext(MockApiFault fault)
        {
            lock (Sync) _faults.Enqueue(fault);
        }

        internal MockApiFault? TakeFault(string path)
        {
            lock (Sync)
            {
                if (_faults.Count == 0) return null;
                var fault = _faults.Peek();
                if (fault.PathContains != null && !path.Contains(fault.PathContains, StringComparison.Ordinal)) return null;
                return _faults.Dequeue();
            }
        }

        public List<MockApiRequest> RequestsTo(string pathContains)
        {
            lock (Sync) return Requests.Where(e => e.Path.Contains(pathContains, StringComparison.Ordinal)).ToList();
        }

        /// <summary>要求の記録・障害の注入・数を消す (データは各製品の Reset)。</summary>
        protected void ResetCommon()
        {
            lock (Sync)
            {
                Requests.Clear();
                _faults.Clear();
                ProcessingDelay = TimeSpan.Zero;
                Volatile.Write(ref _maxInFlight, 0);
            }
        }

        internal void Enter()
        {
            var now = Interlocked.Increment(ref _inFlight);
            int max;
            while (now > (max = Volatile.Read(ref _maxInFlight)) && Interlocked.CompareExchange(ref _maxInFlight, now, max) != max) { }
        }

        internal void Leave() => Interlocked.Decrement(ref _inFlight);
    }

    /// <summary>要求の本文を確かめた結果 (断るなら応答 Rejected、通すなら処理 Process)。</summary>
    sealed class MockApiStep
    {
        public MockApiReply? Rejected { get; init; }
        public Func<MockApiReply>? Process { get; init; }

        public static implicit operator MockApiStep(MockApiReply rejected) => new() { Rejected = rejected };

        public static implicit operator MockApiStep(Func<MockApiReply> process) => new() { Process = process };
    }

    /// <summary>要求の本文を読んで確かめる。</summary>
    delegate Task<MockApiStep> MockApiPrepare(string path, byte[] body);

    /// <summary>モックの HTTP の口の共通の手順。</summary>
    static class MockApiHttp
    {
        /// <summary>
        /// 受け取る (記録・同時の数) → 障害の注入 → トークンの確かめ (checkToken が応答を返せば断る) → prepare (本文を読んで確かめる。応答を返せば断る) → 処理 (ロックの中)。
        /// </summary>
        internal static async Task HandleAsync(HttpContext context, MockApiService mock, string tokenHeader, Func<string?, MockApiReply?> checkToken,
            Func<string, MockApiFault, MockApiReply> faultReply, MockApiPrepare prepare)
        {
            mock.Enter();
            try
            {
                var path = context.Request.Path.Value ?? string.Empty;
                byte[] body;
                using (var stream = new MemoryStream())
                {
                    await context.Request.Body.CopyToAsync(stream);
                    body = stream.ToArray();
                }
                var token = context.Request.Headers[tokenHeader].FirstOrDefault();
                lock (mock.Sync) mock.Requests.Add(new MockApiRequest(context.Request.Method, path, token, context.Request.ContentType, body));
                if (TimeSpan.Zero < mock.ProcessingDelay) await Task.Delay(mock.ProcessingDelay);

                var fault = mock.TakeFault(path);
                switch (fault?.Kind)
                {
                    case MockApiFaultKind.Abort:
                        context.Abort();
                        return;
                    case MockApiFaultKind.Html:
                        await WriteAsync(context, MockApiReply.Text(200, "<!DOCTYPE html><html><body>架空の画面</body></html>", "text/html; charset=utf-8"));
                        return;
                    case MockApiFaultKind.UnexpectedJson:
                        await WriteAsync(context, MockApiReply.Json(200, new JsonObject { ["unexpected"] = true }));
                        return;
                    case MockApiFaultKind.Status or MockApiFaultKind.Maintenance:
                        if (fault.RetryAfterSeconds is { } retryAfter) context.Response.Headers["Retry-After"] = retryAfter.ToString(CultureInfo.InvariantCulture);
                        await WriteAsync(context, faultReply(path, fault));
                        return;
                }

                if (checkToken(token) is { } denied)
                {
                    await WriteAsync(context, denied);
                    return;
                }
                var prepared = await prepare(path, body);
                if (prepared.Rejected is { } rejected)
                {
                    await WriteAsync(context, rejected);
                    return;
                }
                MockApiReply reply;
                lock (mock.Sync) reply = prepared.Process!();
                if (fault?.Kind == MockApiFaultKind.AbortAfterProcessing)
                {
                    context.Abort();
                    return;
                }
                await WriteAsync(context, reply);
            }
            finally
            {
                mock.Leave();
            }
        }

        internal static async Task WriteAsync(HttpContext context, MockApiReply reply)
        {
            context.Response.StatusCode = reply.Status;
            context.Response.ContentType = reply.ContentType;
            if (reply.FileName != null) context.Response.Headers["Content-Disposition"] = "attachment; filename=" + reply.FileName;
            await context.Response.Body.WriteAsync(reply.Body);
        }

        /// <summary>multipart/form-data の本文を部に分ける (部ごとの Content-Type も保つ)。multipart でなければ null。</summary>
        internal static async Task<List<MockApiPart>?> ReadMultipartAsync(string? contentType, byte[] body)
        {
            if (contentType == null || !MediaTypeHeaderValue.TryParse(contentType, out var mediaType) ||
                !string.Equals(mediaType.MediaType.Value, "multipart/form-data", StringComparison.OrdinalIgnoreCase))
                return null;
            var boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
            if (string.IsNullOrEmpty(boundary)) return null;
            var reader = new MultipartReader(boundary, new MemoryStream(body));
            var parts = new List<MockApiPart>();
            try
            {
                for (var section = await reader.ReadNextSectionAsync(); section != null; section = await reader.ReadNextSectionAsync())
                {
                    if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)) continue;
                    using var stream = new MemoryStream();
                    await section.Body.CopyToAsync(stream);
                    var fileName = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                    parts.Add(new MockApiPart(HeaderUtilities.RemoveQuotes(disposition.Name).Value ?? string.Empty, string.IsNullOrEmpty(fileName) ? null : fileName,
                        section.ContentType, stream.ToArray()));
                }
            }
            catch (IOException)
            {
                return null;
            }
            catch (InvalidDataException)
            {
                return null;
            }
            return parts;
        }

        /// <summary>CSV (RFC 4180) を行に分ける (囲みの中の改行・重ねた '"')。最後の改行の後の空は行にしない。</summary>
        internal static List<string[]> ParseCsv(string text)
        {
            var records = new List<string[]>();
            var fields = new List<string>();
            var field = new StringBuilder();
            var inQuotes = false;
            var any = false;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (inQuotes)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else if (c == '"') inQuotes = false;
                    else field.Append(c);
                    continue;
                }
                switch (c)
                {
                    case '"':
                        inQuotes = true;
                        any = true;
                        break;
                    case ',':
                        fields.Add(field.ToString());
                        field.Clear();
                        any = true;
                        break;
                    case '\r' or '\n':
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                        fields.Add(field.ToString());
                        records.Add(fields.ToArray());
                        fields.Clear();
                        field.Clear();
                        any = false;
                        break;
                    default:
                        field.Append(c);
                        any = true;
                        break;
                }
            }
            if (any || field.Length != 0)
            {
                fields.Add(field.ToString());
                records.Add(fields.ToArray());
            }
            return records;
        }

        static readonly Lazy<Encoding> _ms932 = new(() => CodePagesEncodingProvider.Instance.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!);

        /// <summary>MS932 として読む。読めなければ null。</summary>
        internal static string? DecodeMs932(byte[] bytes)
        {
            try
            {
                return _ms932.Value.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
        }

        /// <summary>文字を MS932 にする (架空のサンプルのファイル用)。</summary>
        internal static byte[] EncodeMs932(string text) => _ms932.Value.GetBytes(text);
    }
}
