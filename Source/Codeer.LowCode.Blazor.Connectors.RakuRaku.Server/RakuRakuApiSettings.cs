namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算・楽楽請求・楽楽電子保存の API の接続の設定の共通部分 (製品ごとの型は <see cref="SeisanSettings"/>・<see cref="SeikyuSettings"/>・<see cref="DenshiHozonSettings"/>)。
    /// ホストが自分の設定から作って操作の型に渡す。誤りは操作の型を作るときに RakuRakuException (NotSupported。文言に URL・トークンは入れない)。
    /// </summary>
    public abstract class RakuRakuApiSettings
    {
        //HttpClient のタイムアウトの上限 (int.MaxValue ミリ秒) に収まる秒数
        const int MaxTimeoutSeconds = int.MaxValue / 1000;

        private protected RakuRakuApiSettings(int requestsPerMinute) => RequestsPerMinute = requestsPerMinute;

        /// <summary>接続先の URL (製品ごとの形は各型の doc)。https だけ (http はループバックのアドレスだけ。手元のモック用)。API のパスはこの後ろに付ける。</summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>API トークン (秘密として扱う)。</summary>
        public string ApiToken { get; set; } = string.Empty;

        /// <summary>1 回の要求のタイムアウト (秒)。要求数の制御・直列の順番で待つ時間の上限も兼ねる (超えるなら送らずに失敗)。</summary>
        public int TimeoutSeconds { get; set; } = 60;

        /// <summary>1 分間に送る要求の数の上限 (同じ Url と API トークンの操作で共有する。照会・取得も数える)。製品の公表の上限以下。</summary>
        public int RequestsPerMinute { get; set; }

        internal abstract RakuRakuProduct Product { get; }

        internal abstract int RequestsPerMinuteLimit { get; }

        /// <summary>文言に出す Url の形 (https://&lt;domain&gt;/&lt;account&gt;/ など)。</summary>
        internal abstract string UrlForm { get; }

        /// <summary>Url のパス (前後の / を除いて / で分けたもの) が製品の形か。誤りなら文言、良ければ null。</summary>
        internal abstract string? CheckPath(string[] segments);

        internal void Validate()
        {
            var owner = Product.Name + " settings";
            GetBaseUri();
            if (string.IsNullOrWhiteSpace(ApiToken) || ApiToken.Any(char.IsControl))
                throw new RakuRakuException($"{owner}: {nameof(ApiToken)} is required.");
            if (TimeoutSeconds <= 0 || MaxTimeoutSeconds < TimeoutSeconds)
                throw new RakuRakuException($"{owner}: {nameof(TimeoutSeconds)} must be between 1 and {MaxTimeoutSeconds}.");
            if (RequestsPerMinute <= 0 || RequestsPerMinuteLimit < RequestsPerMinute)
                throw new RakuRakuException($"{owner}: {nameof(RequestsPerMinute)} must be between 1 and {RequestsPerMinuteLimit} (the limit of requests per minute of {Product.Name}).");
        }

        /// <summary>API のパスを付ける元の URL (末尾は /)。誤りは RakuRakuException (文言に URL を入れない)。</summary>
        internal Uri GetBaseUri()
        {
            var owner = Product.Name + " settings";
            if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri))
                throw new RakuRakuException($"{owner}: {nameof(Url)} is required ({UrlForm}).");
            var isHttps = uri.Scheme == Uri.UriSchemeHttps;
            var isLoopbackHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
            if (!isHttps && !isLoopbackHttp)
                throw new RakuRakuException($"{owner}: {nameof(Url)} must start with https:// (http is allowed only for a loopback address).");
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new RakuRakuException($"{owner}: {nameof(Url)} must be {UrlForm} without a query, a fragment or a user name.");
            var path = uri.AbsolutePath.Trim('/');
            var segments = path.Length == 0 ? Array.Empty<string>() : path.Split('/');
            if (segments.Any(e => e.Length == 0 || e == "." || e == ".."))
                throw new RakuRakuException($"{owner}: {nameof(Url)} must be {UrlForm}.");
            if (CheckPath(segments) is { } invalid)
                throw new RakuRakuException($"{owner}: {nameof(Url)} {invalid}");
            return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/" + path + "/", UriKind.Absolute);
        }

        /// <summary>要求数の上限・直列の順番を共有する単位 (製品・Url・API トークン)。</summary>
        internal string GetRateLimitKey() => Product.Name + "\n" + GetBaseUri().AbsoluteUri.ToLowerInvariant() + "\n" + ApiToken;
    }
}
