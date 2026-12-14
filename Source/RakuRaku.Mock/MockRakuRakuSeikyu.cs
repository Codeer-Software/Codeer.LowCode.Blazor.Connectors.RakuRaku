// =====================================================================================================
// 楽楽請求の API のモック (マスタインポート・マスタインポート状況取得)。
// 実物の楽楽請求で確かめたものではない。公開の資料 (API 連携オプションのマスタの仕様) から作った想像の形で、
// 資料に書かれていない点 (応答の項目の位置・取込の進み方・成功の status で失敗した行がある場合・エラーの本文の細部) は
// コネクター (SeikyuApi) が置いた仮定と同じ形にしてある。実物で違いが分かったら、コネクターとこのモックを一緒に直す。
// 仕訳とマスタの削除の口は無い (コネクターも作っていない)。データはすべて架空のサンプル。
// =====================================================================================================
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RakuRaku.Mock
{
    /// <summary>楽楽請求のマスタの取込 1 つ。</summary>
    public sealed class MockSeikyuImportJob
    {
        public long Id { get; init; }
        public int Type { get; init; }
        public bool SkipFirstLine { get; init; }
        public bool? SendPasswordMail { get; init; }
        public string FileName { get; init; } = string.Empty;
        public string? FileContentType { get; init; }
        public byte[] Content { get; init; } = Array.Empty<byte>();
        /// <summary>1 準備中・2 取込中・3 成功・4 失敗。</summary>
        public int Status { get; set; } = 1;
        public int? SuccessCount { get; set; }
        public int? ErrorCount { get; set; }
        public string? StartedAt { get; set; }
        public string? FinishedAt { get; set; }
        /// <summary>状況の確認を受けた回数 (1 回目は取込中・2 回目に取り込んで成功か失敗)。</summary>
        public int Checks { get; set; }
    }

    /// <summary>
    /// 楽楽請求 (1 テナント) のモック。マスタ (type → コード → 行)・取込・障害の注入・要求の記録を持つ。
    /// 取込は 1 列目 (コード) が空の行を失敗として数える。取り込めた行が 0 で失敗した行があれば status 4 (失敗)、ほかは 3 (成功)。
    /// </summary>
    public sealed class MockRakuRakuSeikyu : MockApiService
    {
        /// <summary>テナントのパス (コネクターの Url は http://ホスト/seikyu-mock/)。</summary>
        public const string BasePath = "/seikyu-mock";

        /// <summary>API トークン (架空)。</summary>
        public const string ApiToken = "mock-seikyu-token-000000000000";

        public const string TokenHeader = "X-SK-apitoken";

        public Dictionary<int, Dictionary<string, string[]>> Masters { get; } = new();
        public Dictionary<long, MockSeikyuImportJob> Jobs { get; } = new();
        public long NextJobId { get; set; } = 1;
        public int MaxFileBytes { get; set; } = 10_000_000;

        /// <summary>取込を失敗で終わったことにする (status 4。件数は 0 と行の数)。</summary>
        public void Fail(long jobId)
        {
            lock (Sync)
            {
                var job = Jobs[jobId];
                job.Status = 4;
                job.SuccessCount = 0;
                job.ErrorCount = Math.Max(1, MockApiHttp.ParseCsv(MockApiHttp.DecodeMs932(job.Content) ?? string.Empty).Count - (job.SkipFirstLine ? 1 : 0));
                job.StartedAt ??= "2026-04-01T09:00:00";
                job.FinishedAt = "2026-04-01T09:00:05";
            }
        }

        public void Reset()
        {
            var initial = CreateDefault();
            ResetCommon();
            lock (Sync)
            {
                Masters.Clear();
                foreach (var (key, value) in initial.Masters) Masters[key] = value;
                Jobs.Clear();
                NextJobId = initial.NextJobId;
                MaxFileBytes = initial.MaxFileBytes;
            }
        }

        /// <summary>既定の架空のサンプル (取引先 2 件)。</summary>
        public static MockRakuRakuSeikyu CreateDefault()
        {
            var mock = new MockRakuRakuSeikyu();
            for (var type = 1; type <= 9; type++) mock.Masters[type] = new Dictionary<string, string[]>(StringComparer.Ordinal);
            mock.Masters[1]["C001"] = new[] { "C001", "架空商事" };
            mock.Masters[1]["C002"] = new[] { "C002", "見本物産" };
            return mock;
        }

        internal static MockApiReply Invalid(string name, string msg)
            => MockApiReply.Json(400, new JsonObject { ["errors"] = new JsonArray(new JsonObject { ["name"] = name, ["msg"] = msg }) });

        //2 回目の照会で取り込む (同じコードは更新)
        internal void Import(MockSeikyuImportJob job)
        {
            var rows = MockApiHttp.ParseCsv(MockApiHttp.DecodeMs932(job.Content) ?? string.Empty).Skip(job.SkipFirstLine ? 1 : 0).ToList();
            var master = Masters[job.Type];
            int success = 0, errors = 0;
            foreach (var row in rows)
            {
                var code = row.Length == 0 ? string.Empty : row[0].Trim();
                if (code.Length == 0)
                {
                    errors++;
                    continue;
                }
                master[code] = row;
                success++;
            }
            job.Status = success == 0 && errors != 0 ? 4 : 3;
            job.SuccessCount = success;
            job.ErrorCount = errors;
            job.FinishedAt = "2026-04-01T09:00:05";
        }
    }

    public static class MockRakuRakuSeikyuEndpoints
    {
        /// <summary>
        /// 楽楽請求のモックの口を足す: {BasePath}/api/v1/masters/import (POST・multipart の data と file)・{BasePath}/api/v1/masters/import/{id} (GET)。
        /// </summary>
        public static IEndpointRouteBuilder MapMockRakuRakuSeikyu(this IEndpointRouteBuilder app, MockRakuRakuSeikyu mock)
        {
            var basePath = MockRakuRakuSeikyu.BasePath + "/api/v1";
            app.MapPost(basePath + "/masters/import", context => HandleAsync(context, mock, ImportStep(context, mock)));
            app.MapGet(basePath + "/masters/import/{id}", context => HandleAsync(context, mock, StatusStep(context, mock)));
            return app;
        }

        static MockApiPrepare ImportStep(HttpContext context, MockRakuRakuSeikyu mock) => (path, body) => ImportAsync(context, mock, body);

        static MockApiPrepare StatusStep(HttpContext context, MockRakuRakuSeikyu mock)
            => (path, body) => Task.FromResult<MockApiStep>((Func<MockApiReply>)(() => Status(mock, (string)context.Request.RouteValues["id"]!)));

        static Task HandleAsync(HttpContext context, MockRakuRakuSeikyu mock, MockApiPrepare prepare)
            => MockApiHttp.HandleAsync(context, mock, MockRakuRakuSeikyu.TokenHeader,
                token => token == MockRakuRakuSeikyu.ApiToken ? null : MockApiReply.Json(401, new JsonObject { ["code"] = "UNAUTHORIZED" }),
                (path, fault) => fault.Kind == MockApiFaultKind.Maintenance
                    //資料: サービス停止のあるメンテナンス中は 503
                    ? MockApiReply.Text(503, "<!DOCTYPE html><html><body>ただいまメンテナンス中です</body></html>", "text/html; charset=utf-8")
                    : MockApiReply.Json(fault.Status, new JsonObject { ["code"] = "MOCK_FAULT" }),
                prepare);

        static async Task<MockApiStep> ImportAsync(HttpContext context, MockRakuRakuSeikyu mock, byte[] body)
        {
            var parts = await MockApiHttp.ReadMultipartAsync(context.Request.ContentType, body);
            if (parts == null) return MockApiReply.Json(415, new JsonObject { ["code"] = "UNSUPPORTED_MEDIA_TYPE" });
            var dataPart = parts.FirstOrDefault(e => e.Name == "data");
            var filePart = parts.FirstOrDefault(e => e.Name == "file");
            if (dataPart == null) return MockRakuRakuSeikyu.Invalid("data", "必須です。");
            if (filePart == null || string.IsNullOrEmpty(filePart.FileName)) return MockRakuRakuSeikyu.Invalid("file", "必須です。");
            JsonObject data;
            try
            {
                data = JsonNode.Parse(dataPart.Content) as JsonObject ?? throw new JsonException();
            }
            catch (JsonException)
            {
                return MockRakuRakuSeikyu.Invalid("data", "JSON の形式が正しくありません。");
            }
            var type = data["type"] is JsonValue typeValue && typeValue.TryGetValue<int>(out var t) ? t : (int?)null;
            if (type is not (>= 1 and <= 9)) return MockRakuRakuSeikyu.Invalid("type", "値が正しくありません。");
            if (data["isSkippedFirstLine"] is not JsonValue skipValue || !skipValue.TryGetValue<bool>(out var skip))
                return MockRakuRakuSeikyu.Invalid("isSkippedFirstLine", "必須です。");
            bool? sendPasswordMail = data["isSendPasswordMail"] is JsonValue mailValue && mailValue.TryGetValue<bool>(out var mail) ? mail : null;
            if (type == 2 && sendPasswordMail == null) return MockRakuRakuSeikyu.Invalid("isSendPasswordMail", "社員の取込では必須です。");
            if (type == 8 && data["customMasterSettingName"] == null) return MockRakuRakuSeikyu.Invalid("customMasterSettingName", "汎用マスタの取込では必須です。");
            if (mock.MaxFileBytes < filePart.Content.Length) return MockRakuRakuSeikyu.Invalid("file", "ファイルサイズの上限を超えています。");
            if (MockApiHttp.DecodeMs932(filePart.Content) == null) return MockRakuRakuSeikyu.Invalid("file", "文字コードは MS932 を指定してください。");

            return (Func<MockApiReply>)(() =>
            {
                var job = new MockSeikyuImportJob
                {
                    Id = mock.NextJobId++,
                    Type = type.Value,
                    SkipFirstLine = skip,
                    SendPasswordMail = sendPasswordMail,
                    FileName = filePart.FileName!,
                    FileContentType = filePart.ContentType,
                    Content = filePart.Content,
                };
                mock.Jobs[job.Id] = job;
                return MockApiReply.Json(200, new JsonObject { ["masterImportJobId"] = job.Id });
            });
        }

        static MockApiReply Status(MockRakuRakuSeikyu mock, string id)
        {
            if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var jobId) || !mock.Jobs.TryGetValue(jobId, out var job))
                return MockApiReply.Json(404, new JsonObject { ["code"] = "NOT_FOUND" });
            job.Checks++;
            if (job.Status == 1)
            {
                job.Status = 2;
                job.StartedAt = "2026-04-01T09:00:00";
            }
            else if (job.Status == 2 && 2 <= job.Checks) mock.Import(job);
            var body = new JsonObject { ["type"] = job.Type, ["methodType"] = 2, ["status"] = job.Status };
            if (job.StartedAt != null) body["startedAt"] = job.StartedAt;
            if (job.FinishedAt != null) body["finishedAt"] = job.FinishedAt;
            if (job.SuccessCount != null) body["successCount"] = job.SuccessCount;
            if (job.ErrorCount != null) body["errorCount"] = job.ErrorCount;
            return MockApiReply.Json(200, body);
        }
    }
}
