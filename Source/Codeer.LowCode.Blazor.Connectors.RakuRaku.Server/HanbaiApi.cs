using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>CSV エクスポートの 1 ページ (見出しと行)。</summary>
    sealed record HanbaiCsvPage(List<string> Headers, List<string[]> Rows);

    /// <summary>
    /// 楽楽販売の API の要求の形と応答の読み方。
    /// <para>
    /// <b>この型の中身は、公開の「API連携マニュアル」(2026 年 9 月版) から決めたもので、実物の楽楽販売で確かめたものではない。</b>
    /// マニュアルに書かれていない点 (ID・件数を文字で送るか数で送るか・offset の起点・レコード参照 / 登録の応答の中の位置・CSV の書式の細部・
    /// レコードが無いときの応答) は、もっともらしい形を 1 つ決めてここに閉じ込めてある (値の書式は <see cref="HanbaiValues"/>)。
    /// 実物で違いが分かったら、ここ (と値の書式) とモックを直す。決めた点は各メンバーの doc の「仮定」。
    /// </para>
    /// </summary>
    static class HanbaiApi
    {
        /// <summary>API トークンのヘッダー。</summary>
        internal const string TokenHeader = "X-HD-apitoken";

        internal const string CsvExportPath = "api/csvexport/version/v1";
        internal const string ViewPath = "apirecord/view/version/v1";
        internal const string RegistPath = "apirecord/regist/version/v1";
        internal const string UpdatePath = "apirecord/update/version/v1";
        internal const string DeletePath = "apirecord/delete/version/v1";
        internal const string FileUploadPath = "api/fileupload/version/v1";
        internal const string CsvImportPath = "api/csvimport/version/v1";
        internal const string CsvDataImportPath = "api/csvdataimport/version/v1";
        internal const string CheckCsvImportPath = "api/checkcsvimportprocess/version/v1";

        /// <summary>登録・更新の values の中で明細の行を入れる名前・レコード参照の応答の明細の名前 (マニュアル: details)。</summary>
        internal const string DetailsName = "details";

        /// <summary>明細キー (「レコードのキー項目の値-行番号」) の名前。更新の updateDetailKeyId にこの文字を送ると、明細の行の detailKey で行を指す (マニュアル)。</summary>
        internal const string DetailKeyItemId = "detailKey";

        /// <summary>レコード参照の応答の明細の行番号の名前 (マニュアル: line)。</summary>
        internal const string DetailLineItemId = "line";

        /// <summary>
        /// CSV の取込とファイルのアップロードで送れるファイルの大きさの上限 (マニュアル: 2 MB。1 MB = 1,000,000 バイトとして小さい方に倒す。ほかの製品と同じ)。
        /// プロプランの 10 MB は確かめるまで使わない。
        /// </summary>
        internal const int MaxImportFileBytes = 2_000_000;

        /// <summary>CSV エクスポートの 1 回で受け取れるレコード数の上限 (マニュアル: 最大 200)。</summary>
        internal const int MaxExportLimit = 200;

        /// <summary>レコード参照 API の応答でレコードの ID が入る名前 (マニュアル: 項目タイプ以外に出力する値の id)。</summary>
        internal const string RecordIdName = "id";

        // ---------------------------------------------------------------- 要求

        /// <summary>
        /// CSV エクスポートの要求。仮定: ID・件数は JSON の文字で送る (マニュアルの例は登録の dbSchemaId を "1000001" と文字で書いている)。
        /// offset は null なら送らない (先頭から)。
        /// </summary>
        internal static JsonObject CsvExportRequest(HanbaiTableSetting table, int limit, int? offset)
        {
            var body = new JsonObject
            {
                ["dbSchemaId"] = table.DbSchemaId,
                ["listId"] = table.ListId,
            };
            if (table.SearchId != null) body["searchId"] = table.SearchId;
            body["limit"] = limit.ToString(CultureInfo.InvariantCulture);
            if (offset != null) body["offset"] = offset.Value.ToString(CultureInfo.InvariantCulture);
            return body;
        }

        /// <summary>
        /// 先頭から rowsRead 件を読んだあとの次のページの offset。前のページの最後の行を重ねて読むので rowsRead - 1。
        /// 仮定: offset は 0 から数える「読み飛ばす件数」(マニュアルは「エクスポートを開始する件数 (デフォルト 1 件目)」としか書いていない)。
        /// 最初のページは offset を送らない (どちらの起点でも先頭になる)。
        /// 実物が 1 から数えるなら、重ねた行が前のページの最後の行と違うので <see cref="HanbaiConnection"/> がエラーにする (黙って行を落とすことも重ねることもない)。
        /// </summary>
        internal static int? OffsetOf(int rowsRead) => rowsRead == 0 ? null : rowsRead - 1;

        /// <summary>レコード参照の要求。responseType = 0 (項目 ID をキーにする)。仮定: ID は文字で送る。viewId は送らない (DB の既定のレコード閲覧画面)。</summary>
        internal static JsonObject ViewRequest(HanbaiTableSetting table, string id) => new()
        {
            ["dbSchemaId"] = table.DbSchemaId,
            ["id"] = id,
            ["responseType"] = "0",
        };

        /// <summary>レコード登録の要求。keyMode は表のメタ情報にあれば送る。</summary>
        internal static JsonObject RegistRequest(HanbaiTableSetting table, JsonObject values, int? keyMode)
        {
            var body = new JsonObject { ["dbSchemaId"] = table.DbSchemaId };
            if (keyMode != null) body["keyMode"] = keyMode.Value.ToString(CultureInfo.InvariantCulture);
            body["values"] = values;
            return body;
        }

        /// <summary>
        /// レコード更新の要求 (レコード ID で指す)。明細を送るときは updateDetailKeyId (明細の行を指す項目: "detailKey" か明細の重複不可項目の ID) を付ける
        /// (マニュアル: 明細キー・重複不可項目が今の明細と合わない行は、末尾に新しい行として足される)。
        /// </summary>
        internal static JsonObject UpdateRequest(HanbaiTableSetting table, string id, JsonObject values, string? updateDetailKeyId = null)
        {
            var body = new JsonObject
            {
                ["dbSchemaId"] = table.DbSchemaId,
                ["id"] = id,
            };
            if (updateDetailKeyId != null) body["updateDetailKeyId"] = updateDetailKeyId;
            body["values"] = values;
            return body;
        }

        /// <summary>レコード削除の要求 (レコード ID で指す。マニュアル: レコード単位で消す・明細の 1 行は指せない)。</summary>
        internal static JsonObject DeleteRequest(HanbaiTableSetting table, string id) => new()
        {
            ["dbSchemaId"] = table.DbSchemaId,
            ["id"] = id,
        };

        /// <summary>CSV ファイルインポート (取込の予約) の要求。仮定: ID は文字で送る (ほかの要求と同じ)。</summary>
        internal static JsonObject CsvImportRequest(string dbSchemaId, string importId, string fileId) => new()
        {
            ["dbSchemaId"] = dbSchemaId,
            ["importId"] = importId,
            ["fileId"] = fileId,
        };

        /// <summary>CSV データインポート (アップロードと予約を 1 回で) の JSON 部。</summary>
        internal static JsonObject CsvDataImportJson(string dbSchemaId, string importId) => new()
        {
            ["dbSchemaId"] = dbSchemaId,
            ["importId"] = importId,
        };

        /// <summary>CSV インポート状況確認の要求。</summary>
        internal static JsonObject CheckCsvImportRequest(string processId) => new() { ["processId"] = processId };

        // ---------------------------------------------------------------- 応答

        /// <summary>応答の本文を文字にする (UTF-8。先頭の BOM は除く)。</summary>
        internal static string DecodeText(byte[] bytes)
        {
            var span = bytes.AsSpan();
            if (span.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) span = span[3..];
            return Encoding.UTF8.GetString(span);
        }

        static bool LooksLikeJson(string text) => text.TrimStart().StartsWith('{');

        static bool LooksLikeHtml(HanbaiResponse response)
            => string.Equals(response.MediaType, "text/html", StringComparison.OrdinalIgnoreCase) || response.Text.TrimStart().StartsWith('<');

        /// <summary>
        /// CSV エクスポートの応答を読む。仮定: 成功は UTF-8 の CSV (RFC 4180。区切りは ','・囲みは '"'・中の '"' は重ねる・改行は CRLF か LF)・1 行目が見出し。
        /// エラーは JSON (マニュアルの共通の応答の形) で返るので、先頭が '{' なら JSON として読み、成功にしない。HTML (メンテナンス中の画面など) も成功にしない。
        /// 本文が空 (見出しも無い) は 0 行 (見出しは空) として返す。
        /// </summary>
        internal static HanbaiCsvPage ReadCsv(HanbaiResponse response)
        {
            if (LooksLikeJson(response.Text))
            {
                if (TryReadEnvelopeError(response.Text, true, out var error)) throw error;
                throw new RakuRakuException("RakuRaku Hanbai: the CSV export returned JSON instead of CSV.", RakuRakuErrorKind.Unknown, response.StatusCode, null);
            }
            if (LooksLikeHtml(response))
                throw new RakuRakuException("RakuRaku Hanbai: the CSV export returned an HTML page instead of CSV (the service may be under maintenance).", RakuRakuErrorKind.ServiceUnavailable, response.StatusCode, null);
            var records = ParseCsv(response.Text);
            if (records.Count == 0) return new HanbaiCsvPage(new List<string>(), new List<string[]>());
            return new HanbaiCsvPage(records[0].ToList(), records.Skip(1).ToList());
        }

        /// <summary>
        /// JSON の応答 (登録・更新・参照) を読む。楽楽販売の成功の応答 (status = success) でなければ RakuRakuException
        /// (書き込みで JSON として読めない本文 = 想定外の応答は「結果不明」)。
        /// </summary>
        internal static JsonElement ReadJson(HanbaiResponse response, bool isRead)
        {
            JsonElement root;
            try
            {
                using var json = JsonDocument.Parse(response.Text);
                root = json.RootElement.Clone();
            }
            catch (JsonException e)
            {
                throw new RakuRakuException(LooksLikeHtml(response)
                        ? "RakuRaku Hanbai: an HTML page was returned instead of JSON (the service may be under maintenance)." + (isRead ? string.Empty : UnknownSuffix)
                        : "RakuRaku Hanbai: the response is not JSON." + (isRead ? string.Empty : UnknownSuffix),
                    isRead ? (LooksLikeHtml(response) ? RakuRakuErrorKind.ServiceUnavailable : RakuRakuErrorKind.Unknown) : RakuRakuErrorKind.WriteResultUnknown, response.StatusCode, null, e);
            }
            if (root.ValueKind != JsonValueKind.Object)
                throw new RakuRakuException("RakuRaku Hanbai: the response is not a JSON object." + (isRead ? string.Empty : UnknownSuffix),
                    isRead ? RakuRakuErrorKind.Unknown : RakuRakuErrorKind.WriteResultUnknown, response.StatusCode, null);
            var status = GetString(root, "status");
            if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase)) return root;
            if (string.Equals(status, "error", StringComparison.OrdinalIgnoreCase) && TryReadEnvelopeError(response.Text, isRead, out var error)) throw error;
            throw new RakuRakuException("RakuRaku Hanbai: the response does not say whether the request succeeded." + (isRead ? string.Empty : UnknownSuffix),
                isRead ? RakuRakuErrorKind.Unknown : RakuRakuErrorKind.WriteResultUnknown, response.StatusCode, null);
        }

        internal const string UnknownSuffix = " Whether the write was processed is unknown. Check the record in RakuRaku Hanbai before retrying.";

        /// <summary>
        /// レコード参照の応答の中のレコード (項目 ID → 値)。
        /// 仮定: 共通の応答の形 (status・code・…) の items の中にレコードのオブジェクトがある (items が 1 つの要素の配列でもよい)。items が無ければ応答の直下をレコードとして読む。
        /// </summary>
        internal static JsonElement ReadViewRecord(JsonElement root)
        {
            if (root.TryGetProperty("items", out var items))
            {
                if (items.ValueKind == JsonValueKind.Object) return items;
                if (items.ValueKind == JsonValueKind.Array && items.GetArrayLength() == 1 && items[0].ValueKind == JsonValueKind.Object) return items[0];
                throw new RakuRakuException("RakuRaku Hanbai: the response of the record view has an unexpected form.", RakuRakuErrorKind.Unknown);
            }
            return root;
        }

        /// <summary>
        /// レコード登録の応答の、登録したレコードの ID。
        /// 仮定: 応答の直下の id (マニュアルの例で processId が直下にあるのと同じ形)。無ければ items.id。文字か数。
        /// 取れなければ「書けたが ID が分からない」の結果不明。
        /// </summary>
        internal static string ReadRegisteredId(JsonElement root, string table)
        {
            static string? Id(JsonElement element)
            {
                if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty("id", out var id)) return null;
                var text = id.ValueKind switch
                {
                    JsonValueKind.String => id.GetString(),
                    JsonValueKind.Number => id.GetRawText(),
                    _ => null,
                };
                return text != null && text.Length is > 0 and <= 18 && text.All(char.IsAsciiDigit) ? text.TrimStart('0') is { Length: > 0 } t ? t : null : null;
            }
            var found = Id(root) ?? (root.TryGetProperty("items", out var items) ? Id(items) : null);
            return found ?? throw new RakuRakuException($"RakuRaku Hanbai registered a record in '{table}' but did not return its id. Check the records in RakuRaku Hanbai before retrying.",
                RakuRakuErrorKind.WriteResultUnknown);
        }

        /// <summary>
        /// 応答の、数字の ID (ファイル ID・取込の予約番号)。仮定: 応答の直下 (マニュアルの例は "processId": "100685")、無ければ items の中。文字か数。
        /// 無い・数字でなければ null。先頭の 0 は落とさない (予約番号をそのまま照会に使う)。
        /// </summary>
        internal static string? ReadNumericId(JsonElement root, string name)
        {
            var text = GetString(root, name) ?? (TryGetItems(root, out var items) ? GetString(items, name) : null);
            return text != null && text.Length is > 0 and <= 18 && text.All(char.IsAsciiDigit) ? text : null;
        }

        /// <summary>応答の items (オブジェクトか、1 つの要素の配列)。</summary>
        internal static bool TryGetItems(JsonElement root, out JsonElement items)
        {
            items = default;
            if (!root.TryGetProperty("items", out var found)) return false;
            if (found.ValueKind == JsonValueKind.Object) items = found;
            else if (found.ValueKind == JsonValueKind.Array && found.GetArrayLength() == 1 && found[0].ValueKind == JsonValueKind.Object) items = found[0];
            else return false;
            return true;
        }

        // ---------------------------------------------------------------- エラー

        /// <summary>
        /// 失敗の応答 (2xx でない) → 例外。種類は HTTP のステータスで決める (マニュアル: 本文の code と HTTP のステータスは同じ値)。
        /// 本文がマニュアルの共通の形なら errors.msg (と入力エラーの詳細) を文言に入れる。
        /// </summary>
        internal static RakuRakuException CreateError(int status, string text, bool isRead)
        {
            var (errorCode, message, details) = ReadEnvelope(text);
            var kind = status switch
            {
                401 => RakuRakuErrorKind.Authentication,
                402 or 403 => RakuRakuErrorKind.Forbidden,
                404 => RakuRakuErrorKind.NotFound,
                429 => RakuRakuErrorKind.ServiceUnavailable,
                _ when 500 <= status => isRead ? RakuRakuErrorKind.ServiceUnavailable : RakuRakuErrorKind.WriteResultUnknown,
                _ when 400 <= status => RakuRakuErrorKind.InvalidRequest,
                _ when 300 <= status => isRead ? RakuRakuErrorKind.Unknown : RakuRakuErrorKind.WriteResultUnknown,
                _ => RakuRakuErrorKind.Unknown,
            };
            var detail = new StringBuilder("RakuRaku Hanbai: ");
            detail.Append(string.IsNullOrEmpty(message) ? "the service returned an error" : Shorten(message));
            if (details.Count != 0) detail.Append(" [").Append(Shorten(string.Join(" / ", details))).Append(']');
            detail.Append(" (HTTP ").Append(status.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(errorCode)) detail.Append(", code ").Append(errorCode);
            detail.Append(").");
            if (kind == RakuRakuErrorKind.WriteResultUnknown) detail.Append(UnknownSuffix);
            if (300 <= status && status < 400) detail.Append(" Redirects are not followed.");
            return new RakuRakuException(detail.ToString(), kind, (HttpStatusCode)status, errorCode);
        }

        //HTTP は 2xx なのに本文が status = error のとき。種類は本文の code (HTTP のステータスと同じ値の約束) で決める
        static bool TryReadEnvelopeError(string text, bool isRead, out RakuRakuException error)
        {
            error = null!;
            try
            {
                using var json = JsonDocument.Parse(text);
                var root = json.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !string.Equals(GetString(root, "status"), "error", StringComparison.OrdinalIgnoreCase)) return false;
                var code = int.TryParse(GetString(root, "code"), NumberStyles.None, CultureInfo.InvariantCulture, out var c) && 300 <= c && c < 600 ? c : 400;
                //本文が失敗と言っているので、書き込みでも処理されていない (結果不明にしない) として扱う。5xx だけは書き込みなら結果不明
                error = CreateError(code, text, isRead || code < 500);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        //マニュアルの共通の応答: { "status": "error", "code": "400", "errors": { "code": "100", "msg": "...", "description": [ { "header": [ { "name": "105123", "msg": "必須項目です。" } ] } ] } }
        static (string? ErrorCode, string? Message, List<string> Details) ReadEnvelope(string text)
        {
            var details = new List<string>();
            try
            {
                using var json = JsonDocument.Parse(text);
                if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object)
                    return (null, null, details);
                if (errors.TryGetProperty("description", out var description)) CollectDetails(description, details, 0);
                return (GetString(errors, "code"), GetString(errors, "msg"), details);
            }
            catch (JsonException)
            {
                return (null, null, details);
            }
        }

        //入力エラーの詳細 (name と msg の組) を集める。形はマニュアルの例が崩れていて確かでないので、入れ子を深さを決めてたどる
        static void CollectDetails(JsonElement element, List<string> details, int depth)
        {
            if (8 < depth || 20 <= details.Count) return;
            switch (element.ValueKind)
            {
                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray()) CollectDetails(item, details, depth + 1);
                    break;
                case JsonValueKind.Object:
                    var msg = GetString(element, "msg");
                    if (!string.IsNullOrEmpty(msg))
                    {
                        var name = GetString(element, "name");
                        details.Add(string.IsNullOrEmpty(name) ? msg : name + ": " + msg);
                        break;
                    }
                    foreach (var property in element.EnumerateObject()) CollectDetails(property.Value, details, depth + 1);
                    break;
            }
        }

        internal static string? GetString(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return null;
            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            };
        }

        static string Shorten(string text) => text.Length <= 500 ? text : text[..500] + "...";

        // ---------------------------------------------------------------- CSV

        /// <summary>CSV (RFC 4180) を行の並びにする。囲みの中の改行・重ねた '"' を扱う。最後の改行の後の空行は行にしない。</summary>
        internal static List<string[]> ParseCsv(string text)
        {
            var records = new List<string[]>();
            var fields = new List<string>();
            var field = new StringBuilder();
            var inQuotes = false;
            var fieldStarted = false;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(c);
                    }
                    continue;
                }
                switch (c)
                {
                    case '"' when field.Length == 0:
                        inQuotes = true;
                        fieldStarted = true;
                        break;
                    case ',':
                        fields.Add(field.ToString());
                        field.Clear();
                        fieldStarted = true;
                        break;
                    case '\r':
                    case '\n':
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                        if (fieldStarted || field.Length != 0 || fields.Count != 0)
                        {
                            fields.Add(field.ToString());
                            records.Add(fields.ToArray());
                        }
                        fields.Clear();
                        field.Clear();
                        fieldStarted = false;
                        break;
                    default:
                        field.Append(c);
                        fieldStarted = true;
                        break;
                }
            }
            if (inQuotes) throw new RakuRakuException("RakuRaku Hanbai: the CSV export ended inside a quoted value.", RakuRakuErrorKind.Unknown);
            if (fieldStarted || field.Length != 0 || fields.Count != 0)
            {
                fields.Add(field.ToString());
                records.Add(fields.ToArray());
            }
            return records;
        }
    }
}
