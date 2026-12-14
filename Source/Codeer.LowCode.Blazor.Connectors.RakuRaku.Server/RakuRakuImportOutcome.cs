namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// マスタの取込の照会から読み取った結末 (楽楽精算・楽楽請求)。サービスの状態と件数をこのライブラリが分類したもの。
    /// 失敗した行の中身は API では返らない (サービスの画面のログで見る)。
    /// </summary>
    public enum RakuRakuImportOutcome
    {
        /// <summary>まだ終わっていない (取込待ち・取込中)。後でもう一度照会する。</summary>
        InProgress,
        /// <summary>終わった。失敗した行が 0 で、取り込めた行が 1 以上 (期待する件数を渡したなら、件数の合計がそれと合う)。</summary>
        Succeeded,
        /// <summary>終わった。取り込めた行と失敗した行の両方がある。</summary>
        PartiallySucceeded,
        /// <summary>終わった。取り込めた行が 0 で、失敗した行がある (強制終了・異常終了・失敗で終わったものも、取り込めた行が 0 と返ればこれ)。</summary>
        Failed,
        /// <summary>
        /// 結末を言い切れない (強制終了・異常終了・失敗で終わったのに取り込めた行がある・終わったのに件数が返らない・件数の合計が期待する件数と合わない・0 件ずつ)。
        /// 一部が取り込まれていることがあるので、サービスの画面で確かめてから訂正の取込を予約する。
        /// </summary>
        NeedsReview,
    }
}
