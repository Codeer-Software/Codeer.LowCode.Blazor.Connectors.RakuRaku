using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽精算・楽楽請求・楽楽電子保存の操作で共通の、確かめ・応答の読み方・エラーと結果の作り方。</summary>
    static class RakuRakuApiSupport
    {
        const int MaxServiceMessages = 20;
        const int MaxServiceMessageLength = 500;

        /// <summary>結果不明の文言の後ろに付ける。</summary>
        internal static string UnknownSuffix(RakuRakuProduct product)
            => $" Whether it was processed is unknown. Check in {product.Name} before sending it again.";

        // ---------------------------------------------------------------- 送る前の確かめ

        /// <summary>
        /// パスに入れる ID 1 つ (英数字と - _ . の 1～100 文字。"." と ".." は不可)。サービスが返した ID をそのまま照会に使うので、文字の種類はこれ以上絞らない
        /// (先頭の 0 も保つ)。/・\・?・#・% などパスやクエリを変える文字は入れさせない。
        /// </summary>
        internal static bool IsPathSegment(string? text)
            => !string.IsNullOrEmpty(text) && text.Length <= 100 && text is not ("." or "..") && text.All(e => char.IsAsciiLetterOrDigit(e) || e is '-' or '_' or '.');

        internal static bool IsDigits(string? text) => !string.IsNullOrEmpty(text) && text.Length <= 18 && text.All(char.IsAsciiDigit);

        /// <summary>パスの最後が api/v1 (Url に API のパスまで書いた)。</summary>
        internal static bool EndsWithApiV1(string[] segments)
            => 2 <= segments.Length && string.Equals(segments[^2], "api", StringComparison.OrdinalIgnoreCase) && string.Equals(segments[^1], "v1", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 送るファイル名 (フォルダ・制御文字・引用符を含まない・拡張子が extensions のどれか (大文字小文字は区別しない)・maxLength 文字まで)。誤りなら文言。
        /// </summary>
        internal static string? CheckFileName(string? fileName, IReadOnlyCollection<string> extensions, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(new[] { '/', '\\', '"' }) >= 0 || fileName.Any(char.IsControl) || fileName != fileName.Trim() ||
                fileName is "." or "..")
                return "the file name must be a name without a folder.";
            if (maxLength < fileName.Length) return $"the file name must be {maxLength.ToString(CultureInfo.InvariantCulture)} characters or less.";
            var extension = Path.GetExtension(fileName).TrimStart('.');
            if (extension.Length == 0 || !extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                return "the file name must end with " + string.Join(", ", extensions.Select(e => "." + e)) + ".";
            return null;
        }

        /// <summary>MS932 の CSV の中身の確かめ (空でない・maxBytes 以下・UTF-8 の BOM が無い・MS932 として読める)。誤りなら文言。</summary>
        internal static string? CheckMs932Csv(byte[]? content, int maxBytes)
        {
            if (content == null || content.Length == 0) return "the CSV is empty.";
            if (maxBytes < content.Length) return $"the CSV is larger than {FormatBytes(maxBytes)}. Split the file.";
            if (content.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
                return "the CSV starts with the byte order mark of UTF-8. Write the CSV in MS932 (RakuRakuCsv.ToMs932).";
            if (!RakuRakuCsv.IsMs932(content)) return "the CSV is not valid MS932 (Shift_JIS). Write the CSV in MS932 (RakuRakuCsv.ToMs932).";
            return null;
        }

        /// <summary>大きさの上限の文言 (10 進の MB。上限は 1,000,000 バイトを 1 MB として決めている)。</summary>
        internal static string FormatBytes(int bytes)
            => bytes % 1_000_000 == 0 ? (bytes / 1_000_000).ToString(CultureInfo.InvariantCulture) + " MB" : bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes";

        // ---------------------------------------------------------------- 応答

        /// <summary>本文を JSON のオブジェクトとして読む。読めない・オブジェクトでなければ false。</summary>
        internal static bool TryReadObject(RakuRakuResponse response, out JsonElement root)
        {
            root = default;
            try
            {
                using var json = JsonDocument.Parse(response.Text);
                if (json.RootElement.ValueKind != JsonValueKind.Object) return false;
                root = json.RootElement.Clone();
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>本文が HTML に見える (メンテナンス中の画面など)。</summary>
        internal static bool LooksLikeHtml(RakuRakuResponse response)
            => string.Equals(response.MediaType, "text/html", StringComparison.OrdinalIgnoreCase) || response.Text.TrimStart().StartsWith('<');

        /// <summary>文字か数の値 (無ければ null)。</summary>
        internal static string? GetText(JsonElement element, string name) => HanbaiApi.GetString(element, name);

        /// <summary>
        /// 0 以上の件数 (数か数字の文字)。無い (null も) なら null。あるのに件数でなければ例外 (想定外の応答)。
        /// </summary>
        internal static int? GetCount(JsonElement element, string name, Func<RakuRakuException> unexpected)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
            var text = value.ValueKind switch
            {
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.String => value.GetString(),
                _ => null,
            };
            return text != null && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : throw unexpected();
        }

        /// <summary>サービスのメッセージを集める (数と長さを切り詰める)。</summary>
        internal static void AddServiceMessage(List<string> messages, string? message)
        {
            if (string.IsNullOrWhiteSpace(message) || MaxServiceMessages <= messages.Count) return;
            message = message.Trim();
            messages.Add(message.Length <= MaxServiceMessageLength ? message : message[..MaxServiceMessageLength] + "...");
        }

        // ---------------------------------------------------------------- エラー

        /// <summary>HTTP のステータス → 失敗の種類 (楽楽販売と同じ分け方。409 は衝突)。</summary>
        internal static RakuRakuErrorKind KindOf(int status, bool isRead) => status switch
        {
            401 => RakuRakuErrorKind.Authentication,
            402 or 403 => RakuRakuErrorKind.Forbidden,
            404 => RakuRakuErrorKind.NotFound,
            409 => RakuRakuErrorKind.Conflict,
            429 => RakuRakuErrorKind.ServiceUnavailable,
            _ when 500 <= status => isRead ? RakuRakuErrorKind.ServiceUnavailable : RakuRakuErrorKind.WriteResultUnknown,
            _ when 400 <= status => RakuRakuErrorKind.InvalidRequest,
            _ when 300 <= status => isRead ? RakuRakuErrorKind.Unknown : RakuRakuErrorKind.WriteResultUnknown,
            _ => RakuRakuErrorKind.Unknown,
        };

        /// <summary>
        /// エラーの応答の例外。文言は製品名・HTTP のステータス・エラーコードだけ (サービスのメッセージは ServiceMessages に分けて持つ)。
        /// </summary>
        internal static RakuRakuException CreateError(RakuRakuProduct product, int status, RakuRakuErrorKind kind, string? errorCode, List<string> messages, string? note = null)
        {
            var text = new StringBuilder(product.Name).Append(": ").Append(note ?? "the service returned an error");
            text.Append(" (HTTP ").Append(status.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(errorCode) && IsShowableCode(errorCode)) text.Append(", code ").Append(errorCode);
            text.Append(").");
            if (messages.Count != 0) text.Append(" The messages of the service are in ServiceMessages.");
            if (kind == RakuRakuErrorKind.WriteResultUnknown) text.Append(UnknownSuffix(product));
            if (300 <= status && status < 400) text.Append(" Redirects are not followed.");
            return new RakuRakuException(text.ToString(), kind, (HttpStatusCode)status, errorCode) { ServiceMessages = messages };
        }

        //エラーコードは英数字と _ - の短いものだけ文言に出す (値が紛れ込んだ応答を文言に写さない)
        static bool IsShowableCode(string code) => code.Length <= 40 && code.All(e => char.IsAsciiLetterOrDigit(e) || e is '_' or '-');

        /// <summary>想定外の応答 (2xx だが読めない・形が違う)。読み出しは Unknown、書き込みは結果不明。</summary>
        internal static RakuRakuException Unexpected(RakuRakuProduct product, string what, bool isRead, HttpStatusCode? statusCode = null)
            => new(product.Name + ": " + what + (isRead ? string.Empty : UnknownSuffix(product)),
                isRead ? RakuRakuErrorKind.Unknown : RakuRakuErrorKind.WriteResultUnknown, statusCode, null);

        // ---------------------------------------------------------------- 結果

        internal static T Invalid<T>(RakuRakuProduct product, string message, RakuRakuErrorKind kind = RakuRakuErrorKind.InvalidRequest) where T : RakuRakuOperationResult, new()
            => new() { Status = RakuRakuRequestStatus.Failed, ErrorKind = kind, Message = product.Name + ": " + message };

        internal static T Unknown<T>(RakuRakuProduct product, string message) where T : RakuRakuOperationResult, new()
            => new() { Status = RakuRakuRequestStatus.Unknown, ErrorKind = RakuRakuErrorKind.WriteResultUnknown, Message = product.Name + ": " + message + UnknownSuffix(product) };

        /// <summary>例外 → 結果 (結果不明の種類なら Unknown、ほかは Failed)。</summary>
        internal static T FromException<T>(RakuRakuException e) where T : RakuRakuOperationResult, new()
            => new()
            {
                Status = e.Kind == RakuRakuErrorKind.WriteResultUnknown ? RakuRakuRequestStatus.Unknown : RakuRakuRequestStatus.Failed,
                ErrorKind = e.Kind,
                Message = e.Message,
                ServiceMessages = e.ServiceMessages,
            };

        // ---------------------------------------------------------------- 取込の結末

        /// <summary>
        /// 取込の照会の状態と件数 → 結末。finished = 終わった、normal = 正常に終わった (強制終了・異常終了でない)。
        /// 終わったのに件数が無い・合計が期待する件数と違う・0 件ずつ (期待する件数が 0 でない) は NeedsReview。
        /// </summary>
        internal static RakuRakuImportOutcome DecideOutcome(bool finished, bool normal, int? success, int? failure, int? expected)
        {
            if (!finished) return RakuRakuImportOutcome.InProgress;
            if (success == null || failure == null) return RakuRakuImportOutcome.NeedsReview;
            if (expected != null && success.Value + (long)failure.Value != expected.Value) return RakuRakuImportOutcome.NeedsReview;
            if (success == 0 && failure == 0) return expected == 0 && normal ? RakuRakuImportOutcome.Succeeded : RakuRakuImportOutcome.NeedsReview;
            if (!normal)
                return success == 0 ? RakuRakuImportOutcome.Failed : RakuRakuImportOutcome.NeedsReview;
            if (failure == 0) return RakuRakuImportOutcome.Succeeded;
            return success == 0 ? RakuRakuImportOutcome.Failed : RakuRakuImportOutcome.PartiallySucceeded;
        }
    }
}
