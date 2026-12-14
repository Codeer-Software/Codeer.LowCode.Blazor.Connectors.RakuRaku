namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽電子保存 (テナント 1 つ) の API の設定。<see cref="DenshiHozonOperations"/> に渡す。
    /// Url は API 専用のホストの https://api.rakuraku-e-hozon.jp/{テナント識別子}/ (テナント識別子はログイン URL の 11 文字。ログイン URL そのものではない。
    /// API のパス v1/... はライブラリが付ける)。API トークンは楽楽電子保存の「設定 → API 連携設定」で発行したもの (有効期限がある)。
    /// 同じ Url と API トークンへの要求は 1 つずつ送る (前の応答を受け取ってから次を送る)。
    /// </summary>
    public sealed class DenshiHozonSettings : RakuRakuApiSettings
    {
        /// <summary>楽楽電子保存が公表している要求数の上限 (1 分間)。</summary>
        public const int MaxRequestsPerMinute = 60;

        public DenshiHozonSettings() : base(45) { }

        internal override RakuRakuProduct Product => RakuRakuProduct.DenshiHozon;

        internal override int RequestsPerMinuteLimit => MaxRequestsPerMinute;

        internal override string UrlForm => "https://api.rakuraku-e-hozon.jp/<tenant>/";

        //テナント識別子 1 つだけ (ログイン URL の .../{テナント}/login や、v1 を付けたものを断る)
        internal override string? CheckPath(string[] segments)
            => segments.Length != 1 || string.Equals(segments[0], "v1", StringComparison.OrdinalIgnoreCase)
                ? $"must be {UrlForm} (only the tenant id in the path, not the login URL)." : null;
    }
}
