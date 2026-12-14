using System.Net.Http.Headers;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算の API の操作 (データソースの口ではない。サーバーの処理から呼ぶ):
    /// <list type="bullet">
    /// <item><see cref="ReserveMasterImportAsync"/> (CSV 取込 API) → 処理 ID → <see cref="GetMasterImportStatusAsync"/> (CSV 取込状況確認 API) → 状況・件数・結末</item>
    /// <item><see cref="GetGeneratedFileAsync"/> (自動ファイル出力の取得 API。仕訳データなどの自動出力の最新のファイル)</item>
    /// </list>
    /// 失敗は例外にせず結果で返す (送る前の確かめで断ったもの・楽楽精算のエラー・メンテナンス中・通信の失敗)。予約は送り直さない
    /// (送った後に応答を受け取れなければ <see cref="RakuRakuRequestStatus.Unknown"/>。予約が通ったかは楽楽精算の画面で確かめてから予約し直す)。
    /// 照会・取得は読み出しとして、混み合い・通信の失敗をやり直す。メンテナンス中 (HTTP 200 で返るメンテナンスの画面) は成功にしない。
    /// 要求数の制御は同じ Url と API トークンの操作で共有する (楽楽精算の上限は 1 アカウントにつき毎分 20)。
    /// 1 つを使い回してよい (スレッドセーフ)。
    /// </summary>
    public sealed class SeisanOperations
    {
        static readonly RakuRakuProduct Product = SeisanApi.Product;

        readonly RakuRakuApiClient _client;

        /// <exception cref="RakuRakuException">設定の誤り (NotSupported)。</exception>
        public SeisanOperations(SeisanSettings settings)
            : this(settings, null, null)
        {
        }

        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        /// <param name="limiter">要求数の制御を差し替えるとき (テスト)。null なら Url と API トークンで共有するもの。</param>
        internal SeisanOperations(SeisanSettings settings, HttpMessageHandler? handler, HanbaiRateLimiter? limiter)
        {
            ArgumentNullException.ThrowIfNull(settings);
            _client = new RakuRakuApiClient(settings, SeisanApi.CreateError, handler, limiter);
        }

        //テストで待ち時間を無くすための差し替え口
        internal Func<TimeSpan, Task> Delay
        {
            get => _client.Delay;
            set => _client.Delay = value;
        }

        internal HanbaiRateLimiter Limiter => _client.Limiter;

        /// <summary>
        /// マスタの CSV の取込を予約する (CSV 取込 API。multipart の json 部と uploadFile 部)。成功なら処理 ID。予約まで (取り込めたかは <see cref="GetMasterImportStatusAsync"/>)。
        /// CSV は 5 MB・50,000 行まで・MS932 で読めること・マスタと設定の組み合わせを送る前に確かめる。
        /// </summary>
        public async Task<SeisanMasterImportResult> ReserveMasterImportAsync(SeisanMasterImportRequest request, CancellationToken cancellationToken = default)
        {
            if (SeisanApi.CheckMasterImport(request) is { } invalid) return RakuRakuApiSupport.Invalid<SeisanMasterImportResult>(Product, invalid);
            var json = Encoding.UTF8.GetBytes(HanbaiClient.ToJsonText(SeisanApi.MasterImportJson(request)));
            try
            {
                var response = await _client.PostAsync(SeisanApi.CsvImportPath, () =>
                {
                    var body = new MultipartFormDataContent();
                    var jsonPart = new ByteArrayContent(json);
                    jsonPart.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
                    body.Add(jsonPart, "json");
                    //資料: ファイルの部の Content-Type は application/octet-stream (中身は MS932 の CSV)
                    var filePart = new ByteArrayContent(request.Content);
                    filePart.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    body.Add(filePart, "uploadFile", request.FileName);
                    return body;
                }, cancellationToken);
                var processId = SeisanApi.ReadProcessId(SeisanApi.ReadJson(response, false));
                if (processId == null)
                    return RakuRakuApiSupport.Unknown<SeisanMasterImportResult>(Product, "the reservation of the CSV import was accepted but no usable process id was returned.");
                return new SeisanMasterImportResult { Status = RakuRakuRequestStatus.Succeeded, ProcessId = processId };
            }
            catch (RakuRakuException e)
            {
                return RakuRakuApiSupport.FromException<SeisanMasterImportResult>(e);
            }
        }

        /// <summary>
        /// 取込の状況を読む (CSV 取込状況確認 API)。読み出しなので、混み合い・通信の失敗はやり直す。
        /// </summary>
        /// <param name="processId">予約が返した処理 ID (そのままの文字)。</param>
        /// <param name="expectedRecordCount">取り込ませた行の数 (分かれば。取り込めた件数と失敗した件数の合計がこれと違えば結末を NeedsReview にする)。</param>
        public async Task<SeisanMasterImportStatusResult> GetMasterImportStatusAsync(string processId, int? expectedRecordCount = null, CancellationToken cancellationToken = default)
        {
            if (!RakuRakuApiSupport.IsPathSegment(processId))
                return RakuRakuApiSupport.Invalid<SeisanMasterImportStatusResult>(Product, "ProcessId must be the process id returned by the reservation.");
            if (expectedRecordCount < 0) return RakuRakuApiSupport.Invalid<SeisanMasterImportStatusResult>(Product, "expectedRecordCount must be 0 or more.");
            try
            {
                var response = await _client.GetAsync(SeisanApi.CsvImportProcessPath(processId), null, cancellationToken);
                return SeisanApi.ReadStatus(SeisanApi.ReadJson(response, true), expectedRecordCount);
            }
            catch (RakuRakuException e)
            {
                return RakuRakuApiSupport.FromException<SeisanMasterImportStatusResult>(e);
            }
        }

        /// <summary>
        /// 自動ファイル出力の設定の最新のファイルを取る (自動ファイル出力の取得 API)。中身はバイト列のまま返す (解析しない)。
        /// 取るだけで、楽楽精算に仕訳を新しく作らせることはない。読み出しなので、混み合い・通信の失敗はやり直す。
        /// </summary>
        /// <param name="fileGenerateId">楽楽精算の自動ファイル出力の設定の ID (数字)。</param>
        public async Task<SeisanGeneratedFileResult> GetGeneratedFileAsync(string fileGenerateId, CancellationToken cancellationToken = default)
        {
            if (!RakuRakuApiSupport.IsDigits(fileGenerateId))
                return RakuRakuApiSupport.Invalid<SeisanGeneratedFileResult>(Product, "FileGenerateId must be the id of an automatic file output setting (digits).");
            try
            {
                return SeisanApi.ReadFile(await _client.GetAsync(SeisanApi.FileGeneratePath(fileGenerateId), null, cancellationToken));
            }
            catch (RakuRakuException e)
            {
                return RakuRakuApiSupport.FromException<SeisanGeneratedFileResult>(e);
            }
        }
    }
}
