using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算の API の要求の形と応答の読み方。
    /// <para>
    /// <b>この型の中身は、楽楽精算の公開のマニュアル (CSV 取込 API・CSV 取込状況確認 API・自動ファイル出力の取得 API・メンテナンス時の応答) と、
    /// 楽楽販売から楽楽精算へ送る設定の資料から決めたもので、実物の楽楽精算で確かめたものではない。</b>
    /// 資料から決まらない点は形を 1 つ決めてここに閉じ込めてある (各メンバーの doc の「仮定」)。実物で違いが分かったら、こことモックを直す。
    /// 形を変えて送り直すことはしない。
    /// </para>
    /// </summary>
    static class SeisanApi
    {
        internal static readonly RakuRakuProduct Product = RakuRakuProduct.Seisan;

        internal const string CsvImportPath = "api/v1/csvimport";

        internal static string CsvImportProcessPath(string processId) => "api/v1/csvimportprocess/" + Uri.EscapeDataString(processId);

        internal static string FileGeneratePath(string fileGenerateId) => "api/v1/fileGenerate/" + Uri.EscapeDataString(fileGenerateId) + "/result";

        /// <summary>CSV の大きさの上限 (資料: 5 MB。1 MB = 1,000,000 バイトとして小さい方に倒す)。</summary>
        internal const int MaxCsvBytes = 5_000_000;

        /// <summary>CSV の行数の上限 (資料: 50,000 行。見出しの行も数える)。</summary>
        internal const int MaxCsvRecords = 50_000;

        static readonly SeisanMasterType[] _categoryMasters =
        {
            SeisanMasterType.Payee, SeisanMasterType.Project, SeisanMasterType.GenericMaster1, SeisanMasterType.GenericMaster2,
            SeisanMasterType.GenericMaster3, SeisanMasterType.GenericMaster4, SeisanMasterType.GenericMaster5,
        };

        // ---------------------------------------------------------------- 要求

        /// <summary>予約の中身の確かめ。誤りなら文言。</summary>
        internal static string? CheckMasterImport(SeisanMasterImportRequest? request)
        {
            if (request == null) return "the request is required.";
            if (!Enum.IsDefined(request.MasterType)) return "MasterType is not a master that this library can import.";
            if (!Enum.IsDefined(request.OnDuplicate)) return "OnDuplicate is invalid.";
            if (request.MasterType == SeisanMasterType.ApproverSetting && request.OnDuplicate != SeisanDuplicateAction.Update)
                return "the approver setting can be imported only with OnDuplicate = Update.";
            if (request.SendPasswordEmail && request.MasterType != SeisanMasterType.Employee) return "SendPasswordEmail can be used only for the employee master.";
            if (request.CreateCategories && !_categoryMasters.Contains(request.MasterType))
                return "CreateCategories can be used only for the payee, project and generic masters.";
            if (RakuRakuApiSupport.CheckFileName(request.FileName, new[] { "csv" }, 200) is { } invalidName) return invalidName;
            if (RakuRakuApiSupport.CheckMs932Csv(request.Content, MaxCsvBytes) is { } invalidContent) return invalidContent;
            if (MaxCsvRecords < RakuRakuCsv.CountRecords(request.Content))
                return $"the CSV has more than {MaxCsvRecords.ToString("N0", CultureInfo.InvariantCulture)} rows. Split the file.";
            return null;
        }

        /// <summary>
        /// 予約の json 部 (UTF-8 の JSON)。
        /// 仮定: 値は数 (masterId・duplicateKey・sendPasswordEmail・createCategory)。資料は型を書いていない (応答の query の例は文字で返っている)。
        /// sendPasswordEmail は社員マスタのときだけ送る (名前は楽楽精算の CSV 取込 API の資料の表記。楽楽販売の資料には sendPassword の表記もある)。
        /// createCategory は true のときだけ送る (既定は 0 = 無いカテゴリはエラー)。
        /// </summary>
        internal static JsonObject MasterImportJson(SeisanMasterImportRequest request)
        {
            var json = new JsonObject
            {
                ["masterId"] = (int)request.MasterType,
                ["duplicateKey"] = (int)request.OnDuplicate,
            };
            if (request.MasterType == SeisanMasterType.Employee) json["sendPasswordEmail"] = request.SendPasswordEmail ? 1 : 0;
            if (request.CreateCategories) json["createCategory"] = 1;
            return json;
        }

        // ---------------------------------------------------------------- 応答

        /// <summary>
        /// 本文がメンテナンス中の画面か (資料: HTTP 200 で、1 行目に「Status: 503 Maintenance mode」のある HTML を返す)。
        /// 先頭の空白・BOM を除いた最初の行が "Status: 503" で始まるかで見る。
        /// </summary>
        internal static bool IsMaintenancePage(byte[] body)
        {
            var head = Encoding.Latin1.GetString(body, 0, Math.Min(body.Length, 512));
            head = head.TrimStart('﻿', 'ï', '»', '¿', ' ', '\t', '\r', '\n');
            var end = head.IndexOfAny(new[] { '\r', '\n' });
            var firstLine = end < 0 ? head : head[..end];
            return firstLine.TrimEnd().StartsWith("Status: 503", StringComparison.OrdinalIgnoreCase);
        }

        static RakuRakuException Maintenance(RakuRakuResponse response)
            => new($"{Product.Name}: the service is under maintenance (the maintenance page was returned), so the request was not processed. Try again later.",
                RakuRakuErrorKind.ServiceUnavailable, response.StatusCode, null);

        /// <summary>
        /// JSON の応答 (予約・照会) を読む。楽楽精算の成功の応答 (status = success) でなければ RakuRakuException。
        /// メンテナンス中の画面は ServiceUnavailable (処理されていない)。読めない本文・成否の分からない本文は、読み出しなら Unknown、予約なら結果不明。
        /// </summary>
        internal static JsonElement ReadJson(RakuRakuResponse response, bool isRead)
        {
            if (IsMaintenancePage(response.Body)) throw Maintenance(response);
            if (!RakuRakuApiSupport.TryReadObject(response, out var root))
            {
                if (isRead && RakuRakuApiSupport.LooksLikeHtml(response))
                    throw new RakuRakuException($"{Product.Name}: an HTML page was returned instead of JSON (the service may be under maintenance).",
                        RakuRakuErrorKind.ServiceUnavailable, response.StatusCode, null);
                throw RakuRakuApiSupport.Unexpected(Product, "the response is not a JSON object.", isRead, response.StatusCode);
            }
            var status = RakuRakuApiSupport.GetText(root, "status");
            if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase)) return root;
            if (string.Equals(status, "error", StringComparison.OrdinalIgnoreCase))
            {
                //HTTP は 2xx なのに本文が失敗と言っている: 種類は本文の code (HTTP のステータスと同じ値の約束)。5xx だけは予約なら結果不明
                var code = int.TryParse(RakuRakuApiSupport.GetText(root, "code"), NumberStyles.None, CultureInfo.InvariantCulture, out var c) && 300 <= c && c < 600 ? c : 400;
                throw CreateErrorFromBody(code, root, isRead || code < 500);
            }
            throw RakuRakuApiSupport.Unexpected(Product, "the response does not say whether the request succeeded.", isRead, response.StatusCode);
        }

        /// <summary>
        /// 予約の応答の処理 ID。仮定: 応答の直下 (資料の例は "processId": "10")、無ければ items の中。文字か数。返ったままの文字 (先頭の 0 も保つ)。
        /// パスの 1 つの要素にできる文字でなければ null (照会に使えない)。
        /// </summary>
        internal static string? ReadProcessId(JsonElement root)
        {
            var text = RakuRakuApiSupport.GetText(root, "processId") ??
                (HanbaiApi.TryGetItems(root, out var items) ? RakuRakuApiSupport.GetText(items, "processId") : null);
            return RakuRakuApiSupport.IsPathSegment(text) ? text : null;
        }

        /// <summary>
        /// 照会の応答。仮定: processStatus は直下 (無ければ items の中)、successCount・failureCount は items の中 (無ければ直下。資料の表と例で位置が違う)。
        /// 件数は数か数字の文字。processStatus が知らない値・件数が件数でなければ想定外の応答 (Unknown)。
        /// </summary>
        internal static SeisanMasterImportStatusResult ReadStatus(JsonElement root, int? expectedRecordCount)
        {
            HanbaiApi.TryGetItems(root, out var items);
            RakuRakuException Unexpected() => RakuRakuApiSupport.Unexpected(Product, "the response of the import status has an unexpected form.", true);
            string? Text(string name) => RakuRakuApiSupport.GetText(root, name) ?? (items.ValueKind == JsonValueKind.Object ? RakuRakuApiSupport.GetText(items, name) : null);
            int? Count(string name) => (items.ValueKind == JsonValueKind.Object ? RakuRakuApiSupport.GetCount(items, name, Unexpected) : null) ??
                RakuRakuApiSupport.GetCount(root, name, Unexpected);

            SeisanImportState state = Text("processStatus")?.ToLowerInvariant() switch
            {
                "wait" => SeisanImportState.Waiting,
                "active" => SeisanImportState.Active,
                "complete" => SeisanImportState.Completed,
                "abort" => SeisanImportState.Aborted,
                "error" => SeisanImportState.Error,
                _ => throw Unexpected(),
            };
            var success = Count("successCount");
            var failure = Count("failureCount");
            return new SeisanMasterImportStatusResult
            {
                Status = RakuRakuRequestStatus.Succeeded,
                State = state,
                SuccessCount = success,
                FailureCount = failure,
                Outcome = RakuRakuApiSupport.DecideOutcome(state is SeisanImportState.Completed or SeisanImportState.Aborted or SeisanImportState.Error,
                    state == SeisanImportState.Completed, success, failure, expectedRecordCount),
            };
        }

        /// <summary>
        /// 自動ファイル出力の取得の応答 (2xx)。メンテナンス中の画面は ServiceUnavailable、JSON・HTML はファイルでない (status = error の JSON はそのエラー、ほかは想定外の応答)。
        /// 本文が JSON のオブジェクトで status を持つなら、Content-Type によらず (application/octet-stream・無しでも) JSON の応答として扱う
        /// (エラーの JSON をファイルとして成功にしない)。
        /// それ以外はファイルとしてバイト列のまま返す (資料: application/octet-stream)。
        /// </summary>
        internal static SeisanGeneratedFileResult ReadFile(RakuRakuResponse response)
        {
            if (IsMaintenancePage(response.Body)) throw Maintenance(response);
            if (IsStatusJson(response, out var root))
            {
                if (string.Equals(RakuRakuApiSupport.GetText(root, "status"), "error", StringComparison.OrdinalIgnoreCase)) ReadJson(response, true);
                throw NotAFile(response, RakuRakuErrorKind.Unknown);
            }
            var isJson = string.Equals(response.MediaType, "application/json", StringComparison.OrdinalIgnoreCase);
            if (isJson || string.Equals(response.MediaType, "text/html", StringComparison.OrdinalIgnoreCase))
            {
                if (isJson && RakuRakuApiSupport.TryReadObject(response, out _)) ReadJson(response, true);
                throw NotAFile(response, isJson ? RakuRakuErrorKind.Unknown : RakuRakuErrorKind.ServiceUnavailable);
            }
            return new SeisanGeneratedFileResult
            {
                Status = RakuRakuRequestStatus.Succeeded,
                FileName = response.FileName,
                ContentType = response.MediaType,
                Content = response.Body,
            };
        }

        static RakuRakuException NotAFile(RakuRakuResponse response, RakuRakuErrorKind kind)
            => new($"{Product.Name}: the response of the generated file is not a file ({response.MediaType ?? "no Content-Type"}).", kind, response.StatusCode, null);

        //本文が status を持つ JSON のオブジェクトか。ファイル (大きいこともある) を毎回 JSON として読まないよう、先頭 (BOM・空白の後) が '{' のときだけ読む
        static bool IsStatusJson(RakuRakuResponse response, out JsonElement root)
        {
            root = default;
            var body = response.Body.AsSpan();
            if (body.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) body = body[3..];
            var start = 0;
            while (start < body.Length && body[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') start++;
            if (start == body.Length || body[start] != (byte)'{') return false;
            return RakuRakuApiSupport.TryReadObject(response, out root) && root.TryGetProperty("status", out _);
        }

        // ---------------------------------------------------------------- エラー

        /// <summary>2xx でない応答 → 例外。種類は HTTP のステータス (400 でエラーコード 200 = 対象データなし は NotFound)。メンテナンス中の画面は ServiceUnavailable。</summary>
        internal static RakuRakuException CreateError(RakuRakuResponse response, bool isRead)
        {
            if (IsMaintenancePage(response.Body)) return Maintenance(response);
            if (RakuRakuApiSupport.TryReadObject(response, out var root)) return CreateErrorFromBody(response.Status, root, isRead);
            return RakuRakuApiSupport.CreateError(Product, response.Status, RakuRakuApiSupport.KindOf(response.Status, isRead), null, new List<string>());
        }

        //資料の共通の応答: { "status": "error", "code": "400", "errors": { "code": "200", "msg": "...", "description": [ ... ] } }
        static RakuRakuException CreateErrorFromBody(int status, JsonElement root, bool isRead)
        {
            var messages = new List<string>();
            string? errorCode = null;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                errorCode = RakuRakuApiSupport.GetText(errors, "code");
                RakuRakuApiSupport.AddServiceMessage(messages, RakuRakuApiSupport.GetText(errors, "msg"));
                if (errors.TryGetProperty("description", out var description)) CollectDetails(description, messages, 0);
            }
            var kind = status == 400 && errorCode == "200" ? RakuRakuErrorKind.NotFound : RakuRakuApiSupport.KindOf(status, isRead);
            return RakuRakuApiSupport.CreateError(Product, status, kind, errorCode, messages);
        }

        //入力エラーの詳細 (name と msg の組)。形は資料の例から確かでないので、入れ子を深さを決めてたどる
        static void CollectDetails(JsonElement element, List<string> messages, int depth)
        {
            if (8 < depth) return;
            switch (element.ValueKind)
            {
                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray()) CollectDetails(item, messages, depth + 1);
                    break;
                case JsonValueKind.Object:
                    var msg = RakuRakuApiSupport.GetText(element, "msg");
                    if (!string.IsNullOrEmpty(msg))
                    {
                        var name = RakuRakuApiSupport.GetText(element, "name");
                        RakuRakuApiSupport.AddServiceMessage(messages, string.IsNullOrEmpty(name) ? msg : name + ": " + msg);
                        break;
                    }
                    foreach (var property in element.EnumerateObject()) CollectDetails(property.Value, messages, depth + 1);
                    break;
            }
        }
    }
}
