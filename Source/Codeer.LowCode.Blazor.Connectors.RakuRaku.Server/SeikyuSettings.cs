namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽請求 (テナント 1 つ) の API の設定。<see cref="SeikyuOperations"/> に渡す。
    /// Url は楽楽請求の URL (https://{ドメイン}/{テナント}/。API のパス api/v1/... はライブラリが付ける)。
    /// API トークンは楽楽請求の管理者が「API 連携設定」で発行したもの (再生成すると古いトークンは無効になる)。
    /// </summary>
    public sealed class SeikyuSettings : RakuRakuApiSettings
    {
        /// <summary>楽楽請求が公表している要求数の上限 (1 アカウントにつき 1 分間)。</summary>
        public const int MaxRequestsPerMinute = 20;

        public SeikyuSettings() : base(15) { }

        internal override RakuRakuProduct Product => RakuRakuProduct.Seikyu;

        internal override int RequestsPerMinuteLimit => MaxRequestsPerMinute;

        internal override string UrlForm => "https://<domain>/<tenant>/";

        internal override string? CheckPath(string[] segments)
            => segments.Length == 0 ? $"must include the tenant ({UrlForm})." :
                RakuRakuApiSupport.EndsWithApiV1(segments) ? $"must be {UrlForm} without api/v1/ (the library adds it)." : null;
    }
}
