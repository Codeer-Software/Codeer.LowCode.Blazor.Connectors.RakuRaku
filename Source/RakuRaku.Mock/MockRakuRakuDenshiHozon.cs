// =====================================================================================================
// 楽楽電子保存の Web API のモック (帳票登録・外部取込ファイル登録・ファイル登録ステータスチェック)。
// 実物の楽楽電子保存で確かめたものではない。公開の「Web API 連携設定マニュアル」(第 7 版) から作った想像の形で、
// マニュアルに書かれていない点 (処理の進み方・401 と 403 の本文・ファイルの部の Content-Type) は
// コネクター (DenshiHozonApi) が置いた仮定と同じ形にしてある。実物で違いが分かったら、コネクターとこのモックを一緒に直す。
// データはすべて架空のサンプル。
// =====================================================================================================
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RakuRaku.Mock
{
    /// <summary>楽楽電子保存に登録したファイル 1 つ。</summary>
    public sealed class MockDenshiHozonFile
    {
        public string FileId { get; init; } = string.Empty;
        /// <summary>reports (帳票登録) か pre-reports (外部取込ファイル登録)。</summary>
        public string Kind { get; init; } = string.Empty;
        public string FileName { get; init; } = string.Empty;
        public byte[] Content { get; init; } = Array.Empty<byte>();
        public JsonObject Json { get; init; } = new();
        /// <summary>processing・processed・timestamp_failed・metadata_failed・system_error。</summary>
        public string Status { get; set; } = "processing";
        /// <summary>処理が終わったときの状態 (既定は processed)。</summary>
        public string FinalStatus { get; set; } = "processed";
        /// <summary>状態の照会を受けた回数 (1 回目は processing・2 回目に終わる。メンテナンス中は processing のまま)。</summary>
        public int Checks { get; set; }
    }

    /// <summary>
    /// 楽楽電子保存 (1 テナント) のモック。登録したファイル・ラベル・帳票追加項目・障害の注入・要求の記録・同時に処理していた要求の数を持つ。
    /// </summary>
    public sealed class MockRakuRakuDenshiHozon : MockApiService
    {
        /// <summary>テナント識別子 (架空の 11 文字)。コネクターの Url は http://ホスト/mocktenant1/。</summary>
        public const string Tenant = "mocktenant1";

        public const string BasePath = "/" + Tenant;

        /// <summary>API トークン (架空)。</summary>
        public const string ApiToken = "mock-denshihozon-token-0000000000";

        public const string TokenHeader = "X-WB-apitoken";

        static readonly string[] Extensions = { "pdf", "png", "jpg", "jpeg", "tif", "tiff", "txt", "csv", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "eml", "msg", "xdw", "xbd", "xct" };
        static readonly Regex DatePattern = new("^[0-9]{4}-[0-9]{2}-[0-9]{2}$", RegexOptions.CultureInvariant);
        static readonly Regex AmountPattern = new(@"^-?[0-9]{1,13}(\.[0-9]{1,6})?$", RegexOptions.CultureInvariant);

        public Dictionary<string, MockDenshiHozonFile> Files { get; } = new(StringComparer.Ordinal);
        /// <summary>登録済みのラベル。</summary>
        public HashSet<string> Labels { get; } = new(StringComparer.Ordinal);
        /// <summary>登録済みの帳票追加項目名。</summary>
        public HashSet<string> CustomFieldNames { get; } = new(StringComparer.Ordinal);
        public int NextFileNumber { get; set; } = 1;
        /// <summary>要求の上限 (バイト)。</summary>
        public int MaxRequestBytes { get; set; } = 4_000_000;
        /// <summary>メンテナンス中 (登録は受け付けるが、処理は保留される = 状態は processing のまま)。</summary>
        public bool Maintenance { get; set; }
        /// <summary>400 の messages を文字で返す (既定は配列。資料の表は文字・例は配列)。</summary>
        public bool MessagesAsString { get; set; }
        /// <summary>今日 (受領日の上限)。</summary>
        public DateOnly Today { get; set; } = new(2026, 4, 1);

        /// <summary>照会の期限が切れたことにする (状態の照会は expired_or_not_found)。</summary>
        public void Expire(string fileId)
        {
            lock (Sync) Files.Remove(fileId);
        }

        public void Reset()
        {
            var initial = CreateDefault();
            ResetCommon();
            lock (Sync)
            {
                Files.Clear();
                Labels.Clear();
                Labels.UnionWith(initial.Labels);
                CustomFieldNames.Clear();
                CustomFieldNames.UnionWith(initial.CustomFieldNames);
                NextFileNumber = initial.NextFileNumber;
                MaxRequestBytes = initial.MaxRequestBytes;
                Maintenance = false;
                MessagesAsString = false;
                Today = initial.Today;
            }
        }

        /// <summary>既定の架空のサンプル (ラベル「未分類」「経理」・帳票追加項目「部門コード」「支払期日」)。</summary>
        public static MockRakuRakuDenshiHozon CreateDefault()
        {
            var mock = new MockRakuRakuDenshiHozon();
            mock.Labels.UnionWith(new[] { "未分類", "経理" });
            mock.CustomFieldNames.UnionWith(new[] { "部門コード", "支払期日" });
            return mock;
        }

        internal MockApiReply Messages(int status, List<string> messages)
            => MockApiReply.Json(status, new JsonObject
            {
                ["messages"] = MessagesAsString ? JsonValue.Create(string.Join(", ", messages)) : new JsonArray(messages.Select(e => (JsonNode)JsonValue.Create(e)!).ToArray()),
            });

        //登録の項目の確かめ (資料の表から)。誤りの文言を返す
        internal List<string> Validate(JsonObject json, bool isReport, string fileName)
        {
            var errors = new List<string>();
            string? Text(string name) => json[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : json[name] == null ? null : "\u0000";
            DateOnly? Date(string name, string label)
            {
                var text = Text(name);
                if (text == null) return null;
                if (!DatePattern.IsMatch(text) || !DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    errors.Add(label + " is invalid date (YYYY-MM-DD)");
                    return null;
                }
                return date;
            }

            var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
            if (200 < fileName.Length) errors.Add("file name must be less than or equal to 200 characters");
            if (!Extensions.Contains(ext)) errors.Add("file type is not allowed");
            var received = Date("received_date", "received date");
            if (isReport && Text("received_date") == null) errors.Add("received date is required");
            if (received is { } r && (r < new DateOnly(2020, 1, 1) || Today < r)) errors.Add("received date is out of range");
            var counterparty = Text("counterparty_name");
            if (isReport && string.IsNullOrEmpty(counterparty)) errors.Add("counterparty name is required");
            if (40 < (counterparty?.Length ?? 0)) errors.Add("counterparty name must be less than or equal to 40 characters");
            var transaction = Date("transaction_date", "transaction date");
            if (transaction is { } d && (d < new DateOnly(2020, 1, 1) || new DateOnly(2099, 12, 31) < d)) errors.Add("transaction date is out of range");
            if (Text("amount") is { } amount && !AmountPattern.IsMatch(amount)) errors.Add("amount must be a number (optional minus sign, max 13 integer, 6 decimal)");
            if (Text("transaction_doc_category") is not ("none" or "Received" or "issued")) errors.Add("transaction doc category is invalid");
            if (Text("save_category") is not ("none" or "electronic" or "scanned")) errors.Add("save category is invalid");
            if (Text("label") is { } label && !Labels.Contains(label)) errors.Add("label does not exist");
            if (json["custom_fields"] is JsonArray fields)
            {
                if (10 < fields.Count) errors.Add("custom fields must be less than or equal to 10 items");
                foreach (var field in fields)
                {
                    if (field?["name"]?.GetValue<string>() is not { } name || !CustomFieldNames.Contains(name)) errors.Add("custom field does not exist");
                }
            }
            return errors;
        }
    }

    public static class MockRakuRakuDenshiHozonEndpoints
    {
        /// <summary>
        /// 楽楽電子保存のモックの口を足す: {BasePath}/v1/files/reports・{BasePath}/v1/files/pre-reports (POST・multipart の file と json)・
        /// {BasePath}/v1/files/{file_id}/status (GET)。
        /// </summary>
        public static IEndpointRouteBuilder MapMockRakuRakuDenshiHozon(this IEndpointRouteBuilder app, MockRakuRakuDenshiHozon mock)
        {
            var basePath = MockRakuRakuDenshiHozon.BasePath + "/v1/files";
            app.MapPost(basePath + "/reports", context => HandleAsync(context, mock, RegisterStep(context, mock, true)));
            app.MapPost(basePath + "/pre-reports", context => HandleAsync(context, mock, RegisterStep(context, mock, false)));
            app.MapGet(basePath + "/{fileId}/status", context => HandleAsync(context, mock, StatusStep(context, mock)));
            return app;
        }

        static MockApiPrepare RegisterStep(HttpContext context, MockRakuRakuDenshiHozon mock, bool isReport) => (path, body) => RegisterAsync(context, mock, body, isReport);

        static MockApiPrepare StatusStep(HttpContext context, MockRakuRakuDenshiHozon mock)
            => (path, body) => Task.FromResult<MockApiStep>((Func<MockApiReply>)(() => Status(mock, (string)context.Request.RouteValues["fileId"]!)));

        static Task HandleAsync(HttpContext context, MockRakuRakuDenshiHozon mock, MockApiPrepare prepare)
            => MockApiHttp.HandleAsync(context, mock, MockRakuRakuDenshiHozon.TokenHeader,
                //資料: 401 はヘッダーが無い・空、403 は API トークンが無効
                token => string.IsNullOrEmpty(token) ? mock.Messages(401, new List<string> { "unauthorized" }) :
                    token != MockRakuRakuDenshiHozon.ApiToken ? mock.Messages(403, new List<string> { "forbidden" }) : null,
                (path, fault) => mock.Messages(fault.Status, new List<string> { "mock fault" }),
                prepare);

        static async Task<MockApiStep> RegisterAsync(HttpContext context, MockRakuRakuDenshiHozon mock, byte[] body, bool isReport)
        {
            if (mock.MaxRequestBytes < body.Length) return mock.Messages(413, new List<string> { "request entity too large" });
            var parts = await MockApiHttp.ReadMultipartAsync(context.Request.ContentType, body);
            if (parts == null) return mock.Messages(400, new List<string> { "content type must be multipart/form-data" });
            var filePart = parts.FirstOrDefault(e => e.Name == "file");
            var jsonPart = parts.FirstOrDefault(e => e.Name == "json");
            if (filePart == null || string.IsNullOrEmpty(filePart.FileName)) return mock.Messages(400, new List<string> { "file is required" });
            if (jsonPart == null) return mock.Messages(400, new List<string> { "json is required" });
            JsonObject json;
            try
            {
                json = JsonNode.Parse(jsonPart.Content) as JsonObject ?? throw new JsonException();
            }
            catch (JsonException)
            {
                return mock.Messages(400, new List<string> { "json is invalid" });
            }
            List<string> errors;
            lock (mock.Sync) errors = mock.Validate(json, isReport, filePart.FileName!);
            if (errors.Count != 0) return mock.Messages(400, errors);

            return (Func<MockApiReply>)(() =>
            {
                var number = mock.NextFileNumber++;
                var fileId = "00000000-0000-4000-8000-" + number.ToString("D12", CultureInfo.InvariantCulture);
                mock.Files[fileId] = new MockDenshiHozonFile
                {
                    FileId = fileId,
                    Kind = isReport ? "reports" : "pre-reports",
                    FileName = filePart.FileName!,
                    Content = filePart.Content,
                    Json = json,
                };
                return MockApiReply.Json(200, new JsonObject { ["file_id"] = fileId });
            });
        }

        static MockApiReply Status(MockRakuRakuDenshiHozon mock, string fileId)
        {
            if (!mock.Files.TryGetValue(fileId, out var file)) return MockApiReply.Json(400, new JsonObject { ["status"] = "expired_or_not_found" });
            file.Checks++;
            if (file.Status == "processing" && !mock.Maintenance && 2 <= file.Checks) file.Status = file.FinalStatus;
            return MockApiReply.Json(200, new JsonObject { ["status"] = file.Status });
        }
    }
}
