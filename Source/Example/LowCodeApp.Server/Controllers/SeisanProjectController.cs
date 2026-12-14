using Codeer.LowCode.Blazor;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Repository;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Match;
using LowCodeApp.Server.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LowCodeApp.Server.Controllers
{
    /// <summary>
    /// 受注 (案件) を楽楽精算のプロジェクト マスタへ登録する見本 (受注の詳細画面のボタンのスクリプトから WebApiService で呼ぶ)。
    /// 受注番号をプロジェクトコード、件名をプロジェクト名にした 1 行の CSV で、楽楽精算に CSV 取込を予約し、その状況を照会する。
    /// 受注はログインしているユーザーの権限で読む (読めない受注は送らない)。
    /// 楽楽精算の設定は設定のセクション RakuRakuSeisan (Url・ApiToken) から読む。API トークンは appsettings に書かず、環境変数 RakuRakuSeisan__Url・RakuRakuSeisan__ApiToken で渡す。
    /// 予約の処理 ID は保存しない (画面を開いている間の照会だけ。予約の記録・後で照会するワーカーはアプリが作る)。
    /// 応答はいつも 200 で、status (Succeeded / Failed / Unknown)・processId・message の JSON。message は画面にそのまま出す文。
    /// </summary>
    [Authorize, AutoValidateAntiforgeryToken]
    [ApiController]
    public class SeisanProjectController : ControllerBase, IAsyncDisposable
    {
        const string OrderModule = "Order";

        readonly DataService _dataService;
        readonly IConfiguration _configuration;
        readonly ILogger<SeisanProjectController> _logger;

        public SeisanProjectController(DataService dataService, IConfiguration configuration, ILogger<SeisanProjectController> logger)
        {
            _dataService = dataService;
            _configuration = configuration;
            _logger = logger;
        }

        [NonAction]
        public async ValueTask DisposeAsync()
            => await _dataService.DisposeAsync();

        public sealed class ReserveRequest
        {
            public string? Id { get; set; }
        }

        [HttpPost("api/rakuraku/seisan/project/reserve")]
        public async Task<IActionResult> ReserveAsync(ReserveRequest request)
        {
            var order = await FindOrderAsync(request.Id);
            if (order == null) return Reply(RakuRakuRequestStatus.Failed, "受注を読めませんでした。保存してから登録してください。");
            var code = Text(order, "OrderNo");
            if (string.IsNullOrWhiteSpace(code)) return Reply(RakuRakuRequestStatus.Failed, "受注番号が無いので登録できません (受注番号をプロジェクトコードにします)。");

            var seisan = CreateOperations(out var settingsError);
            if (seisan == null) return Reply(RakuRakuRequestStatus.Failed, settingsError);

            //列は楽楽精算のプロジェクト マスタの CSV のテンプレートに合わせる (ここでは見本としてコードと名前の 2 列)
            byte[] content;
            try
            {
                content = RakuRakuCsv.ToMs932(new List<string?[]>
                {
                    new[] { "プロジェクトコード", "プロジェクト名" },
                    new[] { code, Text(order, "Title") },
                });
            }
            catch (RakuRakuException)
            {
                return Reply(RakuRakuRequestStatus.Failed, "受注番号か件名に、楽楽精算の CSV (MS932) にできない文字があります。");
            }

            var result = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest
            {
                MasterType = SeisanMasterType.Project,
                OnDuplicate = SeisanDuplicateAction.Update,
                FileName = "project.csv",
                Content = content,
            }, HttpContext.RequestAborted);
            switch (result.Status)
            {
                case RakuRakuRequestStatus.Succeeded:
                    return Reply(result.Status, $"楽楽精算にプロジェクト {code} の取込を予約しました (処理 ID {result.ProcessId})。「取込の状況を見る」で結果を確かめてください。", result.ProcessId);
                case RakuRakuRequestStatus.Unknown:
                    //送り直さない: 受け付けられていれば二重に取り込む
                    _logger.LogWarning("RakuRaku Seisan: the result of the reservation is unknown. {Message}", result.Message);
                    return Reply(result.Status, "楽楽精算に予約を送りましたが、結果を受け取れませんでした。予約されたかは分かりません。" +
                        "二重に取り込まないよう、楽楽精算の画面で取込の状況を確かめてから、必要なら登録し直してください。");
                default:
                    _logger.LogWarning("RakuRaku Seisan: the reservation failed. {Message}", result.Message);
                    return Reply(result.Status, "楽楽精算に予約できませんでした (取込は予約されていません)。" + Detail(result));
            }
        }

        [HttpGet("api/rakuraku/seisan/project/status/{processId}")]
        public async Task<IActionResult> GetStatusAsync(string processId)
        {
            var seisan = CreateOperations(out var settingsError);
            if (seisan == null) return Reply(RakuRakuRequestStatus.Failed, settingsError);

            //取り込ませたのは 1 行 (見出しを除く)
            var result = await seisan.GetMasterImportStatusAsync(processId, expectedRecordCount: 1, HttpContext.RequestAborted);
            if (!result.IsSucceeded)
            {
                _logger.LogWarning("RakuRaku Seisan: the status of the import could not be read. {Message}", result.Message);
                return Reply(result.Status, "楽楽精算の取込の状況を読めませんでした。時間を置いてもう一度見てください。" + Detail(result), processId);
            }
            var counts = $" (取り込めた件数 {Count(result.SuccessCount)}・取り込めなかった件数 {Count(result.FailureCount)})";
            var message = result.Outcome switch
            {
                RakuRakuImportOutcome.InProgress => (result.State == SeisanImportState.Active ? "取込中です。" : "取込待ちです。") + "時間を置いてもう一度見てください。",
                RakuRakuImportOutcome.Succeeded => "取込が完了しました" + counts + "。",
                RakuRakuImportOutcome.Failed => "取り込めませんでした" + counts + "。楽楽精算の画面の取込のログで原因を確かめてください。",
                RakuRakuImportOutcome.PartiallySucceeded => "一部を取り込めませんでした" + counts + "。楽楽精算の画面の取込のログで確かめてください。",
                _ => "取込の結果を言い切れません" + counts + "。一部が取り込まれていることがあるので、楽楽精算の画面で確かめてください。",
            };
            return Reply(result.Status, message, processId);
        }

        //楽楽精算の設定 (Url・ApiToken) が無い・誤っていれば null (文言は settingsError)
        SeisanOperations? CreateOperations(out string settingsError)
        {
            settingsError = string.Empty;
            var section = _configuration.GetSection("RakuRakuSeisan");
            var url = section["Url"];
            var apiToken = section["ApiToken"];
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(apiToken))
            {
                settingsError = "楽楽精算の設定がありません (環境変数 RakuRakuSeisan__Url と RakuRakuSeisan__ApiToken)。";
                return null;
            }
            try
            {
                return new SeisanOperations(new SeisanSettings { Url = url, ApiToken = apiToken });
            }
            catch (RakuRakuException e)
            {
                _logger.LogWarning("RakuRaku Seisan: the settings are invalid. {Message}", e.Message);
                settingsError = "楽楽精算の設定 (RakuRakuSeisan の Url・ApiToken) が誤っています。";
                return null;
            }
        }

        async Task<ModuleData?> FindOrderAsync(string? id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                var condition = new SearchCondition
                {
                    ModuleName = OrderModule,
                    Condition = new FieldValueMatchCondition { SearchTargetVariable = "Id.Value", Value = new StringValue { Value = id } },
                };
                return (await _dataService.ModuleDataIO.GetListAsync(condition, 0)).Items.FirstOrDefault();
            }
            catch (LowCodeAccessDeniedException)
            {
                return null;
            }
        }

        static string? Text(ModuleData data, string field)
            => data.Fields.TryGetValue(field, out var value) ? (value as TextFieldData)?.Value : null;

        static string Count(int? value) => value?.ToString() ?? "不明";

        //失敗の理由 (ログ用の文。API トークン・ホスト名は入らない) と、楽楽精算が返した入力チェックの指摘
        static string Detail(RakuRakuOperationResult result)
        {
            var detail = $" 理由: {result.ErrorKind} {result.Message}";
            if (result.ServiceMessages.Count != 0) detail += " 楽楽精算の指摘: " + string.Join(" / ", result.ServiceMessages);
            return detail;
        }

        //null の項目は応答から落ちる (JsonIgnoreCondition.WhenWritingNull) ので、画面が読む項目は空の文字にする
        IActionResult Reply(RakuRakuRequestStatus status, string message, string? processId = null)
            => Ok(new { status = status.ToString(), processId = processId ?? string.Empty, message });
    }
}
