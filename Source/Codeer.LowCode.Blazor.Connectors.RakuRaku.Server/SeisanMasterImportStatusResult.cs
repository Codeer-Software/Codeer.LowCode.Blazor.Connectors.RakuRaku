namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽精算の CSV 取込の処理の状況 (processStatus)。</summary>
    public enum SeisanImportState
    {
        /// <summary>未処理 (wait)。</summary>
        Waiting,
        /// <summary>実行中 (active)。</summary>
        Active,
        /// <summary>完了 (complete)。失敗した行があっても完了になる (件数を見る)。</summary>
        Completed,
        /// <summary>強制終了 (abort)。楽楽精算は取込が 1 分以上止まると強制終了する。</summary>
        Aborted,
        /// <summary>異常終了 (error)。</summary>
        Error,
    }

    /// <summary>楽楽精算のマスタの CSV 取込の状況 (<see cref="SeisanOperations.GetMasterImportStatusAsync"/>) の結果。</summary>
    public sealed class SeisanMasterImportStatusResult : RakuRakuOperationResult
    {
        /// <summary>処理の状況 (Succeeded のとき)。</summary>
        public SeisanImportState? State { get; init; }

        /// <summary>取り込めた件数 (successCount。返らなければ null)。</summary>
        public int? SuccessCount { get; init; }

        /// <summary>取り込めなかった件数 (failureCount。返らなければ null)。</summary>
        public int? FailureCount { get; init; }

        /// <summary>状況と件数から決めた結末 (Succeeded のとき)。照会で期待する件数を渡せば、件数の合計との突き合わせも入る。</summary>
        public RakuRakuImportOutcome? Outcome { get; init; }

        /// <summary>処理が終わった (完了・強制終了・異常終了)。</summary>
        public bool IsFinished => State is SeisanImportState.Completed or SeisanImportState.Aborted or SeisanImportState.Error;
    }
}
