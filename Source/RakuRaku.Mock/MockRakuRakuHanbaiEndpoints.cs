// 楽楽販売の API 連携のモックの HTTP の口。実物の楽楽販売で確かめたものではない (MockRakuRakuHanbai.cs の先頭を参照)。
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RakuRaku.Mock
{
    public static class MockRakuRakuHanbaiEndpoints
    {
        /// <summary>状態の確認・リセットの口 (楽楽販売には無い。モックの操作用)。</summary>
        public const string ControlPath = "/mock-control";

        /// <summary>
        /// モックの口を足す。API は {BasePath}/api/csvexport/version/v1 と {BasePath}/apirecord/{view|regist|update|delete}/version/v1 (POST・JSON)、
        /// CSV の取込の {BasePath}/api/{fileupload|csvdataimport}/version/v1 (POST・multipart) と {BasePath}/api/{csvimport|checkcsvimportprocess}/version/v1 (POST・JSON)。
        /// </summary>
        public static IEndpointRouteBuilder MapMockRakuRakuHanbai(this IEndpointRouteBuilder app, MockRakuRakuHanbai mock)
        {
            var basePath = MockRakuRakuHanbai.BasePath;
            app.MapPost(basePath + "/api/csvexport/version/v1", context => HandleAsync(context, mock, CsvExport));
            app.MapPost(basePath + "/apirecord/view/version/v1", context => HandleAsync(context, mock, View));
            app.MapPost(basePath + "/apirecord/regist/version/v1", context => HandleAsync(context, mock, Regist));
            app.MapPost(basePath + "/apirecord/update/version/v1", context => HandleAsync(context, mock, Update));
            app.MapPost(basePath + "/apirecord/delete/version/v1", context => HandleAsync(context, mock, Delete));
            app.MapPost(basePath + "/api/fileupload/version/v1", context => HandleMultipartAsync(context, mock, FileUpload));
            app.MapPost(basePath + "/api/csvimport/version/v1", context => HandleAsync(context, mock, CsvImport));
            app.MapPost(basePath + "/api/csvdataimport/version/v1", context => HandleMultipartAsync(context, mock, CsvDataImport));
            app.MapPost(basePath + "/api/checkcsvimportprocess/version/v1", context => HandleAsync(context, mock, CheckCsvImport));

            app.MapGet(ControlPath + "/requests", () =>
            {
                lock (mock.Sync) return Results.Json(mock.Requests.ToList());
            });
            app.MapPost(ControlPath + "/reset", () =>
            {
                mock.Reset();
                return Results.Ok();
            });
            return app;
        }

        /// <summary>処理の結果 (状態と本文。CSV なら ContentType が text/csv)。</summary>
        sealed record Reply(int Status, string Body, string ContentType = "application/json; charset=utf-8");

        static Reply Json(int status, JsonObject body) => new(status, body.ToJsonString());

        /// <summary>multipart の本文 (部分の名前 → 中身。ファイルの部分は FileName と ContentType も)。</summary>
        sealed record Part(string Name, string? FileName, string? ContentType, byte[] Content);

        static async Task HandleMultipartAsync(HttpContext context, MockRakuRakuHanbai mock, Func<MockRakuRakuHanbai, string, List<Part>, Reply> handler)
        {
            context.Request.EnableBuffering();
            await HandleCoreAsync(context, mock, async (path, text) =>
            {
                //マニュアル: ファイルを送る API は application/json で送らない (multipart/form-data)
                if (!context.Request.HasFormContentType || context.Request.ContentType?.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) != true)
                    return (object)Json(400, MockRakuRakuHanbai.Error(400, path, "13", "Content-Type が multipart/form-data ではありません。"));
                context.Request.Body.Position = 0;
                var form = await context.Request.ReadFormAsync();
                var parts = new List<Part>();
                foreach (var (key, value) in form)
                {
                    foreach (var item in value) parts.Add(new Part(key, null, "text/plain", Encoding.UTF8.GetBytes(item ?? string.Empty)));
                }
                foreach (var file in form.Files)
                {
                    using var stream = new MemoryStream();
                    await file.CopyToAsync(stream);
                    parts.Add(new Part(file.Name, file.FileName, file.ContentType, stream.ToArray()));
                }
                return (Func<Reply>)(() => handler(mock, path, parts));
            });
        }

        static Task HandleAsync(HttpContext context, MockRakuRakuHanbai mock, Func<MockRakuRakuHanbai, string, JsonObject, Reply> handler)
            => HandleCoreAsync(context, mock, (path, text) =>
            {
                if (context.Request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) != true)
                    return Task.FromResult<object>(Json(400, MockRakuRakuHanbai.Error(400, path, "11", "Content-Type が application/json ではありません。")));
                JsonObject body;
                try
                {
                    body = JsonNode.Parse(text) as JsonObject ?? throw new JsonException();
                }
                catch (JsonException)
                {
                    return Task.FromResult<object>(Json(400, MockRakuRakuHanbai.Error(400, path, "12", "リクエストの本文が JSON ではありません。")));
                }
                return Task.FromResult<object>((Func<Reply>)(() => handler(mock, path, body)));
            });

        //受け取る (記録・障害の注入・トークン) → prepare (本文を読む。Reply なら返す・Func<Reply> なら処理する)
        static async Task HandleCoreAsync(HttpContext context, MockRakuRakuHanbai mock, Func<string, string, Task<object>> prepare)
        {
            var path = context.Request.Path.Value ?? string.Empty;
            string text;
            using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true))
            {
                text = await reader.ReadToEndAsync();
            }
            var token = context.Request.Headers["X-HD-apitoken"].FirstOrDefault();
            lock (mock.Sync) mock.Requests.Add(new MockRequest(path, token, text, context.Request.ContentType));

            var fault = mock.TakeFault(path);
            switch (fault?.Kind)
            {
                case MockFaultKind.Abort:
                    context.Abort();
                    return;
                case MockFaultKind.Html:
                    await WriteAsync(context, new Reply(200, "<!DOCTYPE html><html><body>ただいまメンテナンス中です</body></html>", "text/html; charset=utf-8"));
                    return;
                case MockFaultKind.Status:
                    if (fault.RetryAfterSeconds is { } retryAfter) context.Response.Headers["Retry-After"] = retryAfter.ToString(CultureInfo.InvariantCulture);
                    await WriteAsync(context, Json(fault.Status, MockRakuRakuHanbai.Error(fault.Status, path, "900", "障害の注入 (モック)")));
                    return;
                case MockFaultKind.ErrorEnvelope:
                    await WriteAsync(context, Json(200, MockRakuRakuHanbai.Error(fault.Status, path, "901", "障害の注入 (モック)")));
                    return;
            }

            if (token != MockRakuRakuHanbai.ApiToken)
            {
                await WriteAsync(context, Json(401, MockRakuRakuHanbai.Error(401, path, "10", "認証エラー: API トークンが正しくありません。")));
                return;
            }
            var prepared = await prepare(path, text);
            if (prepared is Reply rejected)
            {
                await WriteAsync(context, rejected);
                return;
            }
            Reply reply;
            lock (mock.Sync) reply = ((Func<Reply>)prepared)();
            if (fault?.Kind == MockFaultKind.AbortAfterProcessing)
            {
                context.Abort();
                return;
            }
            await WriteAsync(context, reply);
        }

        static async Task WriteAsync(HttpContext context, Reply reply)
        {
            context.Response.StatusCode = reply.Status;
            context.Response.ContentType = reply.ContentType;
            await context.Response.WriteAsync(reply.Body, Encoding.UTF8);
        }

        static Reply? FindDatabase(MockRakuRakuHanbai mock, string path, JsonObject body, out MockDatabase db)
        {
            db = null!;
            var schemaId = MockRakuRakuHanbai.GetText(body, "dbSchemaId");
            if (string.IsNullOrEmpty(schemaId)) return Json(400, MockRakuRakuHanbai.Error(400, path, "20", "dbSchemaId は必須です。"));
            if (!mock.Databases.TryGetValue(schemaId, out db!)) return Json(400, MockRakuRakuHanbai.Error(400, path, "21", "指定した DB が存在しません。"));
            return null;
        }

        // ---------------------------------------------------------------- CSV エクスポート

        static Reply CsvExport(MockRakuRakuHanbai mock, string path, JsonObject body)
        {
            if (FindDatabase(mock, path, body, out var db) is { } error) return error;
            var listId = MockRakuRakuHanbai.GetText(body, "listId");
            if (listId == null || !db.Lists.TryGetValue(listId, out var columns))
                return Json(400, MockRakuRakuHanbai.Error(400, path, "30", "指定したレコード一覧画面設定が存在しません。"));
            IEnumerable<MockRecord> records = db.Records;
            var searchId = MockRakuRakuHanbai.GetText(body, "searchId");
            if (searchId != null)
            {
                if (!db.Searches.TryGetValue(searchId, out var search)) return Json(400, MockRakuRakuHanbai.Error(400, path, "31", "指定した絞込み設定が存在しません。"));
                records = records.Where(search);
            }
            var limit = 10;
            if (MockRakuRakuHanbai.GetText(body, "limit") is { } limitText && (!int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1 || 200 < limit))
                return Json(400, MockRakuRakuHanbai.Error(400, path, "32", "limit は 1 から 200 の数で指定してください。"));
            //offset は 0 から数える読み飛ばす件数 (コネクターの仮定と同じ)
            var offset = 0;
            if (MockRakuRakuHanbai.GetText(body, "offset") is { } offsetText && (!int.TryParse(offsetText, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0))
                return Json(400, MockRakuRakuHanbai.Error(400, path, "33", "offset は 0 以上の数で指定してください。"));

            var extra = mock.ExtraHeaders.GetValueOrDefault(db.SchemaId) ?? new();
            var sb = new StringBuilder();
            MockRakuRakuHanbai.AppendCsvLine(sb, columns.Select(e => MockRakuRakuHanbai.Header(db, e)).Concat(extra));
            var duplicate = mock.DuplicateRowsDatabases.Contains(db.SchemaId);
            //明細の列のある一覧画面設定: 明細の行の数だけ親の列を繰り返して並べる (明細が無ければ明細の列が空の 1 行)。limit・offset は親のレコードで数える
            var hasDetail = columns.Any(e => MockRakuRakuHanbai.IsDetailColumn(db, e));
            foreach (var record in records.OrderBy(e => e.Id).Skip(offset).Take(limit))
            {
                var rows = hasDetail && record.Details.Count != 0 ? record.Details.Cast<MockDetailRow?>().ToList() : new List<MockDetailRow?> { null };
                foreach (var row in rows)
                {
                    var line = columns.Select(e => !MockRakuRakuHanbai.IsDetailColumn(db, e) ? MockRakuRakuHanbai.Display(db, record, e)
                            : row == null ? string.Empty : MockRakuRakuHanbai.DisplayDetail(db, record, row, e))
                        .Concat(extra.Select(_ => string.Empty)).ToList();
                    MockRakuRakuHanbai.AppendCsvLine(sb, line);
                    if (duplicate) MockRakuRakuHanbai.AppendCsvLine(sb, line);
                }
            }
            return new Reply(200, sb.ToString(), "text/csv; charset=utf-8");
        }

        // ---------------------------------------------------------------- レコード参照・登録・更新・削除

        static Reply? FindRecord(MockDatabase db, string path, JsonObject body, out MockRecord record)
        {
            record = null!;
            var idText = MockRakuRakuHanbai.GetText(body, "id");
            if (idText == null || !long.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return Json(400, MockRakuRakuHanbai.Error(400, path, "40", "id を指定してください。"));
            record = db.Records.FirstOrDefault(e => e.Id == id)!;
            return record == null ? Json(404, MockRakuRakuHanbai.Error(404, path, "41", "指定したデータが存在しません。")) : null;
        }

        static Reply View(MockRakuRakuHanbai mock, string path, JsonObject body)
        {
            if (FindDatabase(mock, path, body, out var db) is { } error) return error;
            if (FindRecord(db, path, body, out var record) is { } notFound) return notFound;
            var items = new JsonObject { ["id"] = record.Id.ToString(CultureInfo.InvariantCulture) };
            foreach (var item in db.Items) items[item.Id] = MockRakuRakuHanbai.Display(db, record, item.Id);
            items["registDate"] = MockRakuRakuHanbai.Display(db, record, "registDate");
            items["updateDate"] = MockRakuRakuHanbai.Display(db, record, "updateDate");
            if (db.DetailItems.Count != 0)
            {
                var details = new JsonArray();
                foreach (var row in record.Details)
                {
                    var detail = new JsonObject
                    {
                        ["detailKey"] = db.DetailKey(record, row),
                        ["line"] = row.Line.ToString(CultureInfo.InvariantCulture),
                    };
                    foreach (var item in db.DetailItems) detail[item.Id] = MockRakuRakuHanbai.DisplayDetail(db, record, row, item.Id);
                    details.Add(detail);
                }
                items["details"] = details;
            }
            return Json(200, MockRakuRakuHanbai.Success(path, new JsonObject { ["items"] = items }));
        }

        //values を正規化する。入力エラーがあれば 400 の応答
        static Reply? ReadValues(MockDatabase db, string path, JsonObject body, bool isRegist, out Dictionary<string, string> values)
        {
            values = new(StringComparer.Ordinal);
            if (!body.TryGetPropertyValue("values", out var node) || node is not JsonObject json)
                return Json(400, MockRakuRakuHanbai.Error(400, path, "50", "values を指定してください。"));
            var errors = new List<(string, string)>();
            foreach (var (itemId, valueNode) in json)
            {
                //明細は ReadDetails
                if (itemId == "details" && db.DetailItems.Count != 0) continue;
                var item = db.FindItem(itemId);
                if (item == null)
                {
                    errors.Add((itemId, "存在しない項目です。"));
                    continue;
                }
                if (item.Type == MockItemType.Calc)
                {
                    errors.Add((itemId, "この項目には値を登録できません。"));
                    continue;
                }
                if (valueNode is not JsonValue value || value.GetValueKind() != JsonValueKind.String)
                {
                    errors.Add((itemId, "値は文字で指定してください。"));
                    continue;
                }
                var normalized = MockRakuRakuHanbai.Normalize(item, value.GetValue<string>());
                if (normalized == null) errors.Add((itemId, "値の書式が正しくありません。"));
                else values[itemId] = normalized;
            }
            foreach (var item in db.Items.Where(e => e.Required))
            {
                var given = values.TryGetValue(item.Id, out var v);
                if ((isRegist && (!given || v!.Length == 0)) || (!isRegist && given && v!.Length == 0)) errors.Add((item.Id, "必須項目です。"));
            }
            return errors.Count == 0 ? null : Json(400, MockRakuRakuHanbai.Error(400, path, "100", "入力エラーがあります。", errors));
        }

        //values.details を正規化する (行ごとに項目 ID → 値)。入力エラーがあれば 400 の応答。details が無ければ null の行
        static Reply? ReadDetails(MockDatabase db, string path, JsonObject body, out List<Dictionary<string, string>>? rows)
        {
            rows = null;
            if (body["values"] is not JsonObject json || !json.TryGetPropertyValue("details", out var node) || db.DetailItems.Count == 0) return null;
            if (node is not JsonArray array) return Json(400, MockRakuRakuHanbai.Error(400, path, "60", "details は配列で指定してください。"));
            rows = new();
            var errors = new List<(string, string)>();
            foreach (var element in array)
            {
                if (element is not JsonObject row)
                {
                    errors.Add(("details", "明細の行はオブジェクトで指定してください。"));
                    continue;
                }
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (itemId, valueNode) in row)
                {
                    if (itemId == "detailKey")
                    {
                        if (valueNode is JsonValue key && key.GetValueKind() == JsonValueKind.String) values[itemId] = key.GetValue<string>();
                        else errors.Add((itemId, "値は文字で指定してください。"));
                        continue;
                    }
                    var item = db.FindDetailItem(itemId);
                    if (item == null || item.Type == MockItemType.Calc)
                    {
                        errors.Add((itemId, item == null ? "存在しない明細の項目です。" : "この項目には値を登録できません。"));
                        continue;
                    }
                    if (valueNode is not JsonValue value || value.GetValueKind() != JsonValueKind.String)
                    {
                        errors.Add((itemId, "値は文字で指定してください。"));
                        continue;
                    }
                    var normalized = MockRakuRakuHanbai.Normalize(item, value.GetValue<string>());
                    if (normalized == null) errors.Add((itemId, "値の書式が正しくありません。"));
                    else values[itemId] = normalized;
                }
                rows.Add(values);
            }
            return errors.Count == 0 ? null : Json(400, MockRakuRakuHanbai.Error(400, path, "100", "入力エラーがあります。", errors));
        }

        //明細の行を足す・書き換えた後の確かめ (必須・重複不可・行数)
        static Reply? CheckDetails(MockDatabase db, string path, List<MockDetailRow> rows)
        {
            var errors = new List<(string, string)>();
            foreach (var item in db.DetailItems.Where(e => e.Required))
            {
                if (rows.Any(e => e.Get(item.Id) == null)) errors.Add((item.Id, "必須項目です。"));
            }
            if (db.DetailUniqueItemId is { } unique && rows.Select(e => e.Get(unique)).Where(e => e != null).GroupBy(e => e).Any(e => 1 < e.Count()))
                errors.Add((unique, "重複しています。"));
            if (db.MaxDetailRows < rows.Count) return Json(400, MockRakuRakuHanbai.Error(400, path, "66", "明細の行数が上限を超えています。"));
            return errors.Count == 0 ? null : Json(400, MockRakuRakuHanbai.Error(400, path, "100", "入力エラーがあります。", errors));
        }

        static MockDetailRow NewDetailRow(MockRecord record, Dictionary<string, string> values)
        {
            var row = new MockDetailRow { Line = record.NextLine++ };
            foreach (var (key, value) in values.Where(e => e.Key != "detailKey")) row.Values[key] = value;
            return row;
        }

        static Reply Regist(MockRakuRakuHanbai mock, string path, JsonObject body)
        {
            if (FindDatabase(mock, path, body, out var db) is { } error) return error;
            if (ReadValues(db, path, body, true, out var values) is { } invalid) return invalid;
            if (ReadDetails(db, path, body, out var detailRows) is { } invalidDetails) return invalidDetails;
            var probe = new MockRecord();
            var newRows = (detailRows ?? new()).Select(e => NewDetailRow(probe, e)).ToList();
            if (CheckDetails(db, path, newRows) is { } invalidRows) return invalidRows;
            var record = mock.NewRecord(db);
            foreach (var (key, value) in values) record.Values[key] = value;
            foreach (var row in (detailRows ?? new())) record.Details.Add(NewDetailRow(record, row));
            var id = record.Id.ToString(CultureInfo.InvariantCulture);
            return Json(200, MockRakuRakuHanbai.Success(path, new JsonObject { ["id"] = id, ["keyId"] = id }));
        }

        static Reply Update(MockRakuRakuHanbai mock, string path, JsonObject body)
        {
            if (FindDatabase(mock, path, body, out var db) is { } error) return error;
            if (FindRecord(db, path, body, out var record) is { } notFound) return notFound;
            if (ReadValues(db, path, body, false, out var values) is { } invalid) return invalid;
            if (ReadDetails(db, path, body, out var detailRows) is { } invalidDetails) return invalidDetails;
            //明細: updateDetailKeyId (detailKey か明細の重複不可項目) で今の行を指す。合わない行は末尾に足す。送らなかった今の行は残す
            //(マニュアルに書かれていない。コネクターは今の行を全部送るので、残しても消しても同じ結果になる)
            var details = record.Details.Select(e => Copy(e)).ToList();
            var nextLine = record.NextLine;
            if (detailRows != null)
            {
                var keyItemId = MockRakuRakuHanbai.GetText(body, "updateDetailKeyId");
                if (keyItemId != null && keyItemId != "detailKey" && keyItemId != db.DetailUniqueItemId)
                    return Json(400, MockRakuRakuHanbai.Error(400, path, "62", "updateDetailKeyId には detailKey か明細の重複不可項目を指定してください。"));
                foreach (var values2 in detailRows)
                {
                    MockDetailRow? found = null;
                    //明細キーの無い行は新しい行。重複不可項目で指すときは値が要る
                    if (keyItemId != null && values2.TryGetValue(keyItemId, out var keyValue) && keyValue.Length != 0)
                        found = details.FirstOrDefault(e => (keyItemId == "detailKey" ? db.DetailKey(record, e) : e.Get(keyItemId)) == keyValue);
                    else if (keyItemId != null && keyItemId != "detailKey")
                        return Json(400, MockRakuRakuHanbai.Error(400, path, "65", "updateDetailKeyId の項目の値を指定してください。"));
                    if (found == null)
                    {
                        var row = new MockDetailRow { Line = nextLine++ };
                        foreach (var (key, value) in values2.Where(e => e.Key != "detailKey")) row.Values[key] = value;
                        details.Add(row);
                        continue;
                    }
                    foreach (var (key, value) in values2.Where(e => e.Key != "detailKey")) found.Values[key] = value;
                }
                if (CheckDetails(db, path, details) is { } invalidRows) return invalidRows;
            }
            foreach (var (key, value) in values) record.Values[key] = value;
            record.Details.Clear();
            record.Details.AddRange(details);
            record.NextLine = nextLine;
            record.UpdateDate = mock.Now;
            mock.Now = mock.Now.AddSeconds(1);
            var id = record.Id.ToString(CultureInfo.InvariantCulture);
            return Json(200, MockRakuRakuHanbai.Success(path, new JsonObject { ["id"] = id, ["keyId"] = id }));
        }

        static MockDetailRow Copy(MockDetailRow row)
        {
            var copy = new MockDetailRow { Line = row.Line };
            foreach (var (key, value) in row.Values) copy.Values[key] = value;
            return copy;
        }

        static Reply Delete(MockRakuRakuHanbai mock, string path, JsonObject body)
        {
            if (FindDatabase(mock, path, body, out var db) is { } error) return error;
            if (FindRecord(db, path, body, out var record) is { } notFound) return notFound;
            db.Records.Remove(record);
            return Json(200, MockRakuRakuHanbai.Success(path, new JsonObject { ["id"] = record.Id.ToString(CultureInfo.InvariantCulture) }));
        }

        // ---------------------------------------------------------------- CSV の取込

        static Part? FilePart(List<Part> parts) => parts.FirstOrDefault(e => e.Name == "uploadFile" && e.FileName != null);

        static Reply? CheckFile(MockRakuRakuHanbai mock, string path, Part? file, bool csvOnly)
        {
            if (file == null) return Json(400, MockRakuRakuHanbai.Error(400, path, "70", "uploadFile を指定してください。"));
            if (mock.MaxFileBytes < file.Content.Length) return Json(413, MockRakuRakuHanbai.Error(413, path, "413", "ファイルの大きさが上限を超えています。"));
            if (csvOnly && file.FileName?.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) != true)
                return Json(400, MockRakuRakuHanbai.Error(400, path, "71", "CSV ファイルを指定してください。"));
            return null;
        }

        static Reply FileUpload(MockRakuRakuHanbai mock, string path, List<Part> parts)
        {
            var file = FilePart(parts);
            if (CheckFile(mock, path, file, false) is { } invalid) return invalid;
            var fileId = (mock.NextFileId++).ToString(CultureInfo.InvariantCulture);
            mock.UploadedFiles[fileId] = file!.Content;
            //ファイル ID は数 (マニュアルの例と同じ)
            return Json(200, MockRakuRakuHanbai.Success(path, new JsonObject { ["fileId"] = long.Parse(fileId, CultureInfo.InvariantCulture) }));
        }

        static Reply? FindImportSetting(MockRakuRakuHanbai mock, string path, JsonObject body, out MockDatabase db)
        {
            if (FindDatabase(mock, path, body, out db) is { } error) return error;
            var importId = MockRakuRakuHanbai.GetText(body, "importId");
            if (importId == null || !mock.ImportSettings.TryGetValue(importId, out var setting) || setting.SchemaId != db.SchemaId)
                return Json(400, MockRakuRakuHanbai.Error(400, path, "72", "指定した CSV 取込設定が存在しません。"));
            return null;
        }

        static Reply Reserve(MockRakuRakuHanbai mock, string path, MockDatabase db, string importId, byte[] content)
        {
            var processId = (mock.NextProcessId++).ToString(CultureInfo.InvariantCulture);
            mock.ImportProcesses[processId] = new MockImportProcess { ProcessId = processId, SchemaId = db.SchemaId, ImportId = importId, Content = content };
            //処理 ID は文字 (マニュアルの例 "processId": "100685" と同じ)
            return Json(200, MockRakuRakuHanbai.Success(path, new JsonObject { ["processId"] = processId }));
        }

        static Reply CsvImport(MockRakuRakuHanbai mock, string path, JsonObject body)
        {
            if (FindImportSetting(mock, path, body, out var db) is { } error) return error;
            var fileId = MockRakuRakuHanbai.GetText(body, "fileId");
            if (fileId == null || !mock.UploadedFiles.TryGetValue(fileId, out var content))
                return Json(400, MockRakuRakuHanbai.Error(400, path, "73", "指定したファイルが存在しません。"));
            return Reserve(mock, path, db, MockRakuRakuHanbai.GetText(body, "importId")!, content);
        }

        static Reply CsvDataImport(MockRakuRakuHanbai mock, string path, List<Part> parts)
        {
            var jsonPart = parts.FirstOrDefault(e => e.Name == "json");
            JsonObject? body = null;
            try
            {
                if (jsonPart != null) body = JsonNode.Parse(Encoding.UTF8.GetString(jsonPart.Content)) as JsonObject;
            }
            catch (JsonException)
            {
            }
            if (body == null) return Json(400, MockRakuRakuHanbai.Error(400, path, "74", "json を指定してください。"));
            if (FindImportSetting(mock, path, body, out var db) is { } error) return error;
            var file = FilePart(parts);
            if (CheckFile(mock, path, file, true) is { } invalid) return invalid;
            return Reserve(mock, path, db, MockRakuRakuHanbai.GetText(body, "importId")!, file!.Content);
        }

        //1 回目の確認は取込待ち、2 回目に取り込んで完了 (強制終了したものはそのまま)
        static Reply CheckCsvImport(MockRakuRakuHanbai mock, string path, JsonObject body)
        {
            var processId = MockRakuRakuHanbai.GetText(body, "processId");
            if (processId == null || !mock.ImportProcesses.TryGetValue(processId, out var process))
                return Json(404, MockRakuRakuHanbai.Error(404, path, "75", "指定した処理が存在しません。"));
            process.Checks++;
            if (process.NowCondition == 0 && 2 <= process.Checks) Import(mock, process);
            var status = process.NowCondition switch { 0 => "wait", 1 => "active", _ => "complete" };
            return Json(200, MockRakuRakuHanbai.Success(path, new JsonObject
            {
                ["processId"] = process.ProcessId,
                ["processStatus"] = status,
                ["items"] = new JsonObject
                {
                    ["nowCondition"] = process.NowCondition.ToString(CultureInfo.InvariantCulture),
                    ["progress"] = process.Progress.ToString(CultureInfo.InvariantCulture),
                    ["succeedCount"] = process.SucceedCount.ToString(CultureInfo.InvariantCulture),
                    ["failureCount"] = process.FailureCount.ToString(CultureInfo.InvariantCulture),
                },
            }));
        }

        //CSV (UTF-8。1 行目は見出し) の行を取込設定の列の項目に入れて登録する。読めない行・必須の空いた行は失敗に数える
        static void Import(MockRakuRakuHanbai mock, MockImportProcess process)
        {
            var db = mock.Databases[process.SchemaId];
            var setting = mock.ImportSettings[process.ImportId];
            var lines = ParseCsv(Encoding.UTF8.GetString(process.Content).TrimStart('\uFEFF'));
            foreach (var line in lines.Skip(1))
            {
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                var ok = line.Length == setting.Columns.Count;
                for (var i = 0; ok && i < line.Length; i++)
                {
                    var normalized = MockRakuRakuHanbai.Normalize(db.FindItem(setting.Columns[i])!, line[i]);
                    if (normalized == null) ok = false;
                    else if (normalized.Length != 0) values[setting.Columns[i]] = normalized;
                }
                if (ok && db.Items.Where(e => e.Required).Any(e => !values.ContainsKey(e.Id))) ok = false;
                if (!ok)
                {
                    process.FailureCount++;
                    continue;
                }
                var record = mock.NewRecord(db);
                foreach (var (key, value) in values) record.Values[key] = value;
                process.SucceedCount++;
            }
            process.NowCondition = 2;
            process.Progress = 100;
        }

        static List<string[]> ParseCsv(string text)
        {
            var rows = new List<string[]>();
            var row = new List<string>();
            var field = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else field.Append(c);
                    continue;
                }
                switch (c)
                {
                    case '"': quoted = true; break;
                    case ',': row.Add(field.ToString()); field.Clear(); break;
                    case '\r': break;
                    case '\n':
                        row.Add(field.ToString()); field.Clear();
                        rows.Add(row.ToArray()); row.Clear();
                        break;
                    default: field.Append(c); break;
                }
            }
            if (field.Length != 0 || row.Count != 0)
            {
                row.Add(field.ToString());
                rows.Add(row.ToArray());
            }
            return rows;
        }
    }
}
