namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽精算・楽楽請求・楽楽電子保存の操作 (1 回の要求) の結果の種類。</summary>
    public enum RakuRakuRequestStatus
    {
        /// <summary>サービスが受け付けた (予約・登録なら受け付けまで。処理が終わったかは照会で確かめる)。照会・取得なら読めた。</summary>
        Succeeded,
        /// <summary>受け付けられていない (送る前の確かめで断った・サービスがエラーを返した・送れなかった・読めなかった)。</summary>
        Failed,
        /// <summary>予約・登録を送ったが結果を受け取れなかった。受け付けられたかどうかは分からない (送り直さない。サービスの画面で確かめる)。</summary>
        Unknown,
    }
}
