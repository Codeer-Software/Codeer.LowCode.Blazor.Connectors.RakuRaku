namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>CSV の取込の状況 (<see cref="HanbaiCsvImporter.GetStatusAsync"/>) の結果。</summary>
    public class HanbaiCsvImportStatusResult
    {
        /// <summary>状況を読めたか (Succeeded か Failed。読み出しなので Unknown にはならない)。</summary>
        public HanbaiRequestStatus Status { get; init; }

        /// <summary>失敗の種類 (Succeeded のときは null)。</summary>
        public RakuRakuErrorKind? ErrorKind { get; init; }

        /// <summary>失敗の理由 (ログ用。API トークン・ホスト名は入らない)。</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>楽楽販売の processStatus (wait・active・complete。返ったまま)。</summary>
        public string? ProcessStatus { get; init; }

        /// <summary>処理の状態 (楽楽販売の nowCondition。Succeeded のときは必ずある (返らない応答は想定外の応答で Failed)。Failed のときは null)。</summary>
        public HanbaiCsvImportCondition? Condition { get; init; }

        /// <summary>進み具合 (%。返らなければ null)。</summary>
        public int? Progress { get; init; }

        /// <summary>取り込めた件数 (返らなければ null)。</summary>
        public int? SucceedCount { get; init; }

        /// <summary>取り込めなかった件数 (返らなければ null)。</summary>
        public int? FailureCount { get; init; }

        /// <summary>処理が終わった (完了か強制終了)。</summary>
        public bool IsFinished => Condition is HanbaiCsvImportCondition.Completed or HanbaiCsvImportCondition.ForciblyTerminated;

        /// <summary>強制終了した。</summary>
        public bool IsForciblyTerminated => Condition == HanbaiCsvImportCondition.ForciblyTerminated;
    }
}
