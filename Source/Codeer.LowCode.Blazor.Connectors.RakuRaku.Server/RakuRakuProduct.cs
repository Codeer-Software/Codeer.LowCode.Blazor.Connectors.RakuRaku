namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽精算・楽楽請求・楽楽電子保存の、送り方の違い (認証のヘッダー・直列に送るか)。文言の製品名もここ。</summary>
    sealed class RakuRakuProduct
    {
        internal static readonly RakuRakuProduct Seisan = new("RakuRaku Seisan", "X-RS-apitoken", false);
        internal static readonly RakuRakuProduct Seikyu = new("RakuRaku Seikyu", "X-SK-apitoken", false);
        //資料: 要求を同時に多重で送らない (応答を受け取ってから次を送る)
        internal static readonly RakuRakuProduct DenshiHozon = new("RakuRaku Denshi Hozon", "X-WB-apitoken", true);

        RakuRakuProduct(string name, string tokenHeader, bool isSerial)
        {
            Name = name;
            TokenHeader = tokenHeader;
            IsSerial = isSerial;
        }

        /// <summary>文言に出す製品名。</summary>
        internal string Name { get; }

        /// <summary>API トークンのヘッダー。</summary>
        internal string TokenHeader { get; }

        /// <summary>同じ接続先 (Url と API トークン) への要求を 1 つずつ送る (前の要求の応答を受け取ってから次を送る)。</summary>
        internal bool IsSerial { get; }
    }
}
