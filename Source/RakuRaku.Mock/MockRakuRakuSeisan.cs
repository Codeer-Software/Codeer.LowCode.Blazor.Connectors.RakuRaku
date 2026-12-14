// =====================================================================================================
// 楽楽精算の API のモック (マスタの CSV 取込・取込状況の確認・自動ファイル出力の取得)。
// 実物の楽楽精算で確かめたものではない。公開のマニュアルから作った想像の形で、
// マニュアルに書かれていない点 (json 部の値の型・応答の件数の位置・取込の進み方・重複を飛ばした行の数え方・CSV の 1 行目を見出しとして飛ばすか) は
// コネクター (SeisanApi) が置いた仮定と同じ形にしてある。実物で違いが分かったら、コネクターとこのモックを一緒に直す。
// データはすべて架空のサンプル。
// =====================================================================================================
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RakuRaku.Mock
{
    /// <summary>楽楽精算の CSV 取込の処理 (予約 1 つ)。</summary>
    public sealed class MockSeisanImportProcess
    {
        public string ProcessId { get; init; } = string.Empty;
        public int MasterId { get; init; }
        public int DuplicateKey { get; init; }
        public string FileName { get; init; } = string.Empty;
        public byte[] Content { get; init; } = Array.Empty<byte>();
        /// <summary>wait・active・complete・abort・error。</summary>
        public string ProcessStatus { get; set; } = "wait";
        public int? SuccessCount { get; set; }
        public int? FailureCount { get; set; }
        /// <summary>状況の確認を受けた回数 (1 回目は wait・2 回目に取り込んで complete)。</summary>
        public int Checks { get; set; }
    }

    /// <summary>
    /// 楽楽精算 (1 アカウント) のモック。マスタ (masterId → コード → 行)・取込の処理・自動出力のファイル・障害の注入・要求の記録を持つ。
    /// 取込は 1 行目を見出しとして飛ばし、1 列目 (コード) が空の行を失敗として数える。重複を飛ばした行は取り込めた件数に数える。
    /// </summary>
    public sealed class MockRakuRakuSeisan : MockApiService
    {
        /// <summary>アカウントのパス (コネクターの Url は http://ホスト/seisan-mock/)。</summary>
        public const string BasePath = "/seisan-mock";

        /// <summary>API トークン (架空)。</summary>
        public const string ApiToken = "mock-seisan-token-000000000000";

        public const string TokenHeader = "X-RS-apitoken";

        /// <summary>仕訳データの自動ファイル出力の設定 ID (架空の仕訳の CSV を返す)。</summary>
        public const string JournalFileGenerateId = "301";

        /// <summary>出力したことの無い自動ファイル出力の設定 ID (対象データなし)。</summary>
        public const string EmptyFileGenerateId = "302";

        /// <summary>知っている masterId (社員・部門・役職・支払先・プロジェクト・承認者の設定・汎用マスタ 1～5)。</summary>
        public static readonly int[] MasterIds = { 0, 1, 2, 3, 4, 18, 81, 82, 83, 84, 85 };

        public Dictionary<int, Dictionary<string, string[]>> Masters { get; } = new();
        public Dictionary<string, MockSeisanImportProcess> ImportProcesses { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (string FileName, byte[] Content)> GeneratedFiles { get; } = new(StringComparer.Ordinal);
        public long NextProcessId { get; set; } = 101;
        public int MaxFileBytes { get; set; } = 5_000_000;
        public int MaxRows { get; set; } = 50_000;

        /// <summary>取込を強制終了したことにする (abort。取り込めた件数は 0)。</summary>
        public void ForceTerminate(string processId)
        {
            lock (Sync)
            {
                var process = ImportProcesses[processId];
                process.ProcessStatus = "abort";
                process.SuccessCount = 0;
                process.FailureCount = 0;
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
                ImportProcesses.Clear();
                GeneratedFiles.Clear();
                foreach (var (key, value) in initial.GeneratedFiles) GeneratedFiles[key] = value;
                NextProcessId = initial.NextProcessId;
                MaxFileBytes = initial.MaxFileBytes;
                MaxRows = initial.MaxRows;
            }
        }

        /// <summary>既定の架空のサンプル (プロジェクト 2 件・仕訳の自動出力のファイル 1 つ)。</summary>
        public static MockRakuRakuSeisan CreateDefault()
        {
            var mock = new MockRakuRakuSeisan();
            foreach (var id in MasterIds) mock.Masters[id] = new Dictionary<string, string[]>(StringComparer.Ordinal);
            mock.Masters[4]["P001"] = new[] { "P001", "架空案件A" };
            mock.Masters[4]["P002"] = new[] { "P002", "架空案件B" };
            mock.GeneratedFiles[JournalFileGenerateId] = ("shiwake_date_20260401_020000000.csv", MockApiHttp.EncodeMs932(
                "伝票番号,日付,借方科目,借方金額,貸方科目,貸方金額,摘要,プロジェクト\r\n" +
                "1,2026/04/01,旅費交通費,1200,未払金,1200,架空の出張,P001\r\n" +
                "2,2026/04/01,消耗品費,3300,未払金,3300,架空の文具,P002\r\n"));
            return mock;
        }

        internal static JsonObject Error(int status, string path, string code, string msg, JsonArray? description = null)
        {
            var errors = new JsonObject { ["code"] = code, ["msg"] = msg };
            if (description != null) errors["description"] = description;
            return new JsonObject
            {
                ["status"] = "error",
                ["code"] = status.ToString(CultureInfo.InvariantCulture),
                ["url"] = path,
                ["errors"] = errors,
                ["version"] = "v1",
                ["accessTime"] = "2026-04-01 09:00:00 +0900",
            };
        }

        internal static JsonObject Success(string path, JsonObject properties)
        {
            var body = new JsonObject { ["status"] = "success", ["code"] = "200", ["url"] = path };
            foreach (var (key, value) in properties.ToList())
            {
                properties.Remove(key);
                body[key] = value;
            }
            body["version"] = "v1";
            body["accessTime"] = "2026-04-01 09:00:00 +0900";
            return body;
        }

        //2 回目の照会で取り込む
        internal void Import(MockSeisanImportProcess process)
        {
            var rows = MockApiHttp.ParseCsv(MockApiHttp.DecodeMs932(process.Content) ?? string.Empty).Skip(1).ToList();
            var master = Masters[process.MasterId];
            int success = 0, failure = 0;
            foreach (var row in rows)
            {
                var code = row.Length == 0 ? string.Empty : row[0].Trim();
                if (code.Length == 0)
                {
                    failure++;
                    continue;
                }
                if (!master.ContainsKey(code) || process.DuplicateKey == 1) master[code] = row;
                success++;
            }
            process.ProcessStatus = "complete";
            process.SuccessCount = success;
            process.FailureCount = failure;
        }
    }

    public static class MockRakuRakuSeisanEndpoints
    {
        /// <summary>
        /// 楽楽精算のモックの口を足す: {BasePath}/api/v1/csvimport (POST・multipart の json と uploadFile)・{BasePath}/api/v1/csvimportprocess/{processId} (GET)・
        /// {BasePath}/api/v1/fileGenerate/{fileGenerateId}/result (GET)。
        /// </summary>
        public static IEndpointRouteBuilder MapMockRakuRakuSeisan(this IEndpointRouteBuilder app, MockRakuRakuSeisan mock)
        {
            var basePath = MockRakuRakuSeisan.BasePath + "/api/v1";
            app.MapPost(basePath + "/csvimport", context => HandleAsync(context, mock, CsvImportStep(context, mock)));
            app.MapGet(basePath + "/csvimportprocess/{processId}", context => HandleAsync(context, mock, CsvImportProcessStep(context, mock)));
            app.MapGet(basePath + "/fileGenerate/{fileGenerateId}/result", context => HandleAsync(context, mock, FileGenerateStep(context, mock)));
            return app;
        }

        static MockApiPrepare CsvImportStep(HttpContext context, MockRakuRakuSeisan mock) => (path, body) => CsvImportAsync(context, mock, path, body);

        static MockApiPrepare CsvImportProcessStep(HttpContext context, MockRakuRakuSeisan mock)
            => (path, body) => Task.FromResult<MockApiStep>((Func<MockApiReply>)(() => CsvImportProcess(mock, path, (string)context.Request.RouteValues["processId"]!)));

        static MockApiPrepare FileGenerateStep(HttpContext context, MockRakuRakuSeisan mock)
            => (path, body) => Task.FromResult<MockApiStep>((Func<MockApiReply>)(() => FileGenerate(mock, path, (string)context.Request.RouteValues["fileGenerateId"]!)));

        static Task HandleAsync(HttpContext context, MockRakuRakuSeisan mock, MockApiPrepare prepare)
            => MockApiHttp.HandleAsync(context, mock, MockRakuRakuSeisan.TokenHeader,
                token => token == MockRakuRakuSeisan.ApiToken ? null : MockApiReply.Json(401, MockRakuRakuSeisan.Error(401, context.Request.Path, "1", "認証エラー: API トークンが正しくありません。")),
                (path, fault) => fault.Kind == MockApiFaultKind.Maintenance
                    //資料: メンテナンス中は HTTP 200 で、1 行目に「Status: 503 Maintenance mode」のある HTML
                    ? MockApiReply.Text(200, "Status: 503 Maintenance mode\r\n<!DOCTYPE html><html><body>ただいまメンテナンス中です</body></html>", "text/html; charset=utf-8")
                    : MockApiReply.Json(fault.Status, MockRakuRakuSeisan.Error(fault.Status, path, "999", "障害の注入 (モック)")),
                prepare);

        static async Task<MockApiStep> CsvImportAsync(HttpContext context, MockRakuRakuSeisan mock, string path, byte[] body)
        {
            MockApiReply Invalid(string detail, string msg = "入力エラーです。")
                => MockApiReply.Json(400, MockRakuRakuSeisan.Error(400, path, "100", msg, new JsonArray(new JsonObject { ["name"] = detail, ["msg"] = msg })));

            var parts = await MockApiHttp.ReadMultipartAsync(context.Request.ContentType, body);
            if (parts == null) return Invalid("Content-Type", "Content-Type が multipart/form-data ではありません。");
            var jsonPart = parts.FirstOrDefault(e => e.Name == "json");
            var filePart = parts.FirstOrDefault(e => e.Name == "uploadFile");
            if (jsonPart == null) return Invalid("json", "必須項目です。");
            if (filePart == null || string.IsNullOrEmpty(filePart.FileName)) return Invalid("uploadFile", "必須項目です。");
            JsonObject json;
            try
            {
                json = JsonNode.Parse(jsonPart.Content) as JsonObject ?? throw new JsonException();
            }
            catch (JsonException)
            {
                return Invalid("json", "JSON の形式が正しくありません。");
            }
            //モックの仮定 (コネクターと同じ): 値は数
            static int? Number(JsonObject json, string name) => json[name] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
            var masterId = Number(json, "masterId");
            if (masterId == null || !MockRakuRakuSeisan.MasterIds.Contains(masterId.Value)) return Invalid("masterId", "必須項目です。");
            var duplicateKey = json.ContainsKey("duplicateKey") ? Number(json, "duplicateKey") : (masterId == 18 ? 1 : 0);
            if (duplicateKey is not (0 or 1) || (masterId == 18 && duplicateKey != 1)) return Invalid("duplicateKey", "値が正しくありません。");
            if (mock.MaxFileBytes < filePart.Content.Length)
                return MockApiReply.Json(413, MockRakuRakuSeisan.Error(413, path, "5", "リクエスト容量を超えています。"));
            var text = MockApiHttp.DecodeMs932(filePart.Content);
            if (text == null) return Invalid("uploadFile", "ファイルの文字コードは MS932 を指定してください。");
            if (mock.MaxRows < MockApiHttp.ParseCsv(text).Count) return Invalid("uploadFile", "行数の上限を超えています。");

            return (Func<MockApiReply>)(() =>
            {
                var processId = mock.NextProcessId++.ToString("D6", CultureInfo.InvariantCulture);
                mock.ImportProcesses[processId] = new MockSeisanImportProcess
                {
                    ProcessId = processId,
                    MasterId = masterId.Value,
                    DuplicateKey = duplicateKey.Value,
                    FileName = filePart.FileName!,
                    Content = filePart.Content,
                };
                var query = new JsonObject();
                foreach (var (key, value) in json) query[key] = value?.ToString();
                return MockApiReply.Json(200, MockRakuRakuSeisan.Success(path, new JsonObject { ["processId"] = processId, ["query"] = query }));
            });
        }

        static MockApiReply CsvImportProcess(MockRakuRakuSeisan mock, string path, string processId)
        {
            if (!mock.ImportProcesses.TryGetValue(processId, out var process))
                return MockApiReply.Json(400, MockRakuRakuSeisan.Error(400, path, "200", "対象データが存在しません。"));
            process.Checks++;
            if (process.ProcessStatus == "wait" && 2 <= process.Checks) mock.Import(process);
            var items = new JsonObject();
            if (process.SuccessCount != null) items["successCount"] = process.SuccessCount.Value.ToString(CultureInfo.InvariantCulture);
            if (process.FailureCount != null) items["failureCount"] = process.FailureCount.Value.ToString(CultureInfo.InvariantCulture);
            return MockApiReply.Json(200, MockRakuRakuSeisan.Success(path, new JsonObject { ["processStatus"] = process.ProcessStatus, ["items"] = items }));
        }

        static MockApiReply FileGenerate(MockRakuRakuSeisan mock, string path, string fileGenerateId)
        {
            if (!mock.GeneratedFiles.TryGetValue(fileGenerateId, out var file))
                return MockApiReply.Json(400, MockRakuRakuSeisan.Error(400, path, "200", "対象データが存在しません。"));
            return new MockApiReply(200, file.Content, "application/octet-stream", file.FileName);
        }
    }
}
