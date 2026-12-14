using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽電子保存の API の操作 (データソースの口ではない。サーバーの処理から呼ぶ):
    /// <list type="bullet">
    /// <item><see cref="RegisterReportAsync"/> (帳票登録 API。タイムスタンプを付けて帳票管理へ。付けられなければ外部取込に入る) → file_id</item>
    /// <item><see cref="RegisterPreReportAsync"/> (外部取込ファイル登録 API。外部取込へ) → file_id</item>
    /// <item><see cref="GetStatusAsync"/> (ファイル登録ステータスチェック API。照会できるのは登録から 3 日)</item>
    /// </list>
    /// 失敗は例外にせず結果で返す (送る前の確かめで断ったもの・楽楽電子保存のエラー・通信の失敗)。登録は送り直さない
    /// (送った後に応答を受け取れない・5xx なら <see cref="RakuRakuRequestStatus.Unknown"/>。楽楽電子保存の画面で確かめてから登録し直す)。
    /// 照会は読み出しとして、混み合い・通信の失敗をやり直す。
    /// 同じ Url と API トークンへの要求は 1 つずつ送り (前の応答を受け取ってから次を送る。照会も含む)、要求数の制御も共有する (楽楽電子保存の上限は毎分 60)。
    /// 1 つを使い回してよい (スレッドセーフ。並行に呼ばれたら順に送る)。
    /// </summary>
    public sealed class DenshiHozonOperations
    {
        static readonly RakuRakuProduct Product = DenshiHozonApi.Product;

        readonly RakuRakuApiClient _client;

        /// <exception cref="RakuRakuException">設定の誤り (NotSupported)。</exception>
        public DenshiHozonOperations(DenshiHozonSettings settings)
            : this(settings, null, null)
        {
        }

        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        /// <param name="limiter">要求数の制御を差し替えるとき (テスト)。null なら Url と API トークンで共有するもの。</param>
        internal DenshiHozonOperations(DenshiHozonSettings settings, HttpMessageHandler? handler, HanbaiRateLimiter? limiter)
        {
            ArgumentNullException.ThrowIfNull(settings);
            _client = new RakuRakuApiClient(settings, DenshiHozonApi.CreateError, handler, limiter);
        }

        //テストで待ち時間を無くすための差し替え口
        internal Func<TimeSpan, Task> Delay
        {
            get => _client.Delay;
            set => _client.Delay = value;
        }

        internal HanbaiRateLimiter Limiter => _client.Limiter;

        /// <summary>
        /// ファイルを帳票として登録する (帳票登録 API。multipart の file 部と json 部)。受領日・取引先名・取引書類区分・保存区分が必須。
        /// 受け付けまで (タイムスタンプを付けて保存できたかは <see cref="GetStatusAsync"/>)。要求の全体が 4 MB を超えるなら送らない。
        /// </summary>
        public Task<DenshiHozonRegisterResult> RegisterReportAsync(DenshiHozonDocument document, CancellationToken cancellationToken = default)
            => RegisterAsync(DenshiHozonApi.ReportsPath, document, true, cancellationToken);

        /// <summary>
        /// ファイルを外部取込に登録する (外部取込ファイル登録 API)。受領日・取引先名は任意 (取引書類区分・保存区分は必須)。
        /// 受け付けまで (保存できたかは <see cref="GetStatusAsync"/>)。要求の全体が 4 MB を超えるなら送らない。
        /// </summary>
        public Task<DenshiHozonRegisterResult> RegisterPreReportAsync(DenshiHozonDocument document, CancellationToken cancellationToken = default)
            => RegisterAsync(DenshiHozonApi.PreReportsPath, document, false, cancellationToken);

        /// <summary>
        /// 登録の処理状況を読む (ファイル登録ステータスチェック API)。照会の期限 (3 日) 切れ・該当なしは Succeeded で
        /// <see cref="DenshiHozonFileStatus.ExpiredOrNotFound"/> (登録されていないとは限らない)。読み出しなので、混み合い・通信の失敗はやり直す。
        /// </summary>
        /// <param name="fileId">登録が返した file_id。</param>
        public async Task<DenshiHozonStatusResult> GetStatusAsync(string fileId, CancellationToken cancellationToken = default)
        {
            if (!RakuRakuApiSupport.IsPathSegment(fileId))
                return RakuRakuApiSupport.Invalid<DenshiHozonStatusResult>(Product, "FileId must be the file_id returned by the registration.");
            try
            {
                var response = await _client.GetAsync(DenshiHozonApi.StatusPath(fileId), e => e == HttpStatusCode.BadRequest, cancellationToken);
                return DenshiHozonApi.ReadStatus(response);
            }
            catch (RakuRakuException e)
            {
                return RakuRakuApiSupport.FromException<DenshiHozonStatusResult>(e);
            }
        }

        async Task<DenshiHozonRegisterResult> RegisterAsync(string path, DenshiHozonDocument document, bool isReport, CancellationToken cancellationToken)
        {
            if (DenshiHozonApi.CheckDocument(document, isReport) is { } invalid) return RakuRakuApiSupport.Invalid<DenshiHozonRegisterResult>(Product, invalid);

            //要求の全体の大きさを送る前に確かめるため、本文を 1 度組み立ててバイト列にする (書き込みは送り直さないので、送るのもこの 1 回)
            byte[] body;
            string contentType;
            using (var content = new MultipartFormDataContent())
            {
                var filePart = new ByteArrayContent(document.Content);
                filePart.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                content.Add(filePart, "file", document.FileName);
                //資料: json 部の Content-Type は "application/json"
                var jsonPart = new ByteArrayContent(Encoding.UTF8.GetBytes(HanbaiClient.ToJsonText(DenshiHozonApi.DocumentJson(document))));
                jsonPart.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                content.Add(jsonPart, "json");
                body = await content.ReadAsByteArrayAsync(cancellationToken);
                contentType = content.Headers.ContentType!.ToString();
            }
            if (DenshiHozonApi.MaxRequestBytes < body.Length)
                return RakuRakuApiSupport.Invalid<DenshiHozonRegisterResult>(Product,
                    $"the request (the file and the items) is larger than {RakuRakuApiSupport.FormatBytes(DenshiHozonApi.MaxRequestBytes)}. Make the file smaller.");

            try
            {
                var response = await _client.PostAsync(path, () =>
                {
                    var content = new ByteArrayContent(body);
                    content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
                    return content;
                }, cancellationToken);
                var fileId = DenshiHozonApi.ReadFileId(response);
                if (fileId == null)
                    return RakuRakuApiSupport.Unknown<DenshiHozonRegisterResult>(Product, "the registration was accepted but no usable file_id was returned.");
                return new DenshiHozonRegisterResult { Status = RakuRakuRequestStatus.Succeeded, FileId = fileId };
            }
            catch (RakuRakuException e)
            {
                return RakuRakuApiSupport.FromException<DenshiHozonRegisterResult>(e);
            }
        }
    }
}
