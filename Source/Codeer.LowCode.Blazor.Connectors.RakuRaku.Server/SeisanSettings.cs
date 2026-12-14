namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算 (アカウント 1 つ) の API の設定。<see cref="SeisanOperations"/> に渡す。
    /// Url は楽楽精算の URL (https://{ドメイン}/{アカウント}/。API のパス api/v1/... はライブラリが付ける)。
    /// API トークンは楽楽精算の管理者が発行したもの。
    /// </summary>
    public sealed class SeisanSettings : RakuRakuApiSettings
    {
        /// <summary>楽楽精算が公表している要求数の上限 (1 アカウントにつき 1 分間)。</summary>
        public const int MaxRequestsPerMinute = 20;

        public SeisanSettings() : base(15) { }

        internal override RakuRakuProduct Product => RakuRakuProduct.Seisan;

        internal override int RequestsPerMinuteLimit => MaxRequestsPerMinute;

        internal override string UrlForm => "https://<domain>/<account>/";

        internal override string? CheckPath(string[] segments)
            => segments.Length == 0 ? $"must include the account ({UrlForm})." :
                RakuRakuApiSupport.EndsWithApiV1(segments) ? $"must be {UrlForm} without api/v1/ (the library adds it)." : null;
    }
}
