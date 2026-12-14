using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽電子保存の API (帳票登録・外部取込ファイル登録・ファイル登録ステータスチェック) の要求の形と応答の読み方。
    /// <para>
    /// <b>この型の中身は、公開の「楽楽電子保存 Web API 連携設定マニュアル」(第 7 版) から決めたもので、実物の楽楽電子保存で確かめたものではない。</b>
    /// 資料から決まらない点は形を 1 つ決めてここに閉じ込めてある (各メンバーの doc の「仮定」)。実物で違いが分かったら、こことモックを直す。
    /// 形を変えて送り直すことはしない。
    /// </para>
    /// </summary>
    static class DenshiHozonApi
    {
        internal static readonly RakuRakuProduct Product = RakuRakuProduct.DenshiHozon;

        internal const string ReportsPath = "v1/files/reports";
        internal const string PreReportsPath = "v1/files/pre-reports";

        internal static string StatusPath(string fileId) => "v1/files/" + Uri.EscapeDataString(fileId) + "/status";

        /// <summary>要求の本文 (multipart の全体) の上限 (資料: 1 要求あたり 4 MB 以下。1 MB = 1,000,000 バイトとして小さい方に倒す)。</summary>
        internal const int MaxRequestBytes = 4_000_000;

        /// <summary>ファイル名の文字数の上限 (資料: 200 文字。.NET の文字 (UTF-16) の数で数える)。</summary>
        internal const int MaxFileNameLength = 200;

        internal const int MaxCustomFields = 10;

        static readonly DateOnly MinDate = new(2020, 1, 1);
        static readonly DateOnly MaxTransactionDate = new(2099, 12, 31);

        /// <summary>資料の付録の、登録できるファイルの形式 (拡張子。大文字小文字は区別せずに確かめる)。</summary>
        internal static readonly string[] FileExtensions =
        {
            "pdf", "png", "jpg", "jpeg", "tif", "tiff", "txt", "csv", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "eml", "msg", "xdw", "xbd", "xct",
        };

        /// <summary>資料の付録の、使える通貨コード。</summary>
        internal static readonly HashSet<string> Currencies = new(StringComparer.Ordinal)
        {
            "USD", "JPY", "EUR", "AUD", "THB", "CNY", "KRW", "CHF", "GBP", "NZD", "MXN", "TWD", "CAD", "HKD", "MYR", "ZAR", "BRL", "IDR", "SGD", "AED",
            "SEK", "VND", "RUB", "DKK", "PLN", "KWD", "INR", "KHR", "PHP", "CLP", "BND", "MMK", "LAK", "PEN", "NOK", "ARS", "COP", "ILS", "TRY",
        };

        static readonly Regex InvoiceRegistrationNumberPattern = new("^T[0-9]{13}$", RegexOptions.CultureInvariant);

        // ---------------------------------------------------------------- 要求

        /// <summary>
        /// 登録の中身の確かめ (要求の大きさは組み立てた後で確かめる)。誤りなら文言。
        /// 楽楽電子保存の決まりのうち、日付の範囲 (受領日の上限の「当日」は楽楽電子保存の日付で決まるので見ない)・金額の桁・通貨・事業者登録番号の形・
        /// 帳票追加項目の数・ファイル名を送る前に確かめる。文字数の上限とラベル・帳票追加項目名があるかは楽楽電子保存が確かめる。
        /// </summary>
        internal static string? CheckDocument(DenshiHozonDocument? document, bool isReport)
        {
            if (document == null) return "the document is required.";
            if (RakuRakuApiSupport.CheckFileName(document.FileName, FileExtensions, MaxFileNameLength) is { } invalidName) return invalidName;
            if (document.Content == null || document.Content.Length == 0) return "the file is empty.";
            if (!Enum.IsDefined(document.TransactionDocCategory)) return "TransactionDocCategory is invalid.";
            if (!Enum.IsDefined(document.SaveCategory)) return "SaveCategory is invalid.";
            if (isReport && document.ReceivedDate == null) return "ReceivedDate is required for a report.";
            if (isReport && string.IsNullOrWhiteSpace(document.CounterpartyName)) return "CounterpartyName is required for a report.";
            if (document.ReceivedDate < MinDate) return "ReceivedDate must be 2020-01-01 or later.";
            if (document.TransactionDate < MinDate || MaxTransactionDate < document.TransactionDate) return "TransactionDate must be between 2020-01-01 and 2099-12-31.";
            if (document.Amount is { } amount && FormatAmount(amount) == null) return "Amount must have 13 integer digits or less and 6 decimal places or less.";
            if (!string.IsNullOrEmpty(document.Currency) && !Currencies.Contains(document.Currency)) return "Currency is not a currency code that RakuRaku Denshi Hozon accepts.";
            if (!string.IsNullOrEmpty(document.InvoiceRegistrationNumber) && !InvoiceRegistrationNumberPattern.IsMatch(document.InvoiceRegistrationNumber))
                return "InvoiceRegistrationNumber must be T followed by 13 digits.";
            var customFields = document.CustomFields ?? Array.Empty<DenshiHozonCustomField>();
            if (MaxCustomFields < customFields.Count) return $"CustomFields must be {MaxCustomFields} items or less.";
            if (customFields.Any(e => e == null || string.IsNullOrWhiteSpace(e.Name) || e.Value == null)) return "each item of CustomFields needs Name and Value.";
            return null;
        }

        /// <summary>金額の文字 (インバリアント・末尾の 0 は付けない)。整数 13 桁・小数 6 桁を超えれば null (丸めない)。</summary>
        internal static string? FormatAmount(decimal amount)
        {
            var text = amount.ToString("0.############################", CultureInfo.InvariantCulture);
            var digits = text.TrimStart('-');
            var dot = digits.IndexOf('.');
            var integerDigits = dot < 0 ? digits.Length : dot;
            var decimalDigits = dot < 0 ? 0 : digits.Length - dot - 1;
            return integerDigits <= 13 && decimalDigits <= 6 ? text : null;
        }

        static string Category(DenshiHozonTransactionDocCategory category) => category switch
        {
            //資料の第 7 版の表記どおり (Received だけ先頭が大文字)
            DenshiHozonTransactionDocCategory.Received => "Received",
            DenshiHozonTransactionDocCategory.Issued => "issued",
            _ => "none",
        };

        static string Category(DenshiHozonSaveCategory category) => category switch
        {
            DenshiHozonSaveCategory.Electronic => "electronic",
            DenshiHozonSaveCategory.Scanned => "scanned",
            _ => "none",
        };

        /// <summary>
        /// json 部。資料の型はどれも文字 (金額も文字)・custom_fields は {name, value} の配列。
        /// 仮定: 値の無い任意の項目は送らない (空の文字も送らない)。日付は yyyy-MM-dd。
        /// </summary>
        internal static JsonObject DocumentJson(DenshiHozonDocument document)
        {
            var json = new JsonObject();
            void Add(string name, string? value)
            {
                if (!string.IsNullOrEmpty(value)) json[name] = value;
            }
            Add("stored_by_name", document.StoredByName);
            Add("received_date", document.ReceivedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Add("counterparty_name", document.CounterpartyName);
            Add("transaction_date", document.TransactionDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Add("amount", document.Amount is { } amount ? FormatAmount(amount) : null);
            Add("currency", document.Currency);
            Add("invoice_registration_number", document.InvoiceRegistrationNumber);
            Add("report_type_name", document.ReportTypeName);
            json["transaction_doc_category"] = Category(document.TransactionDocCategory);
            json["save_category"] = Category(document.SaveCategory);
            Add("label", document.Label);
            Add("slip_number", document.SlipNumber);
            Add("memo", document.Memo);
            if (document.CustomFields is { Count: > 0 } customFields)
                json["custom_fields"] = new JsonArray(customFields.Select(e => (JsonNode)new JsonObject { ["name"] = e.Name, ["value"] = e.Value }).ToArray());
            return json;
        }

        // ---------------------------------------------------------------- 応答

        /// <summary>
        /// 登録の応答 (2xx) の file_id。仮定: 応答の直下の文字 (資料の例は "file_id": "1a2b3c4d-..."。数も受ける)。
        /// JSON のオブジェクトでなければ結果不明の例外。ID が無い・パスの 1 つの要素にできない文字なら null。
        /// </summary>
        internal static string? ReadFileId(RakuRakuResponse response)
        {
            if (!RakuRakuApiSupport.TryReadObject(response, out var root))
                throw RakuRakuApiSupport.Unexpected(Product, "the response of the registration is not a JSON object.", false, response.StatusCode);
            var fileId = RakuRakuApiSupport.GetText(root, "file_id");
            return RakuRakuApiSupport.IsPathSegment(fileId) ? fileId : null;
        }

        /// <summary>
        /// 状態の照会の応答 (2xx か 400)。200 は {"status": "processing" など}、400 で {"status": "expired_or_not_found"} なら期限切れか該当なし。
        /// ほかの 400 はエラー。status が知らない値・読めない本文は想定外の応答 (Unknown。HTML なら ServiceUnavailable)。
        /// </summary>
        internal static DenshiHozonStatusResult ReadStatus(RakuRakuResponse response)
        {
            var hasJson = RakuRakuApiSupport.TryReadObject(response, out var root);
            var status = hasJson ? RakuRakuApiSupport.GetText(root, "status") : null;
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                if (string.Equals(status, "expired_or_not_found", StringComparison.OrdinalIgnoreCase))
                    return new DenshiHozonStatusResult { Status = RakuRakuRequestStatus.Succeeded, FileStatus = DenshiHozonFileStatus.ExpiredOrNotFound };
                throw CreateError(response, true);
            }
            if (!hasJson)
            {
                if (RakuRakuApiSupport.LooksLikeHtml(response))
                    throw new RakuRakuException($"{Product.Name}: an HTML page was returned instead of JSON (the service may be under maintenance).",
                        RakuRakuErrorKind.ServiceUnavailable, response.StatusCode, null);
                throw RakuRakuApiSupport.Unexpected(Product, "the response of the file status is not a JSON object.", true, response.StatusCode);
            }
            DenshiHozonFileStatus fileStatus = status?.ToLowerInvariant() switch
            {
                "processing" => DenshiHozonFileStatus.Processing,
                "processed" => DenshiHozonFileStatus.Processed,
                "timestamp_failed" => DenshiHozonFileStatus.TimestampFailed,
                "metadata_failed" => DenshiHozonFileStatus.MetadataFailed,
                "system_error" => DenshiHozonFileStatus.SystemError,
                _ => throw RakuRakuApiSupport.Unexpected(Product, "the response of the file status has an unexpected status.", true, response.StatusCode),
            };
            return new DenshiHozonStatusResult { Status = RakuRakuRequestStatus.Succeeded, FileStatus = fileStatus };
        }

        // ---------------------------------------------------------------- エラー

        /// <summary>
        /// 2xx でない応答 → 例外。種類は HTTP のステータス。ただし 403 は認証の失敗 (資料: API トークンが無効)。
        /// 400 の本文の messages は文字でも文字の配列でも読む (資料の表は文字・例は配列)。
        /// </summary>
        internal static RakuRakuException CreateError(RakuRakuResponse response, bool isRead)
        {
            var messages = new List<string>();
            if (RakuRakuApiSupport.TryReadObject(response, out var root))
            {
                foreach (var name in new[] { "messages", "message" })
                {
                    if (!root.TryGetProperty(name, out var value)) continue;
                    if (value.ValueKind == JsonValueKind.String) RakuRakuApiSupport.AddServiceMessage(messages, value.GetString());
                    else if (value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in value.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.String) RakuRakuApiSupport.AddServiceMessage(messages, item.GetString());
                        }
                    }
                }
            }
            var kind = response.Status == 403 ? RakuRakuErrorKind.Authentication : RakuRakuApiSupport.KindOf(response.Status, isRead);
            return RakuRakuApiSupport.CreateError(Product, response.Status, kind, null, messages);
        }
    }
}
