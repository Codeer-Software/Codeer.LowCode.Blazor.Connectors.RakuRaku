using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽請求の API (マスタの取込とその状況) の要求の形と応答の読み方。
    /// <para>
    /// <b>この型の中身は、楽楽請求の公開の資料 (API 連携オプションのマスタの仕様・取込のファイルの大きさの FAQ) から決めたもので、実物の楽楽請求で確かめたものではない。</b>
    /// 資料から決まらない点は形を 1 つ決めてここに閉じ込めてある (各メンバーの doc の「仮定」)。実物で違いが分かったら、こことモックを直す。
    /// 形を変えて送り直すことはしない。仕訳 (計上・支払) の操作とマスタの削除は、資料の本文と実行例でパス・メソッドが食い違っているので作っていない。
    /// </para>
    /// </summary>
    static class SeikyuApi
    {
        internal static readonly RakuRakuProduct Product = RakuRakuProduct.Seikyu;

        internal const string MasterImportPath = "api/v1/masters/import";

        internal static string MasterImportStatusPath(long masterImportJobId) => "api/v1/masters/import/" + masterImportJobId.ToString(CultureInfo.InvariantCulture);

        /// <summary>CSV の大きさの上限 (資料: 10 MB。1 MB = 1,000,000 バイトとして小さい方に倒す)。</summary>
        internal const int MaxCsvBytes = 10_000_000;

        // ---------------------------------------------------------------- 要求

        /// <summary>取込の中身の確かめ。誤りなら (種類, 文言)。</summary>
        internal static (RakuRakuErrorKind Kind, string Message)? CheckMasterImport(SeikyuMasterImportRequest? request)
        {
            if (request == null) return (RakuRakuErrorKind.InvalidRequest, "the request is required.");
            if (!Enum.IsDefined(request.MasterType)) return (RakuRakuErrorKind.InvalidRequest, "MasterType is not a master of RakuRaku Seikyu.");
            if (request.MasterType == SeikyuMasterType.GenericMaster)
                return (RakuRakuErrorKind.NotSupported, "importing the generic master is not supported by this library (the name of the item for the generic master name is not settled in the documents).");
            if (request.SendPasswordMail && request.MasterType != SeikyuMasterType.Employee)
                return (RakuRakuErrorKind.InvalidRequest, "SendPasswordMail can be used only for the employee master.");
            if (RakuRakuApiSupport.CheckFileName(request.FileName, new[] { "csv" }, 200) is { } invalidName) return (RakuRakuErrorKind.InvalidRequest, invalidName);
            if (RakuRakuApiSupport.CheckMs932Csv(request.Content, MaxCsvBytes) is { } invalidContent) return (RakuRakuErrorKind.InvalidRequest, invalidContent);
            return null;
        }

        /// <summary>
        /// 取込の data 部 (UTF-8 の JSON)。資料の型: type は整数・isSkippedFirstLine と isSendPasswordMail は真偽値。isSendPasswordMail は社員のときだけ送る (社員では必須)。
        /// </summary>
        internal static JsonObject MasterImportJson(SeikyuMasterImportRequest request)
        {
            var json = new JsonObject
            {
                ["type"] = (int)request.MasterType,
                ["isSkippedFirstLine"] = request.SkipFirstLine,
            };
            if (request.MasterType == SeikyuMasterType.Employee) json["isSendPasswordMail"] = request.SendPasswordMail;
            return json;
        }

        // ---------------------------------------------------------------- 応答

        /// <summary>
        /// JSON の応答 (2xx) を読む。オブジェクトでなければ、読み出しなら Unknown (HTML なら ServiceUnavailable)、取込なら結果不明。
        /// 仮定: 成功の応答は成否の項目を持たない (資料の例は {"masterImportJobId": 1} だけ)。
        /// </summary>
        internal static JsonElement ReadJson(RakuRakuResponse response, bool isRead)
        {
            if (RakuRakuApiSupport.TryReadObject(response, out var root)) return root;
            if (isRead && RakuRakuApiSupport.LooksLikeHtml(response))
                throw new RakuRakuException($"{Product.Name}: an HTML page was returned instead of JSON (the service may be under maintenance).",
                    RakuRakuErrorKind.ServiceUnavailable, response.StatusCode, null);
            throw RakuRakuApiSupport.Unexpected(Product, "the response is not a JSON object.", isRead, response.StatusCode);
        }

        /// <summary>取込の応答の ID。仮定: 応答の直下の masterImportJobId (資料: 整数)。数字の文字も受ける。1 以上の整数でなければ null。</summary>
        internal static long? ReadJobId(JsonElement root)
        {
            var text = RakuRakuApiSupport.GetText(root, "masterImportJobId");
            return RakuRakuApiSupport.IsDigits(text) && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && 0 < id ? id : null;
        }

        /// <summary>
        /// 状況の応答。仮定: 項目は応答の直下 (status は 1～4 の整数・successCount と errorCount は整数・startedAt と finishedAt は文字)。
        /// status が知らない値・件数が件数でなければ想定外の応答 (Unknown)。
        /// </summary>
        internal static SeikyuMasterImportStatusResult ReadStatus(JsonElement root, int? expectedRecordCount)
        {
            RakuRakuException Unexpected() => RakuRakuApiSupport.Unexpected(Product, "the response of the master import status has an unexpected form.", true);
            var stateValue = RakuRakuApiSupport.GetCount(root, "status", Unexpected) ?? throw Unexpected();
            if (stateValue is < 1 or > 4) throw Unexpected();
            var state = (SeikyuImportState)stateValue;
            var success = RakuRakuApiSupport.GetCount(root, "successCount", Unexpected);
            var errors = RakuRakuApiSupport.GetCount(root, "errorCount", Unexpected);
            return new SeikyuMasterImportStatusResult
            {
                Status = RakuRakuRequestStatus.Succeeded,
                State = state,
                SuccessCount = success,
                ErrorCount = errors,
                StartedAt = RakuRakuApiSupport.GetText(root, "startedAt"),
                FinishedAt = RakuRakuApiSupport.GetText(root, "finishedAt"),
                Outcome = RakuRakuApiSupport.DecideOutcome(state is SeikyuImportState.Succeeded or SeikyuImportState.Failed, state == SeikyuImportState.Succeeded,
                    success, errors, expectedRecordCount),
            };
        }

        // ---------------------------------------------------------------- エラー

        /// <summary>
        /// 2xx でない応答 → 例外。種類は HTTP のステータス (401 は認証・403 は未契約か IP の制限・503 はメンテナンス中も含む)。
        /// 本文: 400 は {"errors": [{"name": ..., "msg": ...}]}、403 は {"code": "FORBIDDEN_ACCESS"} など (資料)。読めればメッセージと code を拾う。
        /// </summary>
        internal static RakuRakuException CreateError(RakuRakuResponse response, bool isRead)
        {
            var messages = new List<string>();
            string? errorCode = null;
            if (RakuRakuApiSupport.TryReadObject(response, out var root))
            {
                errorCode = RakuRakuApiSupport.GetText(root, "code");
                RakuRakuApiSupport.AddServiceMessage(messages, RakuRakuApiSupport.GetText(root, "msg") ?? RakuRakuApiSupport.GetText(root, "message"));
                if (root.TryGetProperty("errors", out var errors))
                {
                    var items = errors.ValueKind == JsonValueKind.Array ? errors.EnumerateArray().ToList() : new List<JsonElement> { errors };
                    foreach (var item in items)
                    {
                        if (item.ValueKind == JsonValueKind.String) RakuRakuApiSupport.AddServiceMessage(messages, item.GetString());
                        if (item.ValueKind != JsonValueKind.Object) continue;
                        var msg = RakuRakuApiSupport.GetText(item, "msg") ?? RakuRakuApiSupport.GetText(item, "message");
                        var name = RakuRakuApiSupport.GetText(item, "name");
                        RakuRakuApiSupport.AddServiceMessage(messages, string.IsNullOrEmpty(name) ? msg : name + ": " + msg);
                    }
                }
            }
            return RakuRakuApiSupport.CreateError(Product, response.Status, RakuRakuApiSupport.KindOf(response.Status, isRead), errorCode, messages);
        }
    }
}
