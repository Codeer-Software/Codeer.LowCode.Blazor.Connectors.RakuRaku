namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>CSV の取込の処理の状態 (楽楽販売の nowCondition)。</summary>
    public enum HanbaiCsvImportCondition
    {
        /// <summary>取込待ち (0)。</summary>
        Waiting = 0,
        /// <summary>取込中 (1)。</summary>
        Importing = 1,
        /// <summary>完了 (2)。失敗した行があっても完了になる (FailureCount を見る。失敗の中身は楽楽販売の画面のエラーデータ)。</summary>
        Completed = 2,
        /// <summary>強制終了 (3)。</summary>
        ForciblyTerminated = 3,
    }
}
