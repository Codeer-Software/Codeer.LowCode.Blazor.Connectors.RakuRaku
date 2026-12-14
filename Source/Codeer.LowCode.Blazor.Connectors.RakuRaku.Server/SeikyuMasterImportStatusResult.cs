namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽請求のマスタの取込の状況 (status)。楽楽精算の処理状況とは値も意味も別。</summary>
    public enum SeikyuImportState
    {
        /// <summary>取込準備中 (1)。</summary>
        Preparing = 1,
        /// <summary>取込中 (2)。</summary>
        Importing = 2,
        /// <summary>成功 (3)。失敗した行の件数 (ErrorCount) も見る。</summary>
        Succeeded = 3,
        /// <summary>失敗 (4)。失敗した行は楽楽請求の「マスタインポートログ」で見る。</summary>
        Failed = 4,
    }

    /// <summary>楽楽請求のマスタの取込の状況 (<see cref="SeikyuOperations.GetMasterImportStatusAsync"/>) の結果。</summary>
    public sealed class SeikyuMasterImportStatusResult : RakuRakuOperationResult
    {
        /// <summary>取込の状況 (Succeeded のとき)。</summary>
        public SeikyuImportState? State { get; init; }

        /// <summary>取り込めた件数 (successCount。返らなければ null)。</summary>
        public int? SuccessCount { get; init; }

        /// <summary>取り込めなかった件数 (errorCount。返らなければ null)。</summary>
        public int? ErrorCount { get; init; }

        /// <summary>処理の開始日時 (startedAt。返ったままの文字。返らなければ null)。</summary>
        public string? StartedAt { get; init; }

        /// <summary>処理の終了日時 (finishedAt。返ったままの文字。返らなければ null)。</summary>
        public string? FinishedAt { get; init; }

        /// <summary>状況と件数から決めた結末 (Succeeded のとき)。照会で期待する件数を渡せば、件数の合計との突き合わせも入る。</summary>
        public RakuRakuImportOutcome? Outcome { get; init; }

        /// <summary>処理が終わった (成功か失敗)。</summary>
        public bool IsFinished => State is SeikyuImportState.Succeeded or SeikyuImportState.Failed;
    }
}
