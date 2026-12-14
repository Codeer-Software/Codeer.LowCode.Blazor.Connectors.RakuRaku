using System.Net.Http.Headers;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽請求の API の操作 (データソースの口ではない。サーバーの処理から呼ぶ):
    /// <see cref="ReserveMasterImportAsync"/> (マスタインポート API) → 取込の ID → <see cref="GetMasterImportStatusAsync"/> (マスタインポート状況取得 API) → 状況・件数・結末。
    /// 失敗は例外にせず結果で返す (送る前の確かめで断ったもの・楽楽請求のエラー・通信の失敗)。取込は送り直さない
    /// (送った後に応答を受け取れない・5xx なら <see cref="RakuRakuRequestStatus.Unknown"/>。楽楽請求の「マスタインポートログ」で確かめてから送り直す)。
    /// 状況の照会は読み出しとして、混み合い・メンテナンス中 (503)・通信の失敗をやり直す。
    /// 要求数の制御は同じ Url と API トークンの操作で共有する (楽楽請求の上限は 1 アカウントにつき毎分 20)。1 つを使い回してよい (スレッドセーフ)。
    /// 仕訳 (計上・支払) の作成・状況・取得とマスタの削除は、資料の本文と実行例でパス・メソッドが食い違っていて決まらないので、このライブラリには無い。
    /// </summary>
    public sealed class SeikyuOperations
    {
        static readonly RakuRakuProduct Product = SeikyuApi.Product;

        readonly RakuRakuApiClient _client;

        /// <exception cref="RakuRakuException">設定の誤り (NotSupported)。</exception>
        public SeikyuOperations(SeikyuSettings settings)
            : this(settings, null, null)
        {
        }

        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        /// <param name="limiter">要求数の制御を差し替えるとき (テスト)。null なら Url と API トークンで共有するもの。</param>
        internal SeikyuOperations(SeikyuSettings settings, HttpMessageHandler? handler, HanbaiRateLimiter? limiter)
        {
            ArgumentNullException.ThrowIfNull(settings);
            _client = new RakuRakuApiClient(settings, SeikyuApi.CreateError, handler, limiter);
        }

        //テストで待ち時間を無くすための差し替え口
        internal Func<TimeSpan, Task> Delay
        {
            get => _client.Delay;
            set => _client.Delay = value;
        }

        internal HanbaiRateLimiter Limiter => _client.Limiter;

        /// <summary>
        /// マスタの CSV を送って取込を頼む (マスタインポート API。multipart の data 部 (JSON) と file 部 (MS932 の CSV))。成功なら取込の ID。
        /// 受け付けまで (取り込めたかは <see cref="GetMasterImportStatusAsync"/>)。CSV は 10 MB まで・MS932 で読めることを送る前に確かめる。
        /// 汎用マスタは送らない (NotSupported)。
        /// </summary>
        public async Task<SeikyuMasterImportResult> ReserveMasterImportAsync(SeikyuMasterImportRequest request, CancellationToken cancellationToken = default)
        {
            if (SeikyuApi.CheckMasterImport(request) is { } invalid) return RakuRakuApiSupport.Invalid<SeikyuMasterImportResult>(Product, invalid.Message, invalid.Kind);
            var json = Encoding.UTF8.GetBytes(HanbaiClient.ToJsonText(SeikyuApi.MasterImportJson(request)));
            try
            {
                var response = await _client.PostAsync(SeikyuApi.MasterImportPath, () =>
                {
                    var body = new MultipartFormDataContent();
                    //資料: data 部は application/json (UTF-8)・file 部は text/csv (中身は MS932)
                    var dataPart = new ByteArrayContent(json);
                    dataPart.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    body.Add(dataPart, "data");
                    var filePart = new ByteArrayContent(request.Content);
                    filePart.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
                    body.Add(filePart, "file", request.FileName);
                    return body;
                }, cancellationToken);
                var jobId = SeikyuApi.ReadJobId(SeikyuApi.ReadJson(response, false));
                if (jobId == null)
                    return RakuRakuApiSupport.Unknown<SeikyuMasterImportResult>(Product, "the master import was accepted but no usable masterImportJobId was returned.");
                return new SeikyuMasterImportResult { Status = RakuRakuRequestStatus.Succeeded, MasterImportJobId = jobId };
            }
            catch (RakuRakuException e)
            {
                return RakuRakuApiSupport.FromException<SeikyuMasterImportResult>(e);
            }
        }

        /// <summary>マスタの取込の状況を読む (マスタインポート状況取得 API)。読み出しなので、混み合い・通信の失敗はやり直す。</summary>
        /// <param name="masterImportJobId">取込が返した ID。</param>
        /// <param name="expectedRecordCount">取り込ませた行の数 (見出しの行を除く。分かれば。成功と失敗の件数の合計がこれと違えば結末を NeedsReview にする)。</param>
        public async Task<SeikyuMasterImportStatusResult> GetMasterImportStatusAsync(long masterImportJobId, int? expectedRecordCount = null, CancellationToken cancellationToken = default)
        {
            if (masterImportJobId <= 0)
                return RakuRakuApiSupport.Invalid<SeikyuMasterImportStatusResult>(Product, "MasterImportJobId must be the id returned by the master import.");
            if (expectedRecordCount < 0) return RakuRakuApiSupport.Invalid<SeikyuMasterImportStatusResult>(Product, "expectedRecordCount must be 0 or more.");
            try
            {
                var response = await _client.GetAsync(SeikyuApi.MasterImportStatusPath(masterImportJobId), null, cancellationToken);
                return SeikyuApi.ReadStatus(SeikyuApi.ReadJson(response, true), expectedRecordCount);
            }
            catch (RakuRakuException e)
            {
                return RakuRakuApiSupport.FromException<SeikyuMasterImportStatusResult>(e);
            }
        }
    }
}
